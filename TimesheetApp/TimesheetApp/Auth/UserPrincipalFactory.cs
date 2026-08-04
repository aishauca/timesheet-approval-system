using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using TimesheetApp.Models;

namespace TimesheetApp.Auth;

public sealed class UserPrincipalFactory : IUserPrincipalFactory
{
    public ClaimsPrincipal Create(AppUser user, string authMethod)
    {
        // The three constructor arguments all matter:
        //
        //  authenticationType : any non-null string. A ClaimsIdentity built
        //                       with the parameterless constructor reports
        //                       IsAuthenticated == false no matter how many
        //                       claims it holds. This is the usual cause of
        //                       "I signed in but [Authorize] still rejects me".
        //  nameType           : which claim User.Identity.Name reads.
        //  roleType           : which claim User.IsInRole and
        //                       [Authorize(Roles = "...")] read.
        var identity = new ClaimsIdentity(
            authenticationType: CookieAuthenticationDefaults.AuthenticationScheme,
            nameType: ClaimTypes.Name,
            roleType: ClaimTypes.Role);

        // NameIdentifier carries AppUser.Id. Every controller reads the current
        // user id from here, replacing Session.GetInt32("UserId").
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()));
        identity.AddClaim(new Claim(ClaimTypes.Name, user.Name));
        identity.AddClaim(new Claim(ClaimTypes.Email, user.Email));

        // Role is stored as the enum's name ("Employee" / "Supervisor" / "HR")
        // so that [Authorize(Roles = "Supervisor")] matches on a readable
        // string rather than on "1".
        identity.AddClaim(new Claim(ClaimTypes.Role, user.Role.ToString()));

        identity.AddClaim(new Claim(AppClaimTypes.AuthMethod, authMethod));

        return new ClaimsPrincipal(identity);
    }
}
