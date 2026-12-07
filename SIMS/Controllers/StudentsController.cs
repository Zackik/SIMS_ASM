using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models;
using SIMS.Services;

namespace SIMS.Controllers;

[Authorize]
public sealed class StudentsController(
    IStudentService students,
    ITeacherService teachers,
    IEnrollmentService enrollments,
    ICourseService courses,
    IMarkService marks,
    IScheduleService schedules) : Controller
{
    private async Task<TeacherScope> GetCurrentTeacherScopeAsync()
    {
        var teacher = await teachers.GetByIdentityAsync(
            User.FindFirstValue("teacher_code"),
            User.FindFirstValue(ClaimTypes.Email),
            User.Identity?.Name);
        return await schedules.GetTeacherScopeAsync(teacher, User.Identity?.Name);
    }

    [Authorize(Roles = "Administrator,Teacher")]
    public async Task<IActionResult> Index(string? search)
    {
        ViewBag.Search = search;
        var list = await students.GetAllAsync(search);
        if (User.IsInRole("Teacher"))
        {
            var scope = await GetCurrentTeacherScopeAsync();
            list = list.Where(s => scope.CanAccessStudent(s.StudentNumber)).ToList();
        }
        return View(list);
    }

    [Authorize(Roles = "Administrator,Teacher")]
    public async Task<IActionResult> Details(string id)
    {
        var student = await students.GetAsync(id);
        if (student is null) return NotFound();

        TeacherScope? scope = null;
        if (User.IsInRole("Teacher"))
        {
            scope = await GetCurrentTeacherScopeAsync();
            if (!scope.CanAccessStudent(student.StudentNumber))
                return Forbid();
        }

        var studentEnrollments = await enrollments.GetByStudentAsync(student.StudentNumber);
        var allCourseList = await courses.GetAllAsync();
        var allCourses = allCourseList.ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
        var enrolledCodes = studentEnrollments.Select(e => e.CourseCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var studentMarks = await marks.GetAllAsync(studentNumber: student.StudentNumber);
        var studentSchedules = await schedules.GetForStudentAsync(student.StudentNumber);

        var enrolledCourses = studentEnrollments
            .Select(e => allCourses.TryGetValue(e.CourseCode, out var c) ? c : new Course { Code = e.CourseCode, Name = e.CourseCode })
            .OrderBy(c => c.Code)
            .ToList();

        if (scope is not null)
        {
            enrolledCourses = enrolledCourses.Where(c => scope.CanManageMark(student.StudentNumber, c.Code)).ToList();
            studentMarks = studentMarks.Where(m => scope.CanManageMark(student.StudentNumber, m.CourseCode)).ToList();
            studentSchedules = scope.Schedules
                .Where(sc => sc.Students.Any(st => st.StudentNumber.Equals(student.StudentNumber, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        ViewBag.EnrolledCourses = enrolledCourses;
        ViewBag.AvailableCourses = User.IsInRole("Administrator")
            ? allCourseList.Where(c => !enrolledCodes.Contains(c.Code)).OrderBy(c => c.Code).ToList()
            : new List<Course>();
        ViewBag.Marks = studentMarks;
        ViewBag.Schedules = studentSchedules;
        return View(student);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> EnrollCourse(string id, string courseCode)
    {
        var student = await students.GetAsync(id);
        if (student is null) return NotFound();

        var result = await enrollments.EnrollAsync(student.StudentNumber, courseCode);
        if (result.Ok)
            TempData["Success"] = $"Đã thêm {student.FullName} vào khóa học {courseCode.ToUpperInvariant()}.";
        else
            TempData["Error"] = result.Error;

        return RedirectToAction(nameof(Details), new { id = student.Id });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> DropCourse(string id, string courseCode)
    {
        var student = await students.GetAsync(id);
        if (student is null) return NotFound();

        var result = await enrollments.DropAsync(student.StudentNumber, courseCode);
        if (result.Ok)
            TempData["Success"] = $"Đã xoá khóa học {courseCode.ToUpperInvariant()} của {student.FullName}.";
        else
            TempData["Error"] = result.Error;

        return RedirectToAction(nameof(Details), new { id = student.Id });
    }

    [Authorize(Roles = "Administrator")]
    public IActionResult Create() => View(new Student());

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Create(Student student, string? initialPassword = null)
    {
        if (!ModelState.IsValid) return View(student);
        student.Id = "";
        var result = await students.SaveAsync(student, initialPassword);
        if (!result.Ok) { ModelState.AddModelError("", result.Error); return View(student); }
        var passwordNote = string.IsNullOrWhiteSpace(initialPassword) ? "Student123!" : initialPassword;
        TempData["Success"] = $"Student created. Login email: {student.Email} (initial password: {passwordNote}).";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Edit(string id)
    {
        var student = await students.GetAsync(id);
        return student is null ? NotFound() : View(student);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Edit(string id, Student student, string? initialPassword = null)
    {
        if (id != student.Id) return BadRequest();
        if (!ModelState.IsValid) return View(student);
        var result = await students.SaveAsync(student, initialPassword);
        if (!result.Ok) { ModelState.AddModelError("", result.Error); return View(student); }
        TempData["Success"] = "Student updated successfully.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Delete(string id)
    {
        await students.DeleteAsync(id);
        TempData["Success"] = "Student deleted.";
        return RedirectToAction(nameof(Index));
    }
}
