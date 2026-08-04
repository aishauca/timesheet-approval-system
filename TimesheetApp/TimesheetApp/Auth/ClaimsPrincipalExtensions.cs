using System.Security.Claims;

namespace TimesheetApp.Auth;

public static class ClaimsPrincipalExtensions
{
    // How controllers read "who is this" back out // 
    public static int? GetUserId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(value, out var id) ? id : null;
    }
}
