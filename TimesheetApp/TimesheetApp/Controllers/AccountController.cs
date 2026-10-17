using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TimesheetApp.Auth;
using TimesheetApp.Data;

namespace TimesheetApp.Controllers;

[AllowAnonymous]
public class AccountController : Controller
{
    private readonly AppDbContext _db;
    private readonly IUserPrincipalFactory _principalFactory;
    private readonly IWebHostEnvironment _env;

    public AccountController(
        AppDbContext db,
        IUserPrincipalFactory principalFactory,
        IWebHostEnvironment env)
    {
        _db = db;
        _principalFactory = principalFactory;
        _env = env;
    }

    public async Task<IActionResult> Login()
    {
        // The picker only makes sense in Development. In any other environment
        // there is nothing to show yet, so send an empty list rather than
        // leaking the full user table to an anonymous visitor.
        var users = _env.IsDevelopment()
            ? await _db.Users.AsNoTracking().OrderBy(u => u.Id).ToListAsync()
            : new();

        return View(users);
    }

    /// <summary>
    /// Development-only user switch. This is an authentication bypass: it signs
    /// in as any user with no credential at all. The environment check is the
    /// security control — hiding the buttons in the view is not, because a
    /// hand-crafted POST would still reach this action.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Select(int id, string? returnUrl = null)
    {
        if (!_env.IsDevelopment())
            return NotFound();

        var user = await _db.Users.FindAsync(id);
        if (user is null)
            return NotFound();

        var principal = _principalFactory.Create(user, AppClaimTypes.AuthMethodLocal);

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal);

        // Url.IsLocalUrl blocks an open redirect: without it,
        // ?returnUrl=https://evil.example turns this app into a redirector
        // that phishing pages can borrow our domain's credibility from.
        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            return Redirect(returnUrl);

        return RedirectToAction("Index", "Home");
    }

    /// <summary>
    /// Starts the Microsoft sign-in. Challenge() invokes the OIDC handler,
    /// which generates the state, nonce and PKCE verifier, stores them in
    /// correlation cookies, and validates them on the way back.
    ///
    /// Never hand-build the login.microsoftonline.com URL instead — doing so
    /// skips all of that and reopens CSRF and token-replay.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ExternalLogin(string? returnUrl = null)
    {
        // POST, not GET, and antiforgery-protected: a GET login-initiation
        // endpoint can be triggered from an attacker's page, which in some
        // flows logs the victim into an account the attacker controls.
        var redirectUrl = Url.Action(nameof(ExternalLoginCallback), "Account", new { returnUrl });
        var properties = new AuthenticationProperties { RedirectUri = redirectUrl };

        return Challenge(properties, OpenIdConnectDefaults.AuthenticationScheme);
    }

    /// <summary>
    /// Where the user lands after a successful Microsoft sign-in. Deliberately
    /// almost empty — by this point the handler has already run
    /// OnTokenValidated and the cookie scheme has issued the cookie.
    /// </summary>
    [HttpGet]
    public IActionResult ExternalLoginCallback(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated != true)
            return RedirectToAction(nameof(Login), new { error = "sso_failed" });

        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            return Redirect(returnUrl);

        return RedirectToAction("Index", "Home");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        var isSso = User.FindFirst(AppClaimTypes.AuthMethod)?.Value
                    == AppClaimTypes.AuthMethodSso;

        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        if (!isSso)
            return RedirectToAction(nameof(Login));

        // Deleting our cookie only ends OUR session. Microsoft's own session
        // cookie lives on login.microsoftonline.com and is untouched, so the
        // next "Sign in with Microsoft" click would log straight back in with
        // no prompt and logout would look broken. This ends both.
        var properties = new AuthenticationProperties
        {
            RedirectUri = Url.Action(nameof(Login), "Account")
        };

        return SignOut(properties, OpenIdConnectDefaults.AuthenticationScheme);
    }

    /// <summary>
    /// Shown when the user is authenticated but not allowed here — an Employee
    /// opening /Hr/Approved, or an SSO sign-in this app refuses.
    /// </summary>
    public IActionResult AccessDenied(string? reason = null)
    {
        // Reason codes are mapped to text here rather than passed as a message
        // in the query string. Reflecting arbitrary query text into a view is
        // a content-injection route; a closed set of codes cannot be abused.
        ViewData["Reason"] = reason switch
        {
            "not_provisioned" => "Your account is not registered in the timesheet system. Contact HR.",
            "wrong_domain"    => "Only @ucentralasia.org accounts may sign in.",
            "wrong_tenant"    => "Your account is not part of this organisation.",
            "missing_claims"  => "Sign-in failed: Microsoft returned an incomplete profile.",
            _                 => "You are signed in, but your role does not allow this page."
        };

        return View();
    }
}
