namespace TimesheetApp.Auth;


public sealed class EntraIdOptions
{
    public const string SectionName = "EntraId";

    public string Instance { get; set; } = "https://login.microsoftonline.com/";
    public string TenantId { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;

    public string CallbackPath { get; set; } = "/signin-oidc";
    public string SignedOutCallbackPath { get; set; } = "/signout-callback-oidc";

  
    public string AllowedEmailDomain { get; set; } = "ucentralasia.org";

    public string Authority => $"{Instance.TrimEnd('/')}/{TenantId}/v2.0";
}
