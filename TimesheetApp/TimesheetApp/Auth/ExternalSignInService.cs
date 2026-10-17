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

     
        if (!string.Equals(tenantId, _options.TenantId, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("SSO rejected: token came from tenant {Tenant}.", tenantId);
            return ExternalSignInResult.Fail("wrong_tenant");
        }

       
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

        //  Find the local user ----------------------------------------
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

        // ----  Bind the account on first SSO login ------------------------
        if (user.EntraObjectId is null)
        {
            user.EntraObjectId = objectId;
            await _db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Bound Entra object id to AppUser {UserId}.", user.Id);
        }

        // ----  Build OUR principal from OUR database row ------------------
        //
        // Note what is NOT here: nothing from Entra ends up in the cookie.
        // Id, name, email and role all come from the AppUsers row, so every
        // query and every [Authorize] downstream behaves exactly as it does
        // for a development-panel login.
        return ExternalSignInResult.Success(
            _principalFactory.Create(user, AppClaimTypes.AuthMethodSso));
    }
}
