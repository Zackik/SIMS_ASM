using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models;
using SIMS.Services;

namespace SIMS.Controllers;

public sealed class HomeController(
    IStudentService students,
    ITeacherService teachers,
    ICourseService courses,
    IEnrollmentService enrollments,
    IMarkService marks,
    IScheduleService schedules,
    INotificationService notifications,
    ITeacherReviewService reviews) : Controller
{
    public async Task<IActionResult> Index()
    {
        ViewBag.Role = User.Identity?.IsAuthenticated == true
            ? User.FindFirstValue(ClaimTypes.Role)
            : null;

        if (User.Identity?.IsAuthenticated == true)
        {
            var role = User.FindFirstValue(ClaimTypes.Role) ?? "";
            var stu = User.FindFirstValue("student_number");
            var tch = User.FindFirstValue("teacher_code");
            var uname = User.FindFirstValue("username");
            var userKey = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? uname ?? User.Identity?.Name ?? "";
            ViewBag.Notifications = (await notifications.GetForUserAsync(role, stu, tch, uname)).Take(4).ToList();
            ViewBag.UnreadNotifications = await notifications.GetUnreadCountAsync(role, stu, tch, uname, userKey);
            ViewBag.UserKey = userKey;
        }
        else
        {
            ViewBag.RecentReviews = (await reviews.GetAllAsync()).Take(3).ToList();
        }

        if (User.IsInRole("Administrator"))
        {
            var allStudents = await students.GetAllAsync();
            var allTeachers = await teachers.GetAllAsync();
            var allCourses = await courses.GetAllAsync();
            var allSchedules = await schedules.GetAllDetailsAsync();

            ViewBag.StudentCount = allStudents.Count;
            ViewBag.TeacherCount = allTeachers.Count(t => t.IsActive);
            ViewBag.CourseCount = allCourses.Count;
            ViewBag.ScheduleCount = allSchedules.Count;
            ViewBag.ScheduleActivities = allSchedules;
        }
        else if (User.IsInRole("Student"))
        {
            var student = await students.GetByIdentityAsync(
                User.FindFirstValue("student_number"),
                User.FindFirstValue(ClaimTypes.Email));
            if (student is not null)
            {
                var myEnrollments = await enrollments.GetByStudentAsync(student.StudentNumber);
                var myMarks = await marks.GetAllAsync(studentNumber: student.StudentNumber);
                var mySchedules = await schedules.GetForStudentAsync(student.StudentNumber);
                ViewBag.CurrentStudent = student;
                ViewBag.EnrolledCount = myEnrollments.Count;
                ViewBag.MarkCount = myMarks.Count;
                ViewBag.MyScheduleCount = mySchedules.Count;
                ViewBag.MySchedules = mySchedules;
                ViewBag.AverageScore = myMarks.Count > 0 ? Math.Round(myMarks.Average(m => m.Score), 1) : (decimal?)null;
            }
        }
        else if (User.IsInRole("Teacher"))
        {
            var teacher = await teachers.GetByIdentityAsync(
                User.FindFirstValue("teacher_code"),
                User.FindFirstValue(ClaimTypes.Email),
                User.Identity?.Name);
            var scope = await schedules.GetTeacherScopeAsync(teacher, User.Identity?.Name);
            ViewBag.CurrentTeacher = teacher;
            ViewBag.MyScheduleCount = scope.Schedules.Count;
            ViewBag.MyStudentCount = scope.StudentNumbers.Count;
            ViewBag.MyCourseCount = scope.CourseCodes.Count;
            ViewBag.MyTeachingSchedules = scope.Schedules;
        }
        else
        {
            ViewBag.CourseCount = (await courses.GetAllAsync()).Count;
            ViewBag.TeacherCount = (await teachers.GetAllAsync()).Count(t => t.IsActive);
            ViewBag.StudentCount = (await students.GetAllAsync()).Count(s => s.IsActive);
        }

        return View();
    }

    public IActionResult Error() => View();
}
