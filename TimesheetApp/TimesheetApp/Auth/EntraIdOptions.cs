namespace TimesheetApp.Auth;

/// <summary>
/// Strongly-typed binding for the "EntraId" section of appsettings.
///
/// Why a class instead of reading Configuration["EntraId:ClientId"] inline:
/// a typo in a magic string is a null at runtime, a typo in a property name
/// is a compile error.
/// </summary>
public sealed class EntraIdOptions
{
    public const string SectionName = "EntraId";

    public string Instance { get; set; } = "https://login.microsoftonline.com/";
    public string TenantId { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;

    public string CallbackPath { get; set; } = "/signin-oidc";
    public string SignedOutCallbackPath { get; set; } = "/signout-callback-oidc";

    /// <summary>
    /// Only addresses in this domain may sign in. This is what actually
    /// enforces "UCA staff only" — see ExternalSignInService for why the
    /// tenant check alone is not enough.
    /// </summary>
    public string AllowedEmailDomain { get; set; } = "ucentralasia.org";

    /// <summary>
    /// The OIDC discovery root. The handler appends
    /// /.well-known/openid-configuration to this itself and downloads the
    /// signing keys from there, which is why no certificate is needed here.
    ///
    /// The "/v2.0" suffix matters: the v1 endpoint issues claims under long
    /// XML-schema URIs, v2.0 issues short names (oid, tid,
    /// preferred_username). Mixing them up is the usual cause of a claim
    /// unexpectedly being null.
    /// </summary>
    public string Authority => $"{Instance.TrimEnd('/')}/{TenantId}/v2.0";
}
