using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SIMS.Models;
using SIMS.Services;

namespace SIMS.Controllers;

[Authorize]
public sealed class FinanceController(
    ITuitionService tuition,
    ICourseService courses,
    IStudentService students,
    ITeacherService teachers,
    IEnrollmentService enrollments) : Controller
{
    // ─── STUDENT: view own tuition ───────────────────────────────────────────

    [Authorize(Roles = "Student")]
    public async Task<IActionResult> MyTuition()
    {
        var studentNumber = User.FindFirstValue("student_number");
        var email = User.FindFirstValue(ClaimTypes.Email);
        var student = await students.GetByIdentityAsync(studentNumber, email);
        if (student is null)
        {
            TempData["Error"] = "Không tìm thấy hồ sơ sinh viên.";
            return RedirectToAction("Index", "Home");
        }

        var myEnrollments = await enrollments.GetByStudentAsync(student.StudentNumber);
        var allCourses = (await courses.GetAllAsync()).ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
        var enrolledCourses = myEnrollments
            .Select(e => allCourses.TryGetValue(e.CourseCode, out var c) ? c : new Course { Code = e.CourseCode, Name = e.CourseCode })
            .OrderBy(c => c.Code).ToList();

        var vm = await tuition.GetStudentTuitionAsync(student, enrolledCourses);
        return View(vm);
    }

    // ─── ADMIN: Overview ─────────────────────────────────────────────────────

    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Overview()
    {
        var allCourses = await courses.GetAllAsync();
        var allStudents = (await students.GetAllAsync()).Where(s => s.IsActive).ToList();
        var allTeachers = (await teachers.GetAllAsync()).Where(t => t.IsActive).ToList();
        var allEnrollments = await enrollments.GetAllAsync();

        var vm = await tuition.GetFinanceOverviewAsync(allCourses, allStudents, allTeachers, allEnrollments);
        return View(vm);
    }

    // ─── ADMIN: Course cash-flow detail ──────────────────────────────────────

    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> CourseCashFlow(string courseCode)
    {
        var allCourses = await courses.GetAllAsync();
        var course = allCourses.FirstOrDefault(c => c.Code.Equals(courseCode, StringComparison.OrdinalIgnoreCase));
        if (course is null) return NotFound();

        var allTeachers = await teachers.GetAllAsync();
        var teacher = !string.IsNullOrWhiteSpace(course.TeacherCode)
            ? allTeachers.FirstOrDefault(t => t.TeacherCode.Equals(course.TeacherCode, StringComparison.OrdinalIgnoreCase))
            : allTeachers.FirstOrDefault(t => t.FullName.Equals(course.TeacherName, StringComparison.OrdinalIgnoreCase));

        var courseEnrollments = await enrollments.GetByCourseAsync(course.Code);
        var allStudents = (await students.GetAllAsync())
            .Where(s => s.IsActive)
            .ToDictionary(s => s.StudentNumber, StringComparer.OrdinalIgnoreCase);
        var enrolledStudents = courseEnrollments
            .Select(e => allStudents.TryGetValue(e.StudentNumber, out var s) ? s : null)
            .Where(s => s != null).Select(s => s!).DistinctBy(s => s.StudentNumber).ToList();

        var vm = await tuition.GetCourseCashFlowAsync(course, enrolledStudents, teacher);
        return View(vm);
    }

    // ─── ADMIN: Manage fees for a course ─────────────────────────────────────

    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> Fees(string courseCode)
    {
        var allCourses = await courses.GetAllAsync();
        var course = allCourses.FirstOrDefault(c => c.Code.Equals(courseCode, StringComparison.OrdinalIgnoreCase));
        if (course is null) return NotFound();

        ViewBag.Course = course;
        var fees = await tuition.GetFeesForCourseAsync(course.Code);
        return View(fees);
    }

    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> CreateFee(string courseCode)
    {
        var allCourses = await courses.GetAllAsync();
        var course = allCourses.FirstOrDefault(c => c.Code.Equals(courseCode, StringComparison.OrdinalIgnoreCase));
        if (course is null) return NotFound();
        ViewBag.Course = course;
        return View(new CourseFee { CourseCode = course.Code, DueDate = DateTime.Today.AddDays(30) });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> CreateFee(CourseFee fee)
    {
        var course = await courses.GetByCodeAsync(fee.CourseCode);
        ViewBag.Course = course;
        if (course is null)
        {
            ModelState.AddModelError("", "Không tìm thấy môn học.");
            return View(fee);
        }
        if (!ModelState.IsValid) return View(fee);
        fee.Id = "";
        var result = await tuition.SaveFeeAsync(fee);
        if (!result.Ok) { ModelState.AddModelError("", result.Error); return View(fee); }
        TempData["Success"] = "Đã tạo học phí.";
        return RedirectToAction(nameof(Fees), new { courseCode = fee.CourseCode });
    }

    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> EditFee(string id)
    {
        var fee = (await tuition.GetAllFeesAsync()).FirstOrDefault(f => f.Id == id);
        if (fee is null) return NotFound();
        ViewBag.Course = await courses.GetByCodeAsync(fee.CourseCode);
        return View(fee);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> EditFee(string id, CourseFee fee)
    {
        if (id != fee.Id) return BadRequest();
        ViewBag.Course = await courses.GetByCodeAsync(fee.CourseCode);
        if (!ModelState.IsValid) return View(fee);
        var result = await tuition.SaveFeeAsync(fee);
        if (!result.Ok) { ModelState.AddModelError("", result.Error); return View(fee); }
        TempData["Success"] = "Đã cập nhật học phí.";
        return RedirectToAction(nameof(Fees), new { courseCode = fee.CourseCode });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> DeleteFee(string id, string courseCode)
    {
        await tuition.DeleteFeeAsync(id);
        TempData["Success"] = "Đã xoá học phí.";
        return RedirectToAction(nameof(Fees), new { courseCode });
    }

    // ─── ADMIN: Record a payment ──────────────────────────────────────────────

    [Authorize(Roles = "Administrator")]
    public async Task<IActionResult> RecordPayment(string courseFeeId, string studentNumber)
    {
        var vm = await BuildRecordPaymentViewModelAsync(courseFeeId, studentNumber);
        if (vm is null) return NotFound();
        vm.AmountPaid = vm.Remaining;
        return View(vm);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> RecordPayment(RecordPaymentViewModel vm)
    {
        var hydrated = await BuildRecordPaymentViewModelAsync(vm.CourseFeeId, vm.StudentNumber);
        if (hydrated is null) return BadRequest();

        hydrated.AmountPaid = vm.AmountPaid;
        hydrated.Method = string.IsNullOrWhiteSpace(vm.Method) ? "Cash" : vm.Method;
        hydrated.Note = vm.Note ?? "";

        if (!ModelState.IsValid) return View(hydrated);

        if (hydrated.Remaining > 0 && hydrated.AmountPaid > hydrated.Remaining)
        {
            ModelState.AddModelError(nameof(vm.AmountPaid), $"Số tiền nộp ({hydrated.AmountPaid:N0} ₫) vượt quá số tiền còn lại ({hydrated.Remaining:N0} ₫).");
            return View(hydrated);
        }

        var payment = new TuitionPayment
        {
            StudentNumber = hydrated.StudentNumber,
            CourseFeeId = hydrated.CourseFeeId,
            CourseCode = hydrated.Course.Code,
            AmountPaid = hydrated.AmountPaid,
            Method = hydrated.Method,
            Note = hydrated.Note,
            RecordedBy = User.Identity?.Name ?? "admin"
        };

        var result = await tuition.RecordPaymentAsync(payment);
        if (!result.Ok)
        {
            ModelState.AddModelError("", result.Error);
            return View(hydrated);
        }

        TempData["Success"] = $"Đã ghi nhận {hydrated.AmountPaid:N0} ₫.";
        return RedirectToAction(nameof(CourseCashFlow), new { courseCode = hydrated.Course.Code });
    }

    private async Task<RecordPaymentViewModel?> BuildRecordPaymentViewModelAsync(string courseFeeId, string studentNumber)
    {
        var fee = (await tuition.GetAllFeesAsync()).FirstOrDefault(f => f.Id == courseFeeId);
        if (fee is null) return null;

        var course = await courses.GetByCodeAsync(fee.CourseCode);
        if (course is null) return null;

        var student = (await students.GetAllAsync()).FirstOrDefault(s => s.StudentNumber.Equals(studentNumber, StringComparison.OrdinalIgnoreCase));
        if (student is null) return null;

        var allPayments = await tuition.GetPaymentsForStudentAsync(student.StudentNumber);
        var paidForFee = allPayments.Where(p => p.CourseFeeId == courseFeeId).Sum(p => p.AmountPaid);

        return new RecordPaymentViewModel
        {
            Student = student,
            Course = course,
            Fee = fee,
            AlreadyPaid = paidForFee,
            Remaining = Math.Max(0, fee.Amount - paidForFee),
            StudentNumber = student.StudentNumber,
            CourseFeeId = courseFeeId
        };
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = "Administrator")]
    public async Task<IActionResult> DeletePayment(string id, string courseCode)
    {
        await tuition.DeletePaymentAsync(id);
        TempData["Success"] = "Đã xoá giao dịch.";
        return RedirectToAction(nameof(CourseCashFlow), new { courseCode });
    }
}
