using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models;
using SIMS.Services;

namespace SIMS.Controllers;

[Authorize]
public sealed class CoursesController(
    ICourseService courses,
    IStudentService students,
    ITeacherService teachers,
    IEnrollmentService enrollments,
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

    public async Task<IActionResult> Index()
    {
        var allCourses = await courses.GetAllAsync();

        if (User.IsInRole("Student"))
        {
            var student = await students.GetByIdentityAsync(
                User.FindFirstValue("student_number"),
                User.FindFirstValue(ClaimTypes.Email));
            if (student is not null)
            {
                var enrolled = await enrollments.GetByStudentAsync(student.StudentNumber);
                ViewBag.EnrolledCodes = enrolled.Select(e => e.CourseCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
            }
            return View(allCourses);
        }

        if (User.IsInRole("Teacher"))
        {
            var scope = await GetCurrentTeacherScopeAsync();
            var myCourses = allCourses.Where(c => scope.CanAccessCourse(c.Code)).ToList();
            ViewBag.StudentCountByCourse = scope.StudentsByCourse.ToDictionary(kv => kv.Key, kv => kv.Value.Count, StringComparer.OrdinalIgnoreCase);
            return View(myCourses);
        }

        var activeStudentNums = (await students.GetAllAsync())
            .Where(s => s.IsActive)
            .Select(s => s.StudentNumber)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var allEnrollments = await enrollments.GetAllAsync();
        ViewBag.StudentCountByCourse = allEnrollments
            .Where(e => activeStudentNums.Contains(e.StudentNumber))
            .GroupBy(e => e.CourseCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(x => x.StudentNumber).Distinct(StringComparer.OrdinalIgnoreCase).Count(), StringComparer.OrdinalIgnoreCase);

        return View(allCourses);
    }

    [Authorize(Roles = "Administrator,Teacher")]
    public async Task<IActionResult> Students(string id)
    {
        var allCourses = await courses.GetAllAsync();
        var course = allCourses.FirstOrDefault(c => c.Id == id || c.Code.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (course is null) return NotFound();

        TeacherScope? scope = null;
        if (User.IsInRole("Teacher"))
        {
            scope = await GetCurrentTeacherScopeAsync();
            if (!scope.CanAccessCourse(course.Code))
                return Forbid();
        }

        var courseEnrollments = await enrollments.GetByCourseAsync(course.Code);
        var enrolledMap = courseEnrollments
            .GroupBy(e => e.StudentNumber, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().EnrolledAt, StringComparer.OrdinalIgnoreCase);

        var activeStudents = (await students.GetAllAsync()).Where(s => s.IsActive).ToList();
        List<Student> enrolledStudents;
        if (scope is not null)
        {
            var allowed = scope.StudentsByCourse.TryGetValue(course.Code, out var set)
                ? set
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            enrolledStudents = activeStudents
                .Where(s => allowed.Contains(s.StudentNumber))
                .OrderBy(s => s.FullName)
                .ToList();
        }
        else
        {
            enrolledStudents = activeStudents
                .Where(s => enrolledMap.ContainsKey(s.StudentNumber))
                .OrderBy(s => s.FullName)
                .ToList();
        }

        var availableStudents = User.IsInRole("Administrator")
            ? activeStudents.Where(s => !enrolledMap.ContainsKey(s.StudentNumber)).OrderBy(s => s.FullName).ToList()
            : new List<Student>();

        return View(new CourseStudentsViewModel
        {
            Course = course,
            EnrolledStudents = enrolledStudents,
            AvailableStudents = availableStudents,
            EnrolledAtMap = enrolledMap
        });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> AddStudents(string id, string[]? studentNumbers = null, string? studentNumber = null)
    {
        var allCourses = await courses.GetAllAsync();
        var course = allCourses.FirstOrDefault(c => c.Id == id || c.Code.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (course is null) return NotFound();

        var list = new List<string>();
        if (studentNumbers is not null) list.AddRange(studentNumbers);
        if (!string.IsNullOrWhiteSpace(studentNumber)) list.Add(studentNumber);

        var result = await enrollments.EnrollStudentsInCourseAsync(course.Code, list);
        if (result.Added > 0)
            TempData["Success"] = $"Đã thêm {result.Added} sinh viên vào khóa học {course.Code}.";
        else
            TempData["Error"] = result.Error;

        return RedirectToAction(nameof(Students), new { id = course.Id });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> RemoveStudent(string id, string studentNumber)
    {
        var allCourses = await courses.GetAllAsync();
        var course = allCourses.FirstOrDefault(c => c.Id == id || c.Code.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (course is null) return NotFound();

        var result = await enrollments.DropAsync(studentNumber, course.Code);
        if (result.Ok)
            TempData["Success"] = $"Đã xoá sinh viên {studentNumber} khỏi khóa học {course.Code}.";
        else
            TempData["Error"] = result.Error;

        return RedirectToAction(nameof(Students), new { id = course.Id });
    }

    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Create()
    {
        ViewBag.Teachers = (await teachers.GetAllAsync()).Where(t => t.IsActive).ToList();
        return View(new Course());
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Create(Course course)
    {
        if (!ModelState.IsValid)
        {
            ViewBag.Teachers = (await teachers.GetAllAsync()).Where(t => t.IsActive).ToList();
            return View(course);
        }
        course.Id = "";
        var result = await courses.SaveAsync(course);
        if (!result.Ok)
        {
            ModelState.AddModelError("", result.Error);
            ViewBag.Teachers = (await teachers.GetAllAsync()).Where(t => t.IsActive).ToList();
            return View(course);
        }
        TempData["Success"] = "Course created.";
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Edit(string id)
    {
        var course = (await courses.GetAllAsync()).FirstOrDefault(x => x.Id == id);
        if (course is null) return NotFound();
        ViewBag.Teachers = (await teachers.GetAllAsync()).Where(t => t.IsActive).ToList();
        return View(course);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Edit(string id, Course course)
    {
        if (id != course.Id) return BadRequest();
        if (!ModelState.IsValid)
        {
            ViewBag.Teachers = (await teachers.GetAllAsync()).Where(t => t.IsActive).ToList();
            return View(course);
        }
        var result = await courses.SaveAsync(course);
        if (!result.Ok)
        {
            ModelState.AddModelError("", result.Error);
            ViewBag.Teachers = (await teachers.GetAllAsync()).Where(t => t.IsActive).ToList();
            return View(course);
        }
        TempData["Success"] = "Course updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Delete(string id)
    {
        await courses.DeleteAsync(id);
        TempData["Success"] = "Course deleted.";
        return RedirectToAction(nameof(Index));
    }
}
