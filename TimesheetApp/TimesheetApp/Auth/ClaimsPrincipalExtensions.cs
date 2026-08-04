using System.Security.Claims;

namespace TimesheetApp.Auth;

public static class ClaimsPrincipalExtensions
{
    /// <summary>
    /// The current AppUser.Id, or null when nobody is signed in.
    ///
    /// Replaces HttpContext.Session.GetInt32("UserId"). Returns int? so that
    /// the existing "if (CurrentUserId is not int userId) return ..." guards
    /// in the controllers keep working unchanged.
    /// </summary>
    public static int? GetUserId(this ClaimsPrincipal principal)
    {
        var value = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(value, out var id) ? id : null;
    }
}
