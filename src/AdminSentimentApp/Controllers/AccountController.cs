using System.Security.Claims;
using AdminSentimentApp.Data;
using AdminSentimentApp.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AdminSentimentApp.Controllers;

public class AccountController : Controller
{
    private readonly AdminDataService _db;

    public AccountController(AdminDataService db)
    {
        _db = db;
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToLocal(returnUrl);
        }

        return View(new AdminLoginInput { ReturnUrl = returnUrl });
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(AdminLoginInput input)
    {
        if (!ModelState.IsValid)
        {
            return View(input);
        }

        var (ok, user) = await _db.AuthenticateAdminAsync(input.Email, input.Password);
        if (!ok || user is null)
        {
            ModelState.AddModelError(string.Empty, "Invalid seller email or password.");
            return View(input);
        }

        await SignInAdminAsync(user, input.RememberMe);
        TempData["Success"] = $"Signed in to VibeSense AI as {user.FullName}.";
        return RedirectToLocal(input.ReturnUrl);
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Register(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToLocal(returnUrl);
        }

        return View(new AdminRegisterInput { ReturnUrl = returnUrl });
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(AdminRegisterInput input)
    {
        if (!ModelState.IsValid)
        {
            return View(input);
        }

        var (ok, error, user) = await _db.RegisterAdminAsync(input);
        if (!ok || user is null)
        {
            ModelState.AddModelError(string.Empty, error ?? "Could not create seller account.");
            return View(input);
        }

        await SignInAdminAsync(user, rememberMe: true);
        TempData["Success"] = $"Seller account created! Welcome to VibeSense AI, {user.FullName}.";
        return RedirectToLocal(input.ReturnUrl);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        TempData["Success"] = "You have been signed out of VibeSense AI.";
        return RedirectToAction(nameof(Login));
    }

    private async Task SignInAdminAsync(AdminUser user, bool rememberMe)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, user.Role),
            new("StoreName", user.StoreName)
        };

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties
            {
                IsPersistent = rememberMe,
                ExpiresUtc = DateTimeOffset.UtcNow.AddDays(7)
            });
    }

    private IActionResult RedirectToLocal(string? returnUrl)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }
        return RedirectToAction("Index", "Dashboard");
    }
}
