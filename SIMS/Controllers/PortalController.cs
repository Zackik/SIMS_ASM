using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models;
using SIMS.Services;

namespace SIMS.Controllers;

[Authorize(Roles = "Student")]
public sealed class PortalController(
    IStudentService students,
    ICourseService courses,
    IEnrollmentService enrollments,
    IMarkService marks,
    IScheduleService schedules,
    ITeacherReviewService reviews) : Controller
{
    private async Task<Student?> ResolveCurrentStudentAsync() =>
        await students.GetByIdentityAsync(
            User.FindFirstValue("student_number"),
            User.FindFirstValue(ClaimTypes.Email));

    [HttpGet]
    public async Task<IActionResult> Courses(string? search)
    {
        var student = await ResolveCurrentStudentAsync();
        if (student is null)
        {
            TempData["Error"] = "No student profile is linked to your account.";
            return RedirectToAction("Index", "Home");
        }

        var allCourses = await courses.GetAllAsync();
        var myEnrollments = await enrollments.GetByStudentAsync(student.StudentNumber);
        var myMarks = await marks.GetAllAsync(studentNumber: student.StudentNumber);

        var enrolledMap = myEnrollments.ToDictionary(e => e.CourseCode, StringComparer.OrdinalIgnoreCase);

        var enrolledItems = allCourses
            .Where(c => enrolledMap.ContainsKey(c.Code))
            .Select(c =>
            {
                var courseMarks = myMarks.Where(m => m.CourseCode.Equals(c.Code, StringComparison.OrdinalIgnoreCase)).ToList();
                return new EnrolledCourseItem
                {
                    Course = c,
                    EnrolledAt = enrolledMap[c.Code].EnrolledAt,
                    MarkCount = courseMarks.Count,
                    AverageScore = courseMarks.Count > 0 ? Math.Round(courseMarks.Average(m => m.Score), 1) : null
                };
            })
            .OrderBy(x => x.Course.Code)
            .ToList();

        var available = allCourses
            .Where(c => !enrolledMap.ContainsKey(c.Code))
            .Where(c => string.IsNullOrWhiteSpace(search)
                || c.Code.Contains(search, StringComparison.OrdinalIgnoreCase)
                || c.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                || c.TeacherName.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(c => c.Code)
            .ToList();

        return View(new StudentCoursesViewModel
        {
            Student = student,
            Search = search,
            EnrolledCourses = enrolledItems,
            AvailableCourses = available
        });
    }

    [HttpGet]
    public async Task<IActionResult> Schedule()
    {
        var student = await ResolveCurrentStudentAsync();
        if (student is null)
        {
            TempData["Error"] = "No student profile is linked to your account.";
            return RedirectToAction("Index", "Home");
        }

        var items = await schedules.GetForStudentAsync(student.StudentNumber);
        var myReviews = await reviews.GetByStudentAsync(student.StudentNumber);
        return View(new StudentScheduleViewModel
        {
            Student = student,
            Items = items,
            MyReviews = myReviews
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReviewTeacher(
        string teacherCode,
        string courseCode,
        string? className = null,
        int rating = 5,
        int teachingQuality = 5,
        int supportiveness = 5,
        string? comment = null,
        string? returnTo = null)
    {
        var student = await ResolveCurrentStudentAsync();
        if (student is null) return Forbid();

        var result = await reviews.SaveReviewAsync(new TeacherReview
        {
            StudentNumber = student.StudentNumber,
            TeacherCode = teacherCode,
            CourseCode = courseCode,
            ClassName = className ?? "",
            Rating = rating,
            TeachingQuality = teachingQuality,
            Supportiveness = supportiveness,
            Comment = comment ?? ""
        });

        if (result.Ok)
            TempData["Success"] = $"Đã gửi đánh giá cho giáo viên lớp {courseCode.ToUpperInvariant()}.";
        else
            TempData["Error"] = result.Error;

        if (returnTo == "Courses") return RedirectToAction(nameof(Courses));
        return RedirectToAction(nameof(Schedule));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Enroll(string courseCode, string? returnTo = null)
    {
        var student = await ResolveCurrentStudentAsync();
        if (student is null) return Forbid();

        var result = await enrollments.EnrollAsync(student.StudentNumber, courseCode);
        if (result.Ok) TempData["Success"] = $"Enrolled in {courseCode.ToUpperInvariant()}.";
        else TempData["Error"] = result.Error;

        if (returnTo == "Catalog") return RedirectToAction("Index", "Courses");
        return RedirectToAction(nameof(Courses));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EnrollSelected(string[] selectedCourses)
    {
        var student = await ResolveCurrentStudentAsync();
        if (student is null) return Forbid();

        var result = await enrollments.EnrollManyAsync(student.StudentNumber, selectedCourses ?? Array.Empty<string>());
        if (result.Added > 0) TempData["Success"] = $"Enrolled in {result.Added} course(s).";
        else TempData["Error"] = result.Error;

        return RedirectToAction(nameof(Courses));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Drop(string courseCode)
    {
        var student = await ResolveCurrentStudentAsync();
        if (student is null) return Forbid();

        var result = await enrollments.DropAsync(student.StudentNumber, courseCode);
        if (result.Ok) TempData["Success"] = $"Dropped {courseCode.ToUpperInvariant()}.";
        else TempData["Error"] = result.Error;

        return RedirectToAction(nameof(Courses));
    }

    [HttpGet]
    public async Task<IActionResult> Transcript(string? courseCode = null)
    {
        var student = await ResolveCurrentStudentAsync();
        if (student is null)
        {
            TempData["Error"] = "No student profile is linked to your account.";
            return RedirectToAction("Index", "Home");
        }

        var allCourses = (await courses.GetAllAsync()).ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
        var myEnrollments = await enrollments.GetByStudentAsync(student.StudentNumber);
        var myMarks = await marks.GetAllAsync(studentNumber: student.StudentNumber);

        var enrolledCourses = myEnrollments
            .Select(e => allCourses.TryGetValue(e.CourseCode, out var c)
                ? c
                : new Course { Code = e.CourseCode, Name = e.CourseCode })
            .OrderBy(c => c.Code)
            .ToList();

        var groups = myEnrollments
            .Where(e => string.IsNullOrWhiteSpace(courseCode) || e.CourseCode.Equals(courseCode, StringComparison.OrdinalIgnoreCase))
            .Select(e =>
            {
                var course = allCourses.TryGetValue(e.CourseCode, out var c)
                    ? c
                    : new Course { Code = e.CourseCode, Name = e.CourseCode };
                var courseMarks = myMarks
                    .Where(m => m.CourseCode.Equals(e.CourseCode, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(m => m.Assessment)
                    .ToList();
                return new TranscriptCourseGroup
                {
                    Course = course,
                    EnrolledAt = e.EnrolledAt,
                    Marks = courseMarks
                };
            })
            .OrderBy(g => g.Course.Code)
            .ToList();

        return View(new StudentTranscriptViewModel
        {
            Student = student,
            CourseCode = courseCode,
            EnrolledCourses = enrolledCourses,
            CourseGroups = groups,
            TotalCourses = myEnrollments.Count,
            TotalAssessments = myMarks.Count,
            OverallAverage = myMarks.Count > 0 ? Math.Round(myMarks.Average(m => m.Score), 1) : null
        });
    }
}
