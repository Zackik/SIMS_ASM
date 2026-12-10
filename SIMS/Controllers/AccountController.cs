using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models;
using SIMS.Services;

namespace SIMS.Controllers;

public sealed class AccountController(IUserService users) : Controller
{
    [HttpGet]
    public IActionResult Login(string? returnUrl = null) { ViewBag.ReturnUrl = returnUrl; return View(); }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(string username, string password, string? returnUrl = null)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            ModelState.AddModelError("", "Enter your username or email and password.");
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }
        var user = await users.AuthenticateAsync(username.Trim(), password);
        if (user is null)
        {
            ModelState.AddModelError("", "Invalid username/email or password.");
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }
        await SignInUserAsync(user);
        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl);
        return RedirectToAction("Index", "Home");
    }

    private async Task SignInUserAsync(AppUser user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Name, user.DisplayName),
            new(ClaimTypes.Role, user.Role),
            new("username", user.Username)
        };
        if (!string.IsNullOrWhiteSpace(user.Email))
            claims.Add(new(ClaimTypes.Email, user.Email));
        if (!string.IsNullOrWhiteSpace(user.StudentNumber))
            claims.Add(new("student_number", user.StudentNumber));
        if (!string.IsNullOrWhiteSpace(user.TeacherCode))
            claims.Add(new("teacher_code", user.TeacherCode));

        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
    }

    [Authorize, HttpGet]
    public IActionResult ChangePassword() => View();

    [Authorize, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(string currentPassword, string newPassword, string confirmPassword)
    {
        if (string.IsNullOrWhiteSpace(currentPassword) || string.IsNullOrWhiteSpace(newPassword))
        {
            ModelState.AddModelError("", "Enter your current and new password.");
            return View();
        }
        if (newPassword != confirmPassword)
        {
            ModelState.AddModelError("", "New password and confirmation do not match.");
            return View();
        }
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        var result = await users.ChangePasswordAsync(userId, currentPassword, newPassword);
        if (!result.Ok)
        {
            ModelState.AddModelError("", result.Error);
            return View();
        }
        TempData["Success"] = "Password updated successfully.";
        return RedirectToAction("Index", "Home");
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Index", "Home");
    }

    public IActionResult Denied() => View();
}
