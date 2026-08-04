# Authentication — what it is, how it works, and why the EventManagement manual doesn't apply

Written for the timesheet prototype. Read top to bottom; each section builds on the last.

---

## 1. Two words people mix up

**Authentication** answers *who are you?*
**Authorization** answers *what are you allowed to do?*

Authentication comes first and happens once per session. Authorization happens on every single request.

In your app:

- Authentication: proving you are Aigerim.
- Authorization: Aigerim may open `/Timesheet/My`, but not `/Hr/Approved`.

`[Authorize]` is badly named — it does both. `[Authorize]` alone means "must be authenticated". `[Authorize(Roles = "HR")]` adds the authorization part.

---

## 2. The problem all of this exists to solve

HTTP is **stateless**. The server forgets you the instant a response is sent. Every request arrives as a complete stranger.

So if you prove who you are on request #1, request #2 has to carry some **evidence** that the server can check. Everything in authentication is a variation on one question:

> What evidence does the browser send on every request, and how does the server verify it wasn't faked?

Three common answers:

| Evidence | Verified how | Used by |
|---|---|---|
| Session ID cookie | Server looks it up in its own memory/store | Your old code |
| Encrypted+signed cookie | Server decrypts it with a key only it holds | Your new code |
| JWT bearer token | Server checks the signature with a public key | EventManagementApp's React frontend |

---

## 3. What your app did before — and why it was not authentication

```csharp
// AccountController.Select — the old version
HttpContext.Session.SetInt32("UserId", user.Id);
HttpContext.Session.SetString("UserName", user.Name);
```

What happened:

1. You clicked a name in a list.
2. The server stored `{UserId: 2}` in its own memory and gave your browser a cookie holding a random session ID.
3. On every later request, the server looked up that ID and found `UserId = 2`.

Say this plainly to your boss, because he will spot it: **there was no authentication in the app.** Nothing was proved. It was a user *selector*. That was correct for a prototype — it let you demo three roles fast — but it is not a login.

Three concrete limitations:

- **No proof.** Anyone could be anyone. There was no credential.
- **Server memory.** Restart the app and everyone is logged out. Two servers behind a load balancer can't share it without extra infrastructure.
- **Not a standard identity.** `[Authorize]`, `User.IsInRole()`, and `User.Identity.Name` are built into ASP.NET Core and know nothing about your Session keys. You had to hand-roll every check — which is why `HrController` checked the role but `SupervisorController` forgot to.

---

## 4. What your app does now — cookie authentication

### The core idea: claims

A **claim** is one fact about a user: `"role" = "HR"`. A **ClaimsIdentity** is a bag of claims plus how they were obtained. A **ClaimsPrincipal** wraps the identity and is what `HttpContext.User` gives you.

Your `Auth/UserPrincipalFactory.cs` builds exactly this:

```csharp
identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()));
identity.AddClaim(new Claim(ClaimTypes.Name,           user.Name));
identity.AddClaim(new Claim(ClaimTypes.Email,          user.Email));
identity.AddClaim(new Claim(ClaimTypes.Role,           user.Role.ToString()));
```

These four facts *are* the signed-in user. Nothing else is stored.

### Signing in

```csharp
await HttpContext.SignInAsync(
    CookieAuthenticationDefaults.AuthenticationScheme,
    principal);
```

That one line:

1. Serialises the ClaimsPrincipal into bytes.
2. **Encrypts and signs** them using ASP.NET Core Data Protection, with a key held on the server.
3. Sends the result as `Set-Cookie: TimesheetApp.Auth=<blob>`.

### Every request afterwards

`app.UseAuthentication()` reads the cookie, decrypts it, verifies the signature, rebuilds the ClaimsPrincipal, and assigns it to `HttpContext.User`. Then `app.UseAuthorization()` checks `[Authorize]` against that user.

**This is why the order in `Program.cs` cannot be swapped.** `UseAuthentication` fills in `User`; `UseAuthorization` reads it. Reverse them and every `[Authorize]` sees an anonymous user and rejects.

### "Can't someone just edit the cookie to say HR?"

No. It's signed with a server-side key. Change one byte and decryption fails, and the request is treated as anonymous. This is the question your boss is most likely to ask.

**Know the follow-up too:** the key lives in memory by default in development, so restarting the app invalidates all cookies. In production it must be persisted (a file share or Azure Key Vault), otherwise every deploy logs everybody out and multiple servers can't read each other's cookies. That's a deployment concern, not a prototype one — but say it, because it shows you know where the edge is.

### The one thing a cookie can't do

The cookie is a **snapshot** taken at sign-in. If HR demotes someone at 10:00, their cookie still says `HR` until it expires at 18:00.

Your old `HrController` avoided this by re-reading the role from the database on every action. I kept that rule but moved it to `Program.cs`:

```csharp
options.Events.OnValidatePrincipal = async context =>
{
    // ... load the user by id from the database ...
    if (user is null || roleInCookie != user.Role.ToString())
    {
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(...);
    }
};
```

Now it protects every controller instead of only HR, and lives in one place instead of three.

**Tradeoff, state it honestly:** one extra database query per request. Acceptable here. At scale you'd cache it or accept a short staleness window.

---

## 5. What SSO adds on top

Right now **your app decides** who you are. With SSO, **Microsoft Entra decides**, and your app trusts that decision.

### The flow, six steps

1. User clicks "Sign in with Microsoft". Your app redirects to `login.microsoftonline.com`, saying "I am application `<ClientId>`, send the answer to `https://localhost:7263/signin-oidc`".
2. Entra authenticates them — password, MFA, whatever the org requires. **Your app never sees the password.** This is the entire point.
3. Entra sends the browser back to your app with a short-lived **authorization code**.
4. Your app calls Entra directly, server to server, and trades that code (plus your client secret) for an **ID token**.
5. Your app verifies the token's signature against Entra's public keys, fetched from a well-known URL.
6. Your app reads the claims from the token — email, `oid` (Entra's permanent user id), `tid` (tenant id).

### The step everyone gets wrong

**Entra's token is not your identity.** It's a proof of identity that you *exchange* for a row in your `AppUsers` table:

```
Entra says: aisha.toichieva@ucentralasia.org, oid=abc-123
        ↓
Look up AppUsers WHERE Email = that
        ↓
Found: AppUser { Id = 4, Role = Employee, SupervisorId = 1 }
        ↓
Build YOUR ClaimsPrincipal from THAT row
        ↓
Issue YOUR OWN cookie (exactly as in section 4)
```

After that point, nothing in your app knows or cares that SSO happened. `Timesheet.UserId` still points at `AppUser.Id = 4`. Every query, every `[Authorize]`, every audit log entry is unchanged.

That is also why cookie authentication had to exist **first**: the OIDC handler has no storage of its own. It authenticates, then hands the result to a sign-in scheme to persist. No cookie scheme, nothing to hand it to.

---

## 6. Restricting to @ucentralasia.org — three layers

You asked specifically about this. It is enforced in three independent places, and you should be able to say why one alone isn't enough.

**Layer 1 — Entra app registration set to single tenant.**
Only accounts in the UCA directory can even attempt to sign in. A random `@gmail.com` Microsoft account is rejected by Entra before your app is involved.

**Layer 2 — tenant id check in your code.**

```csharp
if (!string.Equals(tenantId, _options.TenantId, StringComparison.OrdinalIgnoreCase))
    return ExternalSignInResult.Fail("wrong_tenant");
```

Why, if layer 1 already does this? Because a future maintainer might change the authority to the `/common` multi-tenant endpoint to "make testing easier", and silently allow every Microsoft work account on earth. This check turns that mistake into a rejected login.

**Layer 3 — email domain check.**

```csharp
if (!email.EndsWith("@" + _options.AllowedEmailDomain, StringComparison.OrdinalIgnoreCase))
    return ExternalSignInResult.Fail("wrong_domain");
```

This is the one that actually enforces "UCA staff only". **Guest accounts** are why: Entra lets an admin invite `someone@gmail.com` as a B2B guest into the UCA tenant. That guest carries UCA's tenant id, so layers 1 and 2 both pass. Only the email domain check stops them.

**Layer 4, arguably — the user must already exist in `AppUsers`.**
Even a genuine `@ucentralasia.org` employee is refused unless HR has provisioned a row with a role and a supervisor. Authentication says "you are who you say you are"; it does not say "you work here in a role this app understands".

---

## 7. Why the EventManagementApp manual does not apply

Four independent reasons. Any one of them alone would be enough.

### Reason 1 — different protocol

| | SAML 2.0 | OpenID Connect |
|---|---|---|
| Format | XML | JSON / JWT |
| Era | ~2005, enterprise | ~2014, built on OAuth 2.0 |
| Setup | Signing certificates, metadata XML, claim URIs like `http://schemas.xmlsoap.org/...` | Client id + secret, one discovery URL |
| Library | `Sustainsys.Saml2` (third-party) | `Microsoft.AspNetCore.Authentication.OpenIdConnect` (in the framework) |

Entra speaks both. SAML is the right choice when the identity provider only offers SAML. Entra doesn't have that limitation, so choosing SAML for a new .NET app means taking on certificate management for nothing.

### Reason 2 — different application shape

EventManagementApp is a **React single-page app talking to a Web API**. The browser runs JavaScript that calls `/api/...` and must attach a credential to each call. That credential is a JWT.

But a SAML or OIDC login redirect lands on the **server**, not in the React app. So the Event app needs machinery to get a JWT from the server into the browser's JavaScript:

- `SsoTokenExchangeService.cs`
- `SsoCallbackPage.tsx`
- `SamlDtos.cs`

Your app renders HTML on the server and identifies users with a cookie. The redirect lands on the server, and the server sets the cookie in the same response. **There is nothing to exchange.** Those three files would exist in your project doing nothing, and you would not be able to explain them.

### Reason 3 — different architecture

That project is Clean Architecture, four projects:

```
Application/Interfaces/Services/ISamlAuthService.cs
Infrastructure/Auth/SamlCertificateLoader.cs
API/Controllers/Saml2Controller.cs
Domain/Enums/UserAccountStatus.cs
```

Yours is one MVC project: `Controllers/`, `Models/`, `Views/`, `Data/`. Not one of those folder paths exists in your solution. Following the manual literally means inventing an architecture you don't have and don't need for a prototype.

### Reason 4 — different starting point

EventManagementApp already had working authentication: local accounts with password hashing, JWT issuance, an `AuthService`. SSO was an *addition* to a system that already knew what a signed-in user was.

Your app had none of that. That's why this work split into two phases, and why phase 1 was the bigger one.

---

## 8. What is actually done, and what isn't

**Done (code written, not yet built or tested):**

- `Email` on `AppUser`, unique index, seeded emails
- Cookie authentication replacing Session
- `Auth/` — claims construction in one place
- `[Authorize]` / `[Authorize(Roles = ...)]` on all three controllers
- Per-request role revalidation against the database
- Views read the user from `User.Identity` instead of Session

**Not done:**

- Migration not run, project not built
- Entra app registration — blocked on tenant access
- The SSO code itself — `EntraObjectId`, `EntraIdOptions`, `AddOpenIdConnect`, `ExternalSignInService`

**For tomorrow, demo what exists and describe what doesn't.** "Here is real cookie authentication with role-based authorization and a per-request database revalidation. The Entra layer plugs in above it and needs a tenant I don't have access to yet — here is exactly what it will look like." That is a stronger position than a half-working SSO you can't explain.

---

## 9. Questions to be ready for

1. **"Is your fake login authentication?"** No. It's a user selector with no credential. It's development-only scaffolding and returns 404 outside Development.
2. **"Why cookies and not JWT?"** JWT is for clients that must attach a credential to API calls — a SPA or a mobile app. Server-rendered MVC has the browser send a cookie automatically. A JWT here would mean storing a token in JavaScript-reachable storage, which is strictly worse.
3. **"What stops a forged cookie?"** It's encrypted and signed with a server-side Data Protection key. Tampering breaks decryption and the request becomes anonymous.
4. **"Where does the role come from?"** Your database, not Entra. Entra only proves identity. `OnValidatePrincipal` re-reads the role from the database on every request, so a stale cookie can't retain access.
5. **"Why doesn't a new SSO user get created automatically?"** Role and supervisor cannot be inferred from an ID token. An auto-created employee with no supervisor produces timesheets nobody can approve.
6. **"Why OIDC and not SAML like the other project?"** See section 7.
