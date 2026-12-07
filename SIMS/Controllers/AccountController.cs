using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models;
using SIMS.Services;

namespace SIMS.Controllers;

public sealed class AccountController(IUserService users, IStudentService students, INotificationService notifications) : Controller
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

    [HttpGet]
    public IActionResult Register() => View();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(
        string fullName,
        string email,
        string password,
        string confirmPassword,
        string? studentNumber = null,
        string? course = null)
    {
        ViewBag.FullName = fullName;
        ViewBag.Email = email;
        ViewBag.StudentNumber = studentNumber;
        ViewBag.Course = course;

        if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            ModelState.AddModelError("", "Vui lòng nhập đầy đủ họ tên, email và mật khẩu.");
            return View();
        }
        if (password.Length < 6)
        {
            ModelState.AddModelError("", "Mật khẩu phải có ít nhất 6 ký tự.");
            return View();
        }
        if (password != confirmPassword)
        {
            ModelState.AddModelError("", "Mật khẩu xác nhận không khớp.");
            return View();
        }

        var existingStudents = await students.GetAllAsync();
        var code = (studentNumber ?? "").Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code))
        {
            int seq = existingStudents.Count + 101;
            code = $"BH{seq:00000}";
            while (existingStudents.Any(s => s.StudentNumber.Equals(code, StringComparison.OrdinalIgnoreCase)))
            {
                seq++;
                code = $"BH{seq:00000}";
            }
        }

        var student = new Student
        {
            StudentNumber = code,
            FullName = fullName.Trim(),
            Email = email.Trim(),
            Course = string.IsNullOrWhiteSpace(course) ? "BTEC Computing" : course.Trim(),
            EnrollmentDate = DateTime.Today,
            IsActive = true
        };

        var result = await students.SaveAsync(student, password);
        if (!result.Ok)
        {
            ModelState.AddModelError("", result.Error);
            return View();
        }

        await notifications.CreateAsync(new Notification
        {
            Title = $"Tài khoản sinh viên {student.StudentNumber} đã sẵn sàng",
            Message = $"Chào mừng {student.FullName} gia nhập BTEC FPT! Hãy chọn môn học và theo dõi lịch học của bạn.",
            Category = "System",
            TargetRole = "Student",
            TargetCode = student.StudentNumber,
            LinkUrl = "/Portal/Courses",
            CreatedBy = "BTEC Admissions"
        });

        var authed = await users.AuthenticateAsync(student.Email, password);
        if (authed is not null)
        {
            await SignInUserAsync(authed);
            TempData["Success"] = $"Đăng ký thành công! Mã sinh viên của bạn là {student.StudentNumber}.";
            return RedirectToAction("Index", "Home");
        }

        TempData["Success"] = "Đăng ký thành công! Vui lòng đăng nhập.";
        return RedirectToAction(nameof(Login));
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
