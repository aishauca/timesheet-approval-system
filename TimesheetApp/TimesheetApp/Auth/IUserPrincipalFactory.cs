using System.Security.Claims;
using TimesheetApp.Models;

namespace TimesheetApp.Auth;

/// <summary>
/// Single definition of what a signed-in user looks like.
///
/// Why an interface rather than a static helper: more than one code path
/// signs a user in (the development role switcher today, Entra SSO next).
/// If each built its own claim set they would drift, and a path that forgot
/// the role claim would fail authorization in a way that is hard to spot.
/// </summary>
public interface IUserPrincipalFactory
{
    ClaimsPrincipal Create(AppUser user, string authMethod);
}
