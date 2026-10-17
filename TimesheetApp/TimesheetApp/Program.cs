using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using TimesheetApp.Auth;
using TimesheetApp.Data;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("Default")));

builder.Services.AddScoped<IUserPrincipalFactory, UserPrincipalFactory>();
builder.Services.AddScoped<IExternalSignInService, ExternalSignInService>();

builder.Services.Configure<EntraIdOptions>(
    builder.Configuration.GetSection(EntraIdOptions.SectionName));

var entra = builder.Configuration
    .GetSection(EntraIdOptions.SectionName)
    .Get<EntraIdOptions>()
    ?? throw new InvalidOperationException("The EntraId configuration section is missing.");

builder.Services
    .AddAuthentication(options =>
    {
        // Who am I on an ordinary request? Read the cookie.
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;

        // What happens when [Authorize] fails? Redirect to OUR login page.
        //
        // This line is what keeps both sign-in methods usable. Set it to the
        // OpenIdConnect scheme and every unauthenticated request would be
        // forced straight to Microsoft, making the development panel — and any
        // future local login — unreachable.
        options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    })
    .AddCookie(options =>
    {
        options.Cookie.Name = "TimesheetApp.Auth";
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";

        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;

        options.Cookie.HttpOnly = true;                          // JavaScript cannot read it
        options.Cookie.SameSite = SameSiteMode.Lax;              // not sent on cross-site POSTs
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always; // HTTPS only — run the https profile

        // The cookie is a snapshot of the user taken at sign-in time. If an
        // account is deleted or its role changes, the old cookie would keep
        // working until it expires. This event re-checks the database on every
        // request, which preserves the rule already used in HrController:
        // the role comes from the database, never from the client.
        options.Events.OnValidatePrincipal = async context =>
        {
            var userId = context.Principal?.GetUserId();
            if (userId is not int id)
            {
                context.RejectPrincipal();
                return;
            }

            var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
            var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);

            var roleInCookie = context.Principal!.FindFirstValue(ClaimTypes.Role);

            if (user is null || roleInCookie != user.Role.ToString())
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(
                    CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    })
    .AddOpenIdConnect(OpenIdConnectDefaults.AuthenticationScheme, options =>
    {
        options.Authority    = entra.Authority;
        options.ClientId     = entra.ClientId;
        options.ClientSecret = entra.ClientSecret;

        // Authorization Code flow with PKCE. The ID token never travels
        // through the browser — only a short-lived code does, which this app
        // redeems server-to-server.
        //
        // Rejected alternative: implicit flow (ResponseType = "id_token").
        // The token would pass through the browser, it is deprecated by
        // Microsoft's own guidance, and it needs the "ID tokens" box ticked in
        // the portal.
        options.ResponseType = OpenIdConnectResponseType.Code;
        options.UsePkce      = true;

        options.CallbackPath          = entra.CallbackPath;
        options.SignedOutCallbackPath = entra.SignedOutCallbackPath;

        // The OIDC handler has no storage of its own. When it finishes it
        // hands the principal to this scheme to persist as a cookie. This one
        // line is the join between the two schemes.
        options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;

        // We call no Microsoft API, so there is no access token worth keeping.
        // Storing one would inflate the cookie and hold a credential we never
        // use.
        options.SaveTokens                    = false;
        options.GetClaimsFromUserInfoEndpoint = false;

        options.Scope.Clear();
        options.Scope.Add("openid");
        options.Scope.Add("profile");
        options.Scope.Add("email");

        // Fires after Entra's token is validated but before the cookie is
        // written. This is where their identity becomes our identity.
        //
        // The work is delegated to a service rather than written inline: a
        // lambda in Program.cs cannot be unit tested, and user provisioning is
        // a business rule, not composition-root wiring.
        options.Events.OnTokenValidated = async context =>
        {
            var signIn = context.HttpContext.RequestServices
                .GetRequiredService<IExternalSignInService>();

            var result = await signIn.SignInAsync(
                context.Principal!,
                context.HttpContext.RequestAborted);

            if (!result.Succeeded)
            {
                // HandleResponse stops the handler from continuing — without
                // it, a cookie would still be issued for a user we just
                // rejected.
                context.HandleResponse();
                context.Response.Redirect(
                    $"/Account/AccessDenied?reason={result.FailureReason}");
                return;
            }

            // Replace Entra's principal with ours. This is what gets stored.
            context.Principal = result.Principal;
        };

        // Entra returned an error, or the user cancelled at the Microsoft page.
        options.Events.OnRemoteFailure = context =>
        {
            context.HandleResponse();
            context.Response.Redirect("/Account/Login?error=sso_failed");
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

// Order is not optional: UseAuthentication populates HttpContext.User,
// UseAuthorization reads it. Reversed, every [Authorize] fails because the
// user is still anonymous at the point the check runs.
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
