using SIMS.Models;

namespace SIMS.Services;

public interface ITuitionService
{
    // Course Fees
    Task<List<CourseFee>> GetFeesForCourseAsync(string courseCode);
    Task<List<CourseFee>> GetAllFeesAsync();
    Task<(bool Ok, string Error)> SaveFeeAsync(CourseFee fee);
    Task DeleteFeeAsync(string id);

    // Payments
    Task<List<TuitionPayment>> GetPaymentsForStudentAsync(string studentNumber);
    Task<List<TuitionPayment>> GetPaymentsForCourseAsync(string courseCode);
    Task<List<TuitionPayment>> GetAllPaymentsAsync();
    Task<(bool Ok, string Error)> RecordPaymentAsync(TuitionPayment payment);
    Task DeletePaymentAsync(string id);

    // Composite views
    Task<StudentTuitionViewModel> GetStudentTuitionAsync(Student student, List<Course> enrolledCourses);
    Task<CourseCashFlowViewModel> GetCourseCashFlowAsync(Course course, List<Student> enrolledStudents, Teacher? teacher);
    Task<FinanceOverviewViewModel> GetFinanceOverviewAsync(
        List<Course> courses, List<Student> students, List<Teacher> teachers,
        List<Enrollment> enrollments);
}

public sealed class TuitionService(CsvStore store, INotificationService notifications) : ITuitionService
{
    public async Task<List<CourseFee>> GetFeesForCourseAsync(string courseCode) =>
        (await store.GetCourseFeesAsync()).Where(f =>
            f.CourseCode.Equals(courseCode, StringComparison.OrdinalIgnoreCase)).ToList();

    public Task<List<CourseFee>> GetAllFeesAsync() => store.GetCourseFeesAsync();

    public async Task<(bool Ok, string Error)> SaveFeeAsync(CourseFee fee)
    {
        fee.CourseCode = (fee.CourseCode ?? "").Trim().ToUpperInvariant();
        fee.Label = (fee.Label ?? "").Trim();
        fee.Description = (fee.Description ?? "").Trim();

        if (string.IsNullOrWhiteSpace(fee.CourseCode) || string.IsNullOrWhiteSpace(fee.Label))
            return (false, "Mã môn học và nhãn khoản phí là bắt buộc.");
        if (fee.Amount <= 0)
            return (false, "Số tiền học phí phải lớn hơn 0.");

        var all = await store.GetCourseFeesAsync();
        if (string.IsNullOrWhiteSpace(fee.Id))
        {
            fee.Id = Guid.NewGuid().ToString("N");
            fee.CreatedAt = DateTime.UtcNow;
            all.Add(fee);
        }
        else
        {
            var idx = all.FindIndex(f => f.Id == fee.Id);
            if (idx < 0) return (false, "Không tìm thấy học phí.");
            all[idx] = fee;
        }
        await store.SaveCourseFeesAsync(all);
        return (true, "");
    }

    public async Task DeleteFeeAsync(string id)
    {
        var all = await store.GetCourseFeesAsync();
        all.RemoveAll(f => f.Id == id);
        await store.SaveCourseFeesAsync(all);
    }

    public async Task<List<TuitionPayment>> GetPaymentsForStudentAsync(string studentNumber) =>
        (await store.GetTuitionPaymentsAsync()).Where(p =>
            p.StudentNumber.Equals(studentNumber, StringComparison.OrdinalIgnoreCase)).ToList();

    public async Task<List<TuitionPayment>> GetPaymentsForCourseAsync(string courseCode) =>
        (await store.GetTuitionPaymentsAsync()).Where(p =>
            p.CourseCode.Equals(courseCode, StringComparison.OrdinalIgnoreCase)).ToList();

    public Task<List<TuitionPayment>> GetAllPaymentsAsync() => store.GetTuitionPaymentsAsync();

    public async Task<(bool Ok, string Error)> RecordPaymentAsync(TuitionPayment payment)
    {
        if (payment.AmountPaid <= 0) return (false, "Số tiền phải lớn hơn 0.");
        var all = await store.GetTuitionPaymentsAsync();
        payment.Id = Guid.NewGuid().ToString("N");
        payment.PaidAt = DateTime.UtcNow;
        all.Add(payment);
        await store.SaveTuitionPaymentsAsync(all);
        await notifications.CreateAsync(new Notification
        {
            Title = $"Xác nhận học phí {payment.CourseCode}",
            Message = $"Hệ thống đã ghi nhận thanh toán {payment.AmountPaid:N0} ₫ ({payment.Method}) cho môn {payment.CourseCode}.",
            Category = "Tuition",
            TargetRole = "Student",
            TargetCode = payment.StudentNumber,
            LinkUrl = "/Finance/MyTuition",
            CreatedBy = payment.RecordedBy
        });
        return (true, "");
    }

    public async Task DeletePaymentAsync(string id)
    {
        var all = await store.GetTuitionPaymentsAsync();
        all.RemoveAll(p => p.Id == id);
        await store.SaveTuitionPaymentsAsync(all);
    }

    public async Task<StudentTuitionViewModel> GetStudentTuitionAsync(Student student, List<Course> enrolledCourses)
    {
        var allFees = await store.GetCourseFeesAsync();
        var allPayments = await store.GetTuitionPaymentsAsync();

        var items = enrolledCourses.Select(c =>
        {
            var fees = allFees.Where(f => f.CourseCode.Equals(c.Code, StringComparison.OrdinalIgnoreCase)).ToList();
            var payments = allPayments.Where(p =>
                p.StudentNumber.Equals(student.StudentNumber, StringComparison.OrdinalIgnoreCase) &&
                p.CourseCode.Equals(c.Code, StringComparison.OrdinalIgnoreCase)).ToList();
            return new StudentCourseTuition { Course = c, Fees = fees, Payments = payments };
        }).ToList();

        return new StudentTuitionViewModel { Student = student, CourseItems = items };
    }

    public async Task<CourseCashFlowViewModel> GetCourseCashFlowAsync(Course course, List<Student> enrolledStudents, Teacher? teacher)
    {
        var fees = await GetFeesForCourseAsync(course.Code);
        var payments = await GetPaymentsForCourseAsync(course.Code);

        var statuses = new List<StudentFeeStatus>();
        foreach (var student in enrolledStudents)
        {
            foreach (var fee in fees.Where(f => f.IsActive))
            {
                var studentPayments = payments
                    .Where(p => p.StudentNumber.Equals(student.StudentNumber, StringComparison.OrdinalIgnoreCase)
                             && p.CourseFeeId == fee.Id).ToList();
                statuses.Add(new StudentFeeStatus { Student = student, Fee = fee, Payments = studentPayments });
            }
        }

        return new CourseCashFlowViewModel
        {
            Course = course,
            Teacher = teacher,
            Fees = fees,
            Statuses = statuses,
            AllPayments = payments
        };
    }

    public async Task<FinanceOverviewViewModel> GetFinanceOverviewAsync(
        List<Course> courses, List<Student> students, List<Teacher> teachers,
        List<Enrollment> enrollments)
    {
        var allFees = await store.GetCourseFeesAsync();
        var allPayments = await store.GetTuitionPaymentsAsync();

        var teacherMap = teachers.ToDictionary(t => t.TeacherCode, StringComparer.OrdinalIgnoreCase);
        var enrollmentsByCourse = enrollments
            .GroupBy(e => e.CourseCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(e => e.StudentNumber).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                StringComparer.OrdinalIgnoreCase);
        var studentMap = students.ToDictionary(s => s.StudentNumber, StringComparer.OrdinalIgnoreCase);

        // Per-course cash flows
        var courseCashFlows = new List<CourseCashFlowViewModel>();
        foreach (var course in courses)
        {
            var fees = allFees.Where(f => f.CourseCode.Equals(course.Code, StringComparison.OrdinalIgnoreCase)).ToList();
            var payments = allPayments.Where(p => p.CourseCode.Equals(course.Code, StringComparison.OrdinalIgnoreCase)).ToList();
            var enrolledStudentNums = enrollmentsByCourse.TryGetValue(course.Code, out var nums) ? nums : new List<string>();
            var enrolledStudents = enrolledStudentNums.Select(n => studentMap.TryGetValue(n, out var s) ? s : null).Where(s => s != null).Select(s => s!).ToList();

            var teacher = !string.IsNullOrWhiteSpace(course.TeacherCode)
                ? teacherMap.TryGetValue(course.TeacherCode, out var t) ? t : null
                : teachers.FirstOrDefault(t => t.FullName.Equals(course.TeacherName, StringComparison.OrdinalIgnoreCase));

            var statuses = new List<StudentFeeStatus>();
            foreach (var student in enrolledStudents)
            {
                foreach (var fee in fees.Where(f => f.IsActive))
                {
                    var studentPayments = payments
                        .Where(p => p.StudentNumber.Equals(student.StudentNumber, StringComparison.OrdinalIgnoreCase)
                                 && p.CourseFeeId == fee.Id).ToList();
                    statuses.Add(new StudentFeeStatus { Student = student, Fee = fee, Payments = studentPayments });
                }
            }

            courseCashFlows.Add(new CourseCashFlowViewModel
            {
                Course = course, Teacher = teacher, Fees = fees,
                Statuses = statuses, AllPayments = payments
            });
        }

        // Per-teacher aggregation
        var teacherCashFlows = teachers.Select(teacher =>
        {
            var teacherCourses = courses
                .Where(c => (!string.IsNullOrWhiteSpace(c.TeacherCode) && c.TeacherCode.Equals(teacher.TeacherCode, StringComparison.OrdinalIgnoreCase))
                         || c.TeacherName.Equals(teacher.FullName, StringComparison.OrdinalIgnoreCase)).ToList();

            var courseExpected = teacherCourses.Sum(c =>
            {
                var fees = allFees.Where(f => f.CourseCode.Equals(c.Code, StringComparison.OrdinalIgnoreCase) && f.IsActive).ToList();
                var studentCount = enrollmentsByCourse.TryGetValue(c.Code, out var nums) ? nums.Count : 0;
                return fees.Sum(f => f.Amount) * studentCount;
            });

            var courseCollected = teacherCourses.Sum(c =>
                allPayments.Where(p => p.CourseCode.Equals(c.Code, StringComparison.OrdinalIgnoreCase)).Sum(p => p.AmountPaid));

            var studentCount = teacherCourses
                .SelectMany(c => enrollmentsByCourse.TryGetValue(c.Code, out var nums) ? nums : new List<string>())
                .Distinct(StringComparer.OrdinalIgnoreCase).Count();

            return new TeacherCashFlowItem
            {
                Teacher = teacher,
                Courses = teacherCourses,
                TotalExpected = courseExpected,
                TotalCollected = courseCollected,
                StudentCount = studentCount
            };
        }).OrderByDescending(t => t.TotalCollected).ToList();

        var recentPayments = allPayments.OrderByDescending(p => p.PaidAt).Take(20).ToList();

        return new FinanceOverviewViewModel
        {
            CourseCashFlows = courseCashFlows,
            TeacherCashFlows = teacherCashFlows,
            RecentPayments = recentPayments
        };
    }
}
