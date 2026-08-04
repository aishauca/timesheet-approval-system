namespace TimesheetApp.Auth;

/// <summary>
/// Claim type constants owned by this application.
///
/// Claim types are just strings, so an external provider could in principle
/// issue one with the same name. The "app:" prefix makes ours unambiguous.
/// </summary>
public static class AppClaimTypes
{
    /// <summary>
    /// How the current session was established. Sign-out behaviour depends on
    /// it: a local session ends by deleting our cookie, a federated session
    /// must also be ended at the identity provider.
    /// </summary>
    public const string AuthMethod = "app:auth_method";

    public const string AuthMethodLocal = "local";
    public const string AuthMethodSso = "sso";
}
