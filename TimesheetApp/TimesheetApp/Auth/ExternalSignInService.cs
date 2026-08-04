using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TimesheetApp.Data;

namespace TimesheetApp.Auth;

public sealed class ExternalSignInService : IExternalSignInService
{
    private readonly AppDbContext _db;
    private readonly IUserPrincipalFactory _principalFactory;
    private readonly EntraIdOptions _options;
    private readonly ILogger<ExternalSignInService> _logger;

    public ExternalSignInService(
        AppDbContext db,
        IUserPrincipalFactory principalFactory,
        IOptions<EntraIdOptions> options,
        ILogger<ExternalSignInService> logger)
    {
        _db = db;
        _principalFactory = principalFactory;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<ExternalSignInResult> SignInAsync(
        ClaimsPrincipal externalPrincipal,
        CancellationToken cancellationToken = default)
    {
        // ---- 1. Pull the three claims we need out of the ID token ----------
        //
        // "oid" is Entra's permanent, immutable id for the person.
        // "tid" is the directory the token came from.
        // "preferred_username" is normally the sign-in address.
        //
        // The second lookup in each pair is the v1 endpoint's long claim name.
        // We ask for v2.0, so the short name should always win — the fallback
        // just turns a silent null into a working login if that ever changes.
        var objectId = externalPrincipal.FindFirst("oid")?.Value
            ?? externalPrincipal.FindFirst(
                "http://schemas.microsoft.com/identity/claims/objectidentifier")?.Value;

        var tenantId = externalPrincipal.FindFirst("tid")?.Value
            ?? externalPrincipal.FindFirst(
                "http://schemas.microsoft.com/identity/claims/tenantid")?.Value;

        var email = externalPrincipal.FindFirst("preferred_username")?.Value
            ?? externalPrincipal.FindFirst(ClaimTypes.Email)?.Value
            ?? externalPrincipal.FindFirst("email")?.Value;

        if (string.IsNullOrWhiteSpace(objectId) || string.IsNullOrWhiteSpace(email))
        {
            _logger.LogWarning("SSO rejected: token was missing oid or email.");
            return ExternalSignInResult.Fail("missing_claims");
        }

        // ---- 2. Tenant guard ----------------------------------------------
        //
        // The app registration is single-tenant, so Entra already blocks other
        // directories. This is defence in depth: if someone later changes the
        // Authority to the /common multi-tenant endpoint to "make testing
        // easier", this check turns that mistake into a rejected login instead
        // of accepting every Microsoft work account in the world.
        if (!string.Equals(tenantId, _options.TenantId, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("SSO rejected: token came from tenant {Tenant}.", tenantId);
            return ExternalSignInResult.Fail("wrong_tenant");
        }

        // ---- 3. Domain guard -----------------------------------------------
        //
        // This is the check that actually enforces "@ucentralasia.org only".
        // Entra allows guest (B2B) accounts: an admin can invite
        // someone@gmail.com into this directory, and their token carries OUR
        // tenant id — so step 2 passes for them. Only the domain stops them.
        email = email.Trim().ToLowerInvariant();
        if (!email.EndsWith("@" + _options.AllowedEmailDomain, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("SSO rejected: address is outside the allowed domain.");
            return ExternalSignInResult.Fail("wrong_domain");
        }

        // ---- 4. Find the local user ----------------------------------------
        //
        // Look up by oid first, because email addresses change and oid does
        // not. Fall back to email only for a row that has never been bound to
        // an Entra account — without "EntraObjectId == null" a person could be
        // matched onto a row already bound to somebody else.
        var user = await _db.Users
            .FirstOrDefaultAsync(u => u.EntraObjectId == objectId, cancellationToken);

        user ??= await _db.Users.FirstOrDefaultAsync(
            u => u.Email == email && u.EntraObjectId == null,
            cancellationToken);

        if (user is null)
        {
            // Deliberately NOT auto-creating the user. Role and SupervisorId
            // cannot be derived from an ID token, and an employee with no
            // supervisor produces timesheets nobody is able to approve.
            _logger.LogWarning("SSO rejected: no AppUser provisioned for this address.");
            return ExternalSignInResult.Fail("not_provisioned");
        }

        // ---- 5. Bind the account on first SSO login ------------------------
        if (user.EntraObjectId is null)
        {
            user.EntraObjectId = objectId;
            await _db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Bound Entra object id to AppUser {UserId}.", user.Id);
        }

        // ---- 6. Build OUR principal from OUR database row ------------------
        //
        // Note what is NOT here: nothing from Entra ends up in the cookie.
        // Id, name, email and role all come from the AppUsers row, so every
        // query and every [Authorize] downstream behaves exactly as it does
        // for a development-panel login.
        return ExternalSignInResult.Success(
            _principalFactory.Create(user, AppClaimTypes.AuthMethodSso));
    }
}
