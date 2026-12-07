using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models;
using SIMS.Services;

namespace SIMS.Controllers;

[Authorize(Roles = "Administrator,Teacher")]
public sealed class MarksController(
    IMarkService marks,
    IStudentService students,
    ICourseService courses,
    ITeacherService teachers,
    IScheduleService schedules) : Controller
{
    private async Task<TeacherScope?> GetTeacherScopeIfTeacherAsync()
    {
        if (!User.IsInRole("Teacher")) return null;
        var teacher = await teachers.GetByIdentityAsync(
            User.FindFirstValue("teacher_code"),
            User.FindFirstValue(ClaimTypes.Email),
            User.Identity?.Name);
        return await schedules.GetTeacherScopeAsync(teacher, User.Identity?.Name);
    }

    public async Task<IActionResult> Index(string? studentNumber = null, string? courseCode = null)
    {
        var scope = await GetTeacherScopeIfTeacherAsync();
        var allStudents = await students.GetAllAsync();
        var allCourses = await courses.GetAllAsync();
        var studentNames = allStudents.ToDictionary(s => s.StudentNumber, s => s.FullName, StringComparer.OrdinalIgnoreCase);
        var courseNames = allCourses.ToDictionary(c => c.Code, c => c.Name, StringComparer.OrdinalIgnoreCase);

        var rawMarks = await marks.GetAllAsync(studentNumber, courseCode);
        if (scope is not null)
            rawMarks = rawMarks.Where(m => scope.CanManageMark(m.StudentNumber, m.CourseCode)).ToList();

        var items = rawMarks
            .Select(m => new MarkListItem
            {
                Mark = m,
                StudentName = studentNames.TryGetValue(m.StudentNumber, out var sn) ? sn : m.StudentNumber,
                CourseName = courseNames.TryGetValue(m.CourseCode, out var cn) ? cn : m.CourseCode
            })
            .ToList();

        ViewBag.Students = scope is not null
            ? allStudents.Where(s => scope.CanAccessStudent(s.StudentNumber)).ToList()
            : allStudents;
        ViewBag.Courses = scope is not null
            ? allCourses.Where(c => scope.CanAccessCourse(c.Code)).ToList()
            : allCourses;
        ViewBag.StudentNumber = studentNumber;
        ViewBag.CourseCode = courseCode;
        return View(items);
    }

    public async Task<IActionResult> Create(string? studentNumber = null, string? courseCode = null)
    {
        var scope = await GetTeacherScopeIfTeacherAsync();
        if (scope is not null)
        {
            if (!string.IsNullOrWhiteSpace(studentNumber) && !scope.CanAccessStudent(studentNumber))
                return Forbid();
            if (!string.IsNullOrWhiteSpace(courseCode) && !scope.CanAccessCourse(courseCode))
                return Forbid();
            if (!string.IsNullOrWhiteSpace(studentNumber) && !string.IsNullOrWhiteSpace(courseCode) && !scope.CanManageMark(studentNumber, courseCode))
                return Forbid();
        }
        await LoadDropdownsAsync(scope);
        return View(new Mark
        {
            StudentNumber = studentNumber ?? "",
            CourseCode = courseCode ?? ""
        });
    }
    

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Mark mark)
    {
        var scope = await GetTeacherScopeIfTeacherAsync();
        if (scope is not null && !scope.CanManageMark((mark.StudentNumber ?? "").Trim(), (mark.CourseCode ?? "").Trim()))
            return Forbid();

        if (!ModelState.IsValid)
        {
            await LoadDropdownsAsync(scope);
            return View(mark);
        }
        mark.Id = "";
        var result = await marks.SaveAsync(mark);
        if (!result.Ok)
        {
            ModelState.AddModelError("", result.Error);
            await LoadDropdownsAsync(scope);
            return View(mark);
        }
        TempData["Success"] = "Grade saved.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(string id)
    {
        var mark = await marks.GetAsync(id);
        if (mark is null) return NotFound();

        var scope = await GetTeacherScopeIfTeacherAsync();
        if (scope is not null && !scope.CanManageMark(mark.StudentNumber, mark.CourseCode))
            return Forbid();

        await LoadDropdownsAsync(scope);
        return View(mark);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, Mark mark)
    {
        if (id != mark.Id) return BadRequest();
        var existing = await marks.GetAsync(id);
        if (existing is null) return NotFound();

        var scope = await GetTeacherScopeIfTeacherAsync();
        if (scope is not null &&
            (!scope.CanManageMark(existing.StudentNumber, existing.CourseCode) ||
             !scope.CanManageMark((mark.StudentNumber ?? "").Trim(), (mark.CourseCode ?? "").Trim())))
        {
            return Forbid();
        }

        if (!ModelState.IsValid)
        {
            await LoadDropdownsAsync(scope);
            return View(mark);
        }
        var result = await marks.SaveAsync(mark);
        if (!result.Ok)
        {
            ModelState.AddModelError("", result.Error);
            await LoadDropdownsAsync(scope);
            return View(mark);
        }
        TempData["Success"] = "Grade updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        var existing = await marks.GetAsync(id);
        if (existing is not null)
        {
            var scope = await GetTeacherScopeIfTeacherAsync();
            if (scope is not null && !scope.CanManageMark(existing.StudentNumber, existing.CourseCode))
                return Forbid();
        }
        await marks.DeleteAsync(id);
        TempData["Success"] = "Grade deleted.";
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadDropdownsAsync(TeacherScope? scope)
    {
        var allStudents = await students.GetAllAsync();
        var allCourses = await courses.GetAllAsync();
        ViewBag.Students = scope is not null
            ? allStudents.Where(s => scope.CanAccessStudent(s.StudentNumber)).ToList()
            : allStudents;
        ViewBag.Courses = scope is not null
            ? allCourses.Where(c => scope.CanAccessCourse(c.Code)).ToList()
          
          
            : allCourses;
    }
}
