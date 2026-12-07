using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Identity;
using SIMS.Models;

namespace SIMS.Services;

/// <summary>CSV persistence for this small educational project. For production use a transactional database.</summary>
public sealed class CsvStore
{
    private const string UsersHeader = "Id,Username,DisplayName,Role,PasswordHash,IsActive,Email,StudentNumber,TeacherCode";
    private const string TeachersHeader = "Id,TeacherCode,FullName,Email,Department,IsActive";
    private const string SchedulesHeader = "Id,ClassName,CourseCode,TeacherCode,TeacherName,DayOfWeek,Session,Room,StudentNumbers,Notes,UpdatedAt";
    private const string CoursesHeader = "Id,Code,Name,TeacherName,TeacherCode,Description,Credits";
    private const string CourseFeesHeader = "Id,CourseCode,Amount,Label,Description,DueDate,IsActive,CreatedAt";
    private const string TuitionPaymentsHeader = "Id,StudentNumber,CourseCode,CourseFeeId,AmountPaid,Method,Note,RecordedBy,PaidAt";
    private const string NotificationsHeader = "Id,Title,Message,Category,TargetRole,TargetCode,LinkUrl,CreatedBy,CreatedAt,ReadByUsers";
    private const string TeacherReviewsHeader = "Id,StudentNumber,StudentName,TeacherCode,TeacherName,CourseCode,ClassName,Rating,TeachingQuality,Supportiveness,Comment,CreatedAt";
    private readonly string _directory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly PasswordHasher<AppUser> _hasher = new();

    public CsvStore(IWebHostEnvironment env)
    {
        _directory = Path.Combine(env.ContentRootPath, "data");
        Directory.CreateDirectory(_directory);
    }

    private string PathFor(string file) => Path.Combine(_directory, file);

    public async Task InitializeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            var enrollmentsExisted = File.Exists(PathFor("enrollments.csv"));
            var schedulesExisted = File.Exists(PathFor("schedules.csv"));

            EnsureHeader("users.csv", UsersHeader);
            EnsureHeader("students.csv", "Id,StudentNumber,FullName,Email,Course,EnrollmentDate,IsActive");
            EnsureHeader("teachers.csv", TeachersHeader);
            EnsureHeader("courses.csv", CoursesHeader);
            EnsureHeader("enrollments.csv", "Id,StudentNumber,CourseCode,EnrolledAt");
            EnsureHeader("marks.csv", "Id,StudentNumber,CourseCode,Assessment,Score,UpdatedAt");
            EnsureHeader("schedules.csv", SchedulesHeader);
            EnsureHeader("course_fees.csv", CourseFeesHeader);
            EnsureHeader("tuition_payments.csv", TuitionPaymentsHeader);
            EnsureHeader("notifications.csv", NotificationsHeader);
            EnsureHeader("teacher_reviews.csv", TeacherReviewsHeader);

            if ((await ReadRowsUnlocked("users.csv")).Count == 0)
            {
                var users = new[]
                {
                    NewUser("admin", "System Administrator", "Administrator", "Admin123!", "admin@btec.local"),
                    NewUser("teacher", "Demo Teacher", "Teacher", "Teacher123!", "teacher@btec.local", teacherCode: "GV001"),
                    NewUser("student", "Demo Student", "Student", "Student123!", "student@example.com", studentNumber: "STU001")
                };
                await WriteRowsUnlocked("users.csv", users.Select(UserToRow), UsersHeader);
            }

            if ((await ReadRowsUnlocked("students.csv")).Count == 0)
            {
                await WriteRowsUnlocked("students.csv", new[]
                {
                    new Student { StudentNumber="STU001", FullName="Demo Student", Email="student@example.com", Course="BTEC Computing" },
                    new Student { StudentNumber="STU002", FullName="Alex Nguyen", Email="alex@example.com", Course="BTEC Computing" }
                }.Select(StudentToRow));
            }

            var existingCourses = (await ReadRowsUnlocked("courses.csv")).Select(RowToCourse).ToList();
            if (existingCourses.Count == 0)
            {
                existingCourses = new List<Course>
                {
                    new() { Code="UNIT20", Name="Applied Programming and Design Principles", TeacherName="Demo Teacher", TeacherCode="GV001", Description="Các nguyên tắc lập trình ứng dụng và thiết kế phần mềm hướng đối tượng.", Credits=4 },
                    new() { Code="UNIT04", Name="Programming", TeacherName="Demo Teacher", TeacherCode="GV001", Description="Nền tảng lập trình: cấu trúc dữ liệu, thuật toán và kỹ năng viết code chuyên nghiệp.", Credits=4 },
                    new() { Code="UNIT02", Name="Networking", TeacherName="Demo Teacher", TeacherCode="GV001", Description="Kiến thức mạng máy tính: TCP/IP, routing, switching và bảo mật mạng cơ bản.", Credits=3 },
                    new() { Code="UNIT06", Name="Managing a Successful Computing Project", TeacherName="Demo Teacher", TeacherCode="GV001", Description="Quản lý dự án CNTT: lập kế hoạch, kiểm soát rủi ro và giao tiếp nhóm.", Credits=3 }
                };
                await WriteRowsUnlocked("courses.csv", existingCourses.Select(CourseToRow));
            }
            else if (!enrollmentsExisted)
            {
                var added = false;
                if (!existingCourses.Any(c => c.Code.Equals("UNIT02", StringComparison.OrdinalIgnoreCase)))
                {
                    existingCourses.Add(new Course { Code="UNIT02", Name="Networking", TeacherName="Demo Teacher", TeacherCode="GV001", Description="Kiến thức mạng máy tính: TCP/IP, routing, switching và bảo mật mạng cơ bản.", Credits=3 });
                    added = true;
                }
                if (!existingCourses.Any(c => c.Code.Equals("UNIT06", StringComparison.OrdinalIgnoreCase)))
                {
                    existingCourses.Add(new Course { Code="UNIT06", Name="Managing a Successful Computing Project", TeacherName="Demo Teacher", TeacherCode="GV001", Description="Quản lý dự án CNTT: lập kế hoạch, kiểm soát rủi ro và giao tiếp nhóm.", Credits=3 });
                    added = true;
                }
                if (added) await WriteRowsUnlocked("courses.csv", existingCourses.Select(CourseToRow));
            }

            await SyncUsersAndProfilesUnlocked();
            await UpgradeCoursesUnlocked();

            if (!enrollmentsExisted && (await ReadRowsUnlocked("enrollments.csv")).Count == 0)
            {
                await WriteRowsUnlocked("enrollments.csv", new[]
                {
                    new Enrollment { StudentNumber="STU001", CourseCode="UNIT20" },
                    new Enrollment { StudentNumber="STU002", CourseCode="UNIT20" },
                    new Enrollment { StudentNumber="STU002", CourseCode="UNIT04" }
                }.Select(EnrollmentToRow));
            }

            if ((await ReadRowsUnlocked("marks.csv")).Count == 0)
            {
                await WriteRowsUnlocked("marks.csv", new[]
                {
                    new Mark { StudentNumber="STU001", CourseCode="UNIT20", Assessment="Assignment 1: Design & Architecture", Score=76m },
                    new Mark { StudentNumber="STU001", CourseCode="UNIT20", Assessment="Assignment 2: Implementation", Score=68m },
                    new Mark { StudentNumber="STU002", CourseCode="UNIT20", Assessment="Assignment 1: Design & Architecture", Score=64m },
                    new Mark { StudentNumber="STU002", CourseCode="UNIT04", Assessment="Lab Assessment", Score=74m }
                }.Select(MarkToRow));
            }

            // Seed course fees
            if ((await ReadRowsUnlocked("course_fees.csv")).Count == 0)
            {
                var seedFees = new List<CourseFee>
                {
                    new() { CourseCode="UNIT20", Amount=3500000, Label="Học phí HK1 2026", Description="Học phí học kỳ 1 năm 2026 cho môn Applied Programming.", DueDate=new DateTime(2026,12,31) },
                    new() { CourseCode="UNIT04", Amount=3500000, Label="Học phí HK1 2026", Description="Học phí học kỳ 1 năm 2026 cho môn Programming.", DueDate=new DateTime(2026,12,31) },
                    new() { CourseCode="UNIT02", Amount=3000000, Label="Học phí HK1 2026", Description="Học phí học kỳ 1 năm 2026 cho môn Networking.", DueDate=new DateTime(2026,12,31) },
                    new() { CourseCode="UNIT06", Amount=3000000, Label="Học phí HK1 2026", Description="Học phí học kỳ 1 năm 2026 cho môn Computing Project.", DueDate=new DateTime(2026,12,31) }
                };
                await WriteRowsUnlocked("course_fees.csv", seedFees.Select(CourseFeeToRow), CourseFeesHeader);
            }

            if (!schedulesExisted && (await ReadRowsUnlocked("schedules.csv")).Count == 0)
            {
                var teachers = (await ReadRowsUnlocked("teachers.csv")).Select(RowToTeacher).ToList();
                var courses = (await ReadRowsUnlocked("courses.csv")).Select(RowToCourse).ToList();
                var primaryTeacher = teachers.FirstOrDefault(t => t.IsActive);
                if (primaryTeacher is not null && courses.Count > 0)
                {
                    var seeded = new List<ClassSchedule>();
                    var slots = new[]
                    {
                        ("BH0101", "Monday", ClassSchedule.SessionOptions[0], "Lab 301"),
                        ("BH0101", "Wednesday", ClassSchedule.SessionOptions[1], "Lab 302"),
                        ("BH0102", "Tuesday", ClassSchedule.SessionOptions[0], "Room 204"),
                        ("BH0102", "Friday", ClassSchedule.SessionOptions[1], "Lab 301")
                    };
                    for (int i = 0; i < Math.Min(courses.Count, slots.Length); i++)
                    {
                        var c = courses[i];
                        var t = teachers.FirstOrDefault(x => x.FullName.Equals(c.TeacherName, StringComparison.OrdinalIgnoreCase)) ?? primaryTeacher;
                        seeded.Add(new ClassSchedule
                        {
                            ClassName = slots[i].Item1,
                            CourseCode = c.Code,
                            TeacherCode = t.TeacherCode,
                            TeacherName = t.FullName,
                            DayOfWeek = slots[i].Item2,
                            Session = slots[i].Item3,
                            Room = slots[i].Item4
                        });
                    }
                    await WriteRowsUnlocked("schedules.csv", seeded.Select(ScheduleToRow), SchedulesHeader);
                }
            }

            if ((await ReadRowsUnlocked("notifications.csv")).Count == 0)
            {
                await WriteRowsUnlocked("notifications.csv", new[]
                {
                    new Notification
                    {
                        Title = "Chào mừng đến với Cổng Đào Tạo BTEC FPT",
                        Message = "Sinh viên có thể xem thời khóa biểu cá nhân, chọn môn học, theo dõi biểu đồ bảng điểm và đánh giá giáo viên trong lớp.",
                        Category = "System",
                        TargetRole = "All",
                        LinkUrl = "/",
                        CreatedBy = "System Administrator"
                    },
                    new Notification
                    {
                        Title = "Mở đánh giá giảng viên học kỳ",
                        Message = "Sinh viên sau khi tham gia lớp học hãy vào mục Thời khóa biểu (My Schedule) để đánh giá chất lượng giảng dạy của giáo viên.",
                        Category = "Review",
                        TargetRole = "Student",
                        LinkUrl = "/Portal/Schedule",
                        CreatedBy = "Academic Office"
                    }
                }.Select(NotificationToRow), NotificationsHeader);
            }
        }
        finally { _gate.Release(); }
    }

    private async Task SyncUsersAndProfilesUnlocked()
    {
        var users = (await ReadRowsUnlocked("users.csv")).Select(RowToUser).ToList();
        var students = (await ReadRowsUnlocked("students.csv")).Select(RowToStudent).ToList();
        var teachers = (await ReadRowsUnlocked("teachers.csv")).Select(RowToTeacher).ToList();
        var currentHeader = File.ReadLines(PathFor("users.csv")).FirstOrDefault() ?? "";
        var usersChanged = currentHeader != UsersHeader;
        var teachersChanged = false;

        // Sync students -> users
        foreach (var student in students)
        {
            var matched = users.FirstOrDefault(u =>
                (!string.IsNullOrWhiteSpace(u.StudentNumber) && u.StudentNumber.Equals(student.StudentNumber, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(u.Email) && u.Email.Equals(student.Email, StringComparison.OrdinalIgnoreCase)) ||
                (u.Role == "Student" && u.Username.Equals("student", StringComparison.OrdinalIgnoreCase) && student.StudentNumber.Equals("STU001", StringComparison.OrdinalIgnoreCase)) ||
                u.Username.Equals(student.StudentNumber, StringComparison.OrdinalIgnoreCase));

            if (matched is not null)
            {
                if (!matched.Email.Equals(student.Email, StringComparison.OrdinalIgnoreCase) ||
                    !matched.StudentNumber.Equals(student.StudentNumber, StringComparison.OrdinalIgnoreCase) ||
                    !matched.DisplayName.Equals(student.FullName, StringComparison.Ordinal))
                {
                    matched.Email = student.Email;
                    matched.StudentNumber = student.StudentNumber;
                    matched.DisplayName = student.FullName;
                    usersChanged = true;
                }
            }
            else if (!string.IsNullOrWhiteSpace(student.Email))
            {
                var username = student.StudentNumber.ToLowerInvariant();
                if (users.Any(u => u.Username.Equals(username, StringComparison.OrdinalIgnoreCase)))
                    username = student.Email.ToLowerInvariant();
                users.Add(NewUser(username, student.FullName, "Student", "Student123!", student.Email, studentNumber: student.StudentNumber, isActive: student.IsActive));
                usersChanged = true;
            }
        }

        // Sync existing Teacher users -> teachers.csv (if teachers.csv doesn't have them yet)
        int teacherSeq = teachers.Count + 1;
        foreach (var tUser in users.Where(u => u.Role == "Teacher"))
        {
            var matchedTeacher = teachers.FirstOrDefault(t =>
                (!string.IsNullOrWhiteSpace(tUser.TeacherCode) && t.TeacherCode.Equals(tUser.TeacherCode, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(tUser.Email) && t.Email.Equals(tUser.Email, StringComparison.OrdinalIgnoreCase)) ||
                t.FullName.Equals(tUser.DisplayName, StringComparison.OrdinalIgnoreCase));

            if (matchedTeacher is null)
            {
                var code = string.IsNullOrWhiteSpace(tUser.TeacherCode) ? $"GV{teacherSeq:000}" : tUser.TeacherCode;
                while (teachers.Any(t => t.TeacherCode.Equals(code, StringComparison.OrdinalIgnoreCase)))
                {
                    teacherSeq++;
                    code = $"GV{teacherSeq:000}";
                }
                var email = string.IsNullOrWhiteSpace(tUser.Email) ? $"{tUser.Username}@btec.local" : tUser.Email;
                matchedTeacher = new Teacher
                {
                    TeacherCode = code,
                    FullName = tUser.DisplayName,
                    Email = email,
                    Department = "Computing",
                    IsActive = tUser.IsActive
                };
                teachers.Add(matchedTeacher);
                teachersChanged = true;
                teacherSeq++;
            }

            if (!tUser.TeacherCode.Equals(matchedTeacher.TeacherCode, StringComparison.OrdinalIgnoreCase) ||
                !tUser.Email.Equals(matchedTeacher.Email, StringComparison.OrdinalIgnoreCase))
            {
                tUser.TeacherCode = matchedTeacher.TeacherCode;
                tUser.Email = matchedTeacher.Email;
                usersChanged = true;
            }
        }

        // Sync teachers -> users
        foreach (var teacher in teachers)
        {
            var matchedUser = users.FirstOrDefault(u =>
                u.Role == "Teacher" &&
                ((!string.IsNullOrWhiteSpace(u.TeacherCode) && u.TeacherCode.Equals(teacher.TeacherCode, StringComparison.OrdinalIgnoreCase)) ||
                 (!string.IsNullOrWhiteSpace(u.Email) && u.Email.Equals(teacher.Email, StringComparison.OrdinalIgnoreCase)) ||
                 u.Username.Equals(teacher.TeacherCode, StringComparison.OrdinalIgnoreCase)));

            if (matchedUser is null && !string.IsNullOrWhiteSpace(teacher.Email))
            {
                var username = teacher.TeacherCode.ToLowerInvariant();
                if (users.Any(u => u.Username.Equals(username, StringComparison.OrdinalIgnoreCase)))
                    username = teacher.Email.ToLowerInvariant();
                users.Add(NewUser(username, teacher.FullName, "Teacher", "Teacher123!", teacher.Email, teacherCode: teacher.TeacherCode, isActive: teacher.IsActive));
                usersChanged = true;
            }
        }

        if (teachersChanged)
            await WriteRowsUnlocked("teachers.csv", teachers.Select(TeacherToRow), TeachersHeader);
        if (usersChanged)
            await WriteRowsUnlocked("users.csv", users.Select(UserToRow), UsersHeader);
    }

    private async Task UpgradeCoursesUnlocked()
    {
        var currentHeader = File.ReadLines(PathFor("courses.csv")).FirstOrDefault() ?? "";
        if (currentHeader == CoursesHeader) return;

        var courses = (await ReadRowsUnlocked("courses.csv")).Select(RowToCourse).ToList();
        var teachers = (await ReadRowsUnlocked("teachers.csv")).Select(RowToTeacher).ToList();
        foreach (var c in courses)
        {
            if (string.IsNullOrWhiteSpace(c.TeacherCode) && !string.IsNullOrWhiteSpace(c.TeacherName))
            {
                var t = teachers.FirstOrDefault(x => x.FullName.Equals(c.TeacherName, StringComparison.OrdinalIgnoreCase));
                if (t is not null) c.TeacherCode = t.TeacherCode;
            }
            if (c.Credits <= 0) c.Credits = 3;
        }
        await WriteRowsUnlocked("courses.csv", courses.Select(CourseToRow), CoursesHeader);
    }

    private AppUser NewUser(string username, string displayName, string role, string password, string email = "", string studentNumber = "", string teacherCode = "", bool isActive = true)
    {
        var user = new AppUser
        {
            Username = username,
            DisplayName = displayName,
            Role = role,
            Email = email,
            StudentNumber = studentNumber,
            TeacherCode = teacherCode,
            IsActive = isActive
        };
        user.PasswordHash = _hasher.HashPassword(user, password);
        return user;
    }

    public async Task<List<AppUser>> GetUsersAsync() => (await ReadRows("users.csv")).Select(RowToUser).ToList();
    public async Task<List<Student>> GetStudentsAsync() => (await ReadRows("students.csv")).Select(RowToStudent).ToList();
    public async Task<List<Teacher>> GetTeachersAsync() => (await ReadRows("teachers.csv")).Select(RowToTeacher).ToList();
    public async Task<List<Course>> GetCoursesAsync() => (await ReadRows("courses.csv")).Select(RowToCourse).ToList();
    public async Task<List<Enrollment>> GetEnrollmentsAsync() => (await ReadRows("enrollments.csv")).Select(RowToEnrollment).ToList();
    public async Task<List<Mark>> GetMarksAsync() => (await ReadRows("marks.csv")).Select(RowToMark).ToList();
    public async Task<List<ClassSchedule>> GetSchedulesAsync() => (await ReadRows("schedules.csv")).Select(RowToSchedule).ToList();

    public async Task SaveStudentsAsync(IEnumerable<Student> items) => await WriteRows("students.csv", items.Select(StudentToRow));
    public async Task SaveTeachersAsync(IEnumerable<Teacher> items) => await WriteRows("teachers.csv", items.Select(TeacherToRow), TeachersHeader);
    public async Task SaveCoursesAsync(IEnumerable<Course> items) => await WriteRows("courses.csv", items.Select(CourseToRow), CoursesHeader);
    public async Task SaveEnrollmentsAsync(IEnumerable<Enrollment> items) => await WriteRows("enrollments.csv", items.Select(EnrollmentToRow));
    public async Task SaveMarksAsync(IEnumerable<Mark> items) => await WriteRows("marks.csv", items.Select(MarkToRow));
    public async Task SaveSchedulesAsync(IEnumerable<ClassSchedule> items) => await WriteRows("schedules.csv", items.Select(ScheduleToRow), SchedulesHeader);
    public async Task SaveUsersAsync(IEnumerable<AppUser> items) => await WriteRows("users.csv", items.Select(UserToRow), UsersHeader);

    // Tuition
    public async Task<List<CourseFee>> GetCourseFeesAsync() => (await ReadRows("course_fees.csv")).Select(RowToCourseFee).ToList();
    public async Task<List<TuitionPayment>> GetTuitionPaymentsAsync() => (await ReadRows("tuition_payments.csv")).Select(RowToTuitionPayment).ToList();
    public async Task SaveCourseFeesAsync(IEnumerable<CourseFee> items) => await WriteRows("course_fees.csv", items.Select(CourseFeeToRow), CourseFeesHeader);
    public async Task SaveTuitionPaymentsAsync(IEnumerable<TuitionPayment> items) => await WriteRows("tuition_payments.csv", items.Select(TuitionPaymentToRow), TuitionPaymentsHeader);

    // Notifications & Teacher Reviews
    public async Task<List<Notification>> GetNotificationsAsync() => (await ReadRows("notifications.csv")).Select(RowToNotification).ToList();
    public async Task SaveNotificationsAsync(IEnumerable<Notification> items) => await WriteRows("notifications.csv", items.Select(NotificationToRow), NotificationsHeader);
    public async Task<List<TeacherReview>> GetTeacherReviewsAsync() => (await ReadRows("teacher_reviews.csv")).Select(RowToTeacherReview).ToList();
    public async Task SaveTeacherReviewsAsync(IEnumerable<TeacherReview> items) => await WriteRows("teacher_reviews.csv", items.Select(TeacherReviewToRow), TeacherReviewsHeader);

    public string HashPassword(AppUser user, string password) => _hasher.HashPassword(user, password);
    public bool VerifyPassword(AppUser user, string password) =>
        _hasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;

    private void EnsureHeader(string file, string header)
    {
        var path = PathFor(file);
        if (!File.Exists(path)) File.WriteAllText(path, header + Environment.NewLine, new UTF8Encoding(false));
    }

    private async Task<List<string[]>> ReadRows(string file)
    {
        await _gate.WaitAsync();
        try { return await ReadRowsUnlocked(file); }
        finally { _gate.Release(); }
    }

    private async Task<List<string[]>> ReadRowsUnlocked(string file)
    {
        var lines = await File.ReadAllLinesAsync(PathFor(file), Encoding.UTF8);
        return lines.Skip(1).Where(x => !string.IsNullOrWhiteSpace(x)).Select(ParseCsvLine).ToList();
    }

    private async Task WriteRows(string file, IEnumerable<string[]> rows, string? headerOverride = null)
    {
        await _gate.WaitAsync();
        try { await WriteRowsUnlocked(file, rows, headerOverride); }
        finally { _gate.Release(); }
    }

    private async Task WriteRowsUnlocked(string file, IEnumerable<string[]> rows, string? headerOverride = null)
    {
        var header = headerOverride ?? File.ReadLines(PathFor(file)).FirstOrDefault() ?? "";
        var temp = PathFor(file) + ".tmp";
        await using (var writer = new StreamWriter(temp, false, new UTF8Encoding(false)))
        {
            await writer.WriteLineAsync(header);
            foreach (var row in rows) await writer.WriteLineAsync(string.Join(",", row.Select(Escape)));
        }
        File.Move(temp, PathFor(file), true);
    }

    private static string Escape(string? value)
    {
        value ??= "";
        if (value.Contains('"')) value = value.Replace("\"", "\"\"");
        return value.Contains(',') || value.Contains('"') || value.Contains('\n') || value.Contains('\r') ? $"\"{value}\"" : value;
    }

    private static string[] ParseCsvLine(string line)
    {
        var values = new List<string>();
        var current = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (quoted && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else quoted = !quoted;
            }
            else if (c == ',' && !quoted) { values.Add(current.ToString()); current.Clear(); }
            else current.Append(c);
        }
        values.Add(current.ToString());
        return values.ToArray();
    }

    private static string[] UserToRow(AppUser x) => new[] { x.Id, x.Username, x.DisplayName, x.Role, x.PasswordHash, x.IsActive.ToString(), x.Email, x.StudentNumber, x.TeacherCode };
    private static AppUser RowToUser(string[] x) => new() { Id=At(x,0), Username=At(x,1), DisplayName=At(x,2), Role=At(x,3), PasswordHash=At(x,4), IsActive=Bool(x,5), Email=At(x,6), StudentNumber=At(x,7), TeacherCode=At(x,8) };
    private static string[] StudentToRow(Student x) => new[] { x.Id, x.StudentNumber, x.FullName, x.Email, x.Course, x.EnrollmentDate.ToString("O"), x.IsActive.ToString() };
    private static Student RowToStudent(string[] x) => new() { Id=At(x,0), StudentNumber=At(x,1), FullName=At(x,2), Email=At(x,3), Course=At(x,4), EnrollmentDate=Date(x,5), IsActive=Bool(x,6) };
    private static string[] TeacherToRow(Teacher x) => new[] { x.Id, x.TeacherCode, x.FullName, x.Email, x.Department, x.IsActive.ToString() };
    private static Teacher RowToTeacher(string[] x) => new() { Id=At(x,0), TeacherCode=At(x,1), FullName=At(x,2), Email=At(x,3), Department=At(x,4), IsActive=Bool(x,5) };
    private static string[] CourseToRow(Course x) => new[] { x.Id, x.Code, x.Name, x.TeacherName, x.TeacherCode, x.Description, x.Credits.ToString() };
    private static Course RowToCourse(string[] x) => new() { Id=At(x,0), Code=At(x,1), Name=At(x,2), TeacherName=At(x,3), TeacherCode=At(x,4), Description=At(x,5), Credits=int.TryParse(At(x,6), out var cr) ? cr : 3 };
    private static string[] EnrollmentToRow(Enrollment x) => new[] { x.Id, x.StudentNumber, x.CourseCode, x.EnrolledAt.ToString("O") };
    private static Enrollment RowToEnrollment(string[] x) => new() { Id=At(x,0), StudentNumber=At(x,1), CourseCode=At(x,2), EnrolledAt=DateTime.TryParse(At(x,3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : DateTime.UtcNow };
    private static string[] MarkToRow(Mark x) => new[] { x.Id, x.StudentNumber, x.CourseCode, x.Assessment, x.Score.ToString(CultureInfo.InvariantCulture), x.UpdatedAt.ToString("O") };
    private static Mark RowToMark(string[] x) => new() { Id=At(x,0), StudentNumber=At(x,1), CourseCode=At(x,2), Assessment=At(x,3), Score=decimal.TryParse(At(x,4), CultureInfo.InvariantCulture, out var n) ? n : 0, UpdatedAt=DateTime.TryParse(At(x,5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : DateTime.UtcNow };
    private static string[] ScheduleToRow(ClassSchedule x) => new[]
    {
        x.Id, x.ClassName, x.CourseCode, x.TeacherCode, x.TeacherName, x.DayOfWeek, x.Session, x.Room,
        string.Join(";", x.StudentNumbers), x.Notes, x.UpdatedAt.ToString("O")
    };
    private static ClassSchedule RowToSchedule(string[] x) => new()
    {
        Id = At(x,0),
        ClassName = At(x,1),
        CourseCode = At(x,2),
        TeacherCode = At(x,3),
        TeacherName = At(x,4),
        DayOfWeek = At(x,5),
        Session = At(x,6),
        Room = At(x,7),
        StudentNumbers = At(x,8).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
        Notes = At(x,9),
        UpdatedAt = DateTime.TryParse(At(x,10), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : DateTime.UtcNow
    };
    private static string At(string[] x, int i) => i < x.Length ? x[i] : "";
    private static bool Bool(string[] x, int i) => bool.TryParse(At(x,i), out var b) && b;
    private static DateTime Date(string[] x, int i) => DateTime.TryParse(At(x,i), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var d) ? d : DateTime.Today;

    // CourseFee
    private static string[] CourseFeeToRow(CourseFee x) => new[]
    {
        x.Id, x.CourseCode, x.Amount.ToString(CultureInfo.InvariantCulture),
        x.Label, x.Description, x.DueDate.ToString("O"),
        x.IsActive.ToString(), x.CreatedAt.ToString("O")
    };
    private static CourseFee RowToCourseFee(string[] x) => new()
    {
        Id=At(x,0), CourseCode=At(x,1),
        Amount=decimal.TryParse(At(x,2), CultureInfo.InvariantCulture, out var a) ? a : 0,
        Label=At(x,3), Description=At(x,4),
        DueDate=DateTime.TryParse(At(x,5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dd) ? dd : DateTime.Today,
        IsActive=Bool(x,6),
        CreatedAt=DateTime.TryParse(At(x,7), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var ca) ? ca : DateTime.UtcNow
    };

    // TuitionPayment
    private static string[] TuitionPaymentToRow(TuitionPayment x) => new[]
    {
        x.Id, x.StudentNumber, x.CourseCode, x.CourseFeeId,
        x.AmountPaid.ToString(CultureInfo.InvariantCulture),
        x.Method, x.Note, x.RecordedBy, x.PaidAt.ToString("O")
    };
    private static TuitionPayment RowToTuitionPayment(string[] x) => new()
    {
        Id=At(x,0), StudentNumber=At(x,1), CourseCode=At(x,2), CourseFeeId=At(x,3),
        AmountPaid=decimal.TryParse(At(x,4), CultureInfo.InvariantCulture, out var ap) ? ap : 0,
        Method=At(x,5), Note=At(x,6), RecordedBy=At(x,7),
        PaidAt=DateTime.TryParse(At(x,8), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var pdat) ? pdat : DateTime.UtcNow
    };

    private static string[] NotificationToRow(Notification x) => new[]
    {
        x.Id, x.Title, x.Message, x.Category, x.TargetRole, x.TargetCode, x.LinkUrl, x.CreatedBy,
        x.CreatedAt.ToString("O"), string.Join(";", x.ReadByUsers)
    };
    private static Notification RowToNotification(string[] x) => new()
    {
        Id = At(x,0),
        Title = At(x,1),
        Message = At(x,2),
        Category = At(x,3),
        TargetRole = At(x,4),
        TargetCode = At(x,5),
        LinkUrl = At(x,6),
        CreatedBy = At(x,7),
        CreatedAt = DateTime.TryParse(At(x,8), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var cd) ? cd : DateTime.UtcNow,
        ReadByUsers = At(x,9).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
    };

    private static string[] TeacherReviewToRow(TeacherReview x) => new[]
    {
        x.Id, x.StudentNumber, x.StudentName, x.TeacherCode, x.TeacherName, x.CourseCode, x.ClassName,
        x.Rating.ToString(CultureInfo.InvariantCulture),
        x.TeachingQuality.ToString(CultureInfo.InvariantCulture),
        x.Supportiveness.ToString(CultureInfo.InvariantCulture),
        x.Comment, x.CreatedAt.ToString("O")
    };
    private static TeacherReview RowToTeacherReview(string[] x) => new()
    {
        Id = At(x,0),
        StudentNumber = At(x,1),
        StudentName = At(x,2),
        TeacherCode = At(x,3),
        TeacherName = At(x,4),
        CourseCode = At(x,5),
        ClassName = At(x,6),
        Rating = int.TryParse(At(x,7), out var r) ? r : 5,
        TeachingQuality = int.TryParse(At(x,8), out var tq) ? tq : 5,
        Supportiveness = int.TryParse(At(x,9), out var sup) ? sup : 5,
        Comment = At(x,10),
        CreatedAt = DateTime.TryParse(At(x,11), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt) ? dt : DateTime.UtcNow
    };
}
