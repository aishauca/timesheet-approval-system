using System.Security.Claims;

namespace TimesheetApp.Auth;

/// <summary>
/// Turns "Entra says this person authenticated" into "this is AppUser 4".
///
/// It deliberately does NOT write the cookie. It returns a principal and lets
/// the framework persist it, which keeps this class testable without an
/// HttpContext and keeps protocol plumbing out of the business rule.
/// </summary>
public interface IExternalSignInService
{
    Task<ExternalSignInResult> SignInAsync(
        ClaimsPrincipal externalPrincipal,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Success carries the principal to sign in; failure carries a short reason
/// code, never a free-text message. AccessDenied maps the code to text
/// server-side so that nothing from the request is reflected into a view.
/// </summary>
public sealed record ExternalSignInResult(
    bool Succeeded,
    ClaimsPrincipal? Principal,
    string? FailureReason)
{
    public static ExternalSignInResult Success(ClaimsPrincipal principal)
        => new(true, principal, null);

    public static ExternalSignInResult Fail(string reason)
        => new(false, null, reason);
}
