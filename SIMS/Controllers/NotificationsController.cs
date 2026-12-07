using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models;
using SIMS.Services;

namespace SIMS.Controllers;

[Authorize]
public sealed class NotificationsController(
    INotificationService notifications,
    IStudentService students,
    ITeacherService teachers) : Controller
{
    private (string Role, string? StudentNumber, string? TeacherCode, string? Username, string UserKey) CurrentUserContext()
    {
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "";
        var stu = User.FindFirstValue("student_number");
        var tch = User.FindFirstValue("teacher_code");
        var uname = User.FindFirstValue("username");
        var key = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? uname ?? User.Identity?.Name ?? "";
        return (role, stu, tch, uname, key);
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var ctx = CurrentUserContext();
        var items = User.IsInRole("Administrator")
            ? await notifications.GetAllAsync()
            : await notifications.GetForUserAsync(ctx.Role, ctx.StudentNumber, ctx.TeacherCode, ctx.Username);

        ViewBag.UserKey = ctx.UserKey;
        if (User.IsInRole("Administrator"))
        {
            ViewBag.Students = (await students.GetAllAsync()).Where(s => s.IsActive).ToList();
            ViewBag.Teachers = (await teachers.GetAllAsync()).Where(t => t.IsActive).ToList();
        }
        return View(items);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Create(
        string title,
        string message,
        string category = "System",
        string targetRole = "All",
        string? targetCode = null,
        string? linkUrl = null)
    {
        var result = await notifications.CreateAsync(new Notification
        {
            Title = title,
            Message = message,
            Category = category,
            TargetRole = targetRole,
            TargetCode = targetCode ?? "",
            LinkUrl = linkUrl ?? "",
            CreatedBy = User.Identity?.Name ?? "Administrator"
        });
        if (result.Ok) TempData["Success"] = "Đã gửi thông báo thành công.";
        else TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkRead(string id, string? redirectUrl = null)
    {
        var ctx = CurrentUserContext();
        await notifications.MarkAsReadAsync(id, ctx.UserKey);
        if (!string.IsNullOrWhiteSpace(redirectUrl) && Url.IsLocalUrl(redirectUrl))
            return Redirect(redirectUrl);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead()
    {
        var ctx = CurrentUserContext();
        await notifications.MarkAllAsReadAsync(ctx.Role, ctx.StudentNumber, ctx.TeacherCode, ctx.Username, ctx.UserKey);
        TempData["Success"] = "Đã đánh dấu tất cả thông báo là đã đọc.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Delete(string id)
    {
        await notifications.DeleteAsync(id);
        TempData["Success"] = "Đã xoá thông báo.";
        return RedirectToAction(nameof(Index));
    }
}
