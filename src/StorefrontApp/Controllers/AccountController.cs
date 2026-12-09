using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StorefrontApp.Data;
using StorefrontApp.Models;

namespace StorefrontApp.Controllers;

public class AccountController : Controller
{
    private readonly StoreDataService _store;

    public AccountController(StoreDataService store)
    {
        _store = store;
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToLocal(returnUrl);
        }

        return View(new BuyerLoginInput { ReturnUrl = returnUrl });
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(BuyerLoginInput input)
    {
        if (!ModelState.IsValid)
        {
            return View(input);
        }

        var (ok, user) = await _store.AuthenticateUserAsync(input.Email, input.Password);
        if (!ok || user is null)
        {
            ModelState.AddModelError(string.Empty, "Invalid email address or password.");
            return View(input);
        }

        await SignInBuyerAsync(user, input.RememberMe);
        TempData["Success"] = $"Welcome back, {user.FullName}!";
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

        return View(new BuyerRegisterInput { ReturnUrl = returnUrl });
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(BuyerRegisterInput input)
    {
        if (!ModelState.IsValid)
        {
            return View(input);
        }

        var (ok, error, user) = await _store.RegisterUserAsync(input);
        if (!ok || user is null)
        {
            ModelState.AddModelError(string.Empty, error ?? "Could not create account.");
            return View(input);
        }

        await SignInBuyerAsync(user, rememberMe: true);
        TempData["Success"] = $"Account created! Welcome to TechVibe, {user.FullName}.";
        return RedirectToLocal(input.ReturnUrl);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateProfile(string fullName, string? phoneNumber, string? state, string? pincode, string? returnUrl)
    {
        var email = User.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrWhiteSpace(email))
        {
            return RedirectToAction(nameof(Login));
        }

        var updated = await _store.UpdateUserProfileAsync(email, fullName, phoneNumber, state, pincode);
        if (updated is not null)
        {
            await SignInBuyerAsync(updated, rememberMe: true);
            TempData["Success"] = "Delivery profile updated.";
        }

        return RedirectToLocal(returnUrl);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        HttpContext.Session.SaveCustomerProfile(new CustomerSessionProfile());
        TempData["Success"] = "You have been signed out.";
        return RedirectToAction(nameof(Login));
    }

    private async Task SignInBuyerAsync(BuyerUser user, bool rememberMe)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, "Buyer")
        };

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties
            {
                IsPersistent = rememberMe,
                ExpiresUtc = DateTimeOffset.UtcNow.AddDays(30)
            });

        HttpContext.Session.SaveCustomerProfile(new CustomerSessionProfile
        {
            Name = user.FullName,
            Email = user.Email,
            PhoneNumber = user.PhoneNumber,
            State = user.State,
            Pincode = user.Pincode
        });
    }

    private IActionResult RedirectToLocal(string? returnUrl)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }
        return RedirectToAction("Index", "Home");
    }
}
