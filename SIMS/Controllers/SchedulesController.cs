using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models;
using SIMS.Services;

namespace SIMS.Controllers;

[Authorize]
public sealed class SchedulesController(
    IScheduleService schedules,
    ICourseService courses,
    ITeacherService teachers,
    IStudentService students,
    IEnrollmentService enrollments,
    ITeacherReviewService reviews) : Controller
{
    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Board(
        string? teacherCode = null,
        string? studentNumber = null,
        string? courseCode = null,
        string? dayOfWeek = null,
        string? session = null)
    {
        var vm = new ScheduleBoardViewModel
        {
            TeacherCode = teacherCode,
            StudentNumber = studentNumber,
            CourseCode = courseCode,
            DayOfWeek = dayOfWeek,
            Session = session,
            Teachers = (await teachers.GetAllAsync()).Where(t => t.IsActive).ToList(),
            Students = (await students.GetAllAsync()).Where(s => s.IsActive).ToList(),
            Courses = await courses.GetAllAsync(),
            Items = await schedules.GetAllDetailsAsync(teacherCode, studentNumber, courseCode, dayOfWeek, session)
        };
        return View(vm);
    }

    [Authorize(Roles = "Teacher,Administrator")]
    public async Task<IActionResult> Teaching(string? teacherCode = null)
    {
        Teacher? targetTeacher = null;
        string displayName = User.Identity?.Name ?? "Teacher";

        if (User.IsInRole("Administrator") && !string.IsNullOrWhiteSpace(teacherCode))
        {
            targetTeacher = await teachers.GetByIdentityAsync(teacherCode, null, null);
            if (targetTeacher is not null) displayName = targetTeacher.FullName;
        }
        else if (User.IsInRole("Teacher"))
        {
            targetTeacher = await teachers.GetByIdentityAsync(
                User.FindFirstValue("teacher_code"),
                User.FindFirstValue(ClaimTypes.Email),
                User.Identity?.Name);
            if (targetTeacher is not null) displayName = targetTeacher.FullName;
        }

        List<ScheduleDetailItem> items;
        if (User.IsInRole("Administrator") && targetTeacher is null && string.IsNullOrWhiteSpace(teacherCode))
            items = await schedules.GetAllDetailsAsync();
        else
            items = await schedules.GetForTeacherAsync(targetTeacher, displayName);

        ViewBag.Teachers = User.IsInRole("Administrator")
            ? (await teachers.GetAllAsync()).Where(t => t.IsActive).ToList()
            : new List<Teacher>();

        var teacherReviews = targetTeacher is not null
            ? await reviews.GetByTeacherAsync(targetTeacher.TeacherCode)
            : (User.IsInRole("Administrator") ? await reviews.GetAllAsync() : new List<TeacherReview>());

        return View(new TeacherScheduleViewModel
        {
            Teacher = targetTeacher,
            DisplayName = displayName,
            Items = items,
            Reviews = teacherReviews
        });
    }

    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Index(
        string? teacherCode = null,
        string? studentNumber = null,
        string? courseCode = null,
        string? dayOfWeek = null,
        string? session = null)
    {
        var vm = new ScheduleBoardViewModel
        {
            TeacherCode = teacherCode,
            StudentNumber = studentNumber,
            CourseCode = courseCode,
            DayOfWeek = dayOfWeek,
            Session = session,
            Teachers = (await teachers.GetAllAsync()).Where(t => t.IsActive).ToList(),
            Students = (await students.GetAllAsync()).Where(s => s.IsActive).ToList(),
            Courses = await courses.GetAllAsync(),
            Items = await schedules.GetAllDetailsAsync(teacherCode, studentNumber, courseCode, dayOfWeek, session)
        };
        return View(vm);
    }

    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Create(string? dayOfWeek = null, string? session = null)
    {
        await LoadFormLookupsAsync();
        return View(new ClassSchedule
        {
            DayOfWeek = string.IsNullOrWhiteSpace(dayOfWeek) ? "Monday" : dayOfWeek,
            Session = string.IsNullOrWhiteSpace(session) ? ClassSchedule.SessionOptions[0] : session
        });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Create(ClassSchedule schedule, string[]? selectedStudents = null)
    {
        schedule.Id = "";
        schedule.StudentNumbers = selectedStudents?.ToList() ?? new List<string>();
        var result = await schedules.SaveAsync(schedule);
        if (!result.Ok)
        {
            ModelState.AddModelError("", result.Error);
            await LoadFormLookupsAsync();
            return View(schedule);
        }
        TempData["Success"] = $"Scheduled {schedule.CourseCode} for class {schedule.ClassName} on {schedule.DayOfWeek} ({schedule.Session}).";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Edit(string id)
    {
        var schedule = await schedules.GetAsync(id);
        if (schedule is null) return NotFound();
        await LoadFormLookupsAsync();
        return View(schedule);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Edit(string id, ClassSchedule schedule, string[]? selectedStudents = null)
    {
        if (id != schedule.Id) return BadRequest();
        schedule.StudentNumbers = selectedStudents?.ToList() ?? new List<string>();
        var result = await schedules.SaveAsync(schedule);
        if (!result.Ok)
        {
            ModelState.AddModelError("", result.Error);
            await LoadFormLookupsAsync();
            return View(schedule);
        }
        TempData["Success"] = "Schedule updated successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Delete(string id)
    {
        await schedules.DeleteAsync(id);
        TempData["Success"] = "Schedule entry deleted.";
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadFormLookupsAsync()
    {
        ViewBag.Courses = await courses.GetAllAsync();
        ViewBag.Teachers = (await teachers.GetAllAsync()).Where(t => t.IsActive).ToList();
        ViewBag.Students = (await students.GetAllAsync()).Where(s => s.IsActive).ToList();
        var allEnrollments = await enrollments.GetAllAsync();
        ViewBag.EnrollmentsByCourse = allEnrollments
            .GroupBy(e => e.CourseCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(x => x.StudentNumber).ToList(), StringComparer.OrdinalIgnoreCase);
    }
}
