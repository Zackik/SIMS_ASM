using SIMS.Models;

namespace SIMS.Services;

public interface IStudentService
{
    Task<List<Student>> GetAllAsync(string? search = null);
    Task<Student?> GetAsync(string id);
    Task<Student?> GetByIdentityAsync(string? studentNumber, string? email);
    Task<(bool Ok, string Error)> SaveAsync(Student student, string? initialPassword = null);
    Task DeleteAsync(string id);
}

public interface ITeacherService
{
    Task<List<Teacher>> GetAllAsync(string? search = null);
    Task<Teacher?> GetAsync(string id);
    Task<Teacher?> GetByIdentityAsync(string? teacherCode, string? email, string? fullName);
    Task<(bool Ok, string Error)> SaveAsync(Teacher teacher, string? initialPassword = null);
    Task<(bool Ok, string Error)> DeleteAsync(string id);
}

public sealed class TeacherService(CsvStore store) : ITeacherService
{
    public async Task<List<Teacher>> GetAllAsync(string? search = null)
    {
        var items = await store.GetTeachersAsync();
        if (!string.IsNullOrWhiteSpace(search))
            items = items.Where(x => x.TeacherCode.Contains(search, StringComparison.OrdinalIgnoreCase)
                || x.FullName.Contains(search, StringComparison.OrdinalIgnoreCase)
                || x.Email.Contains(search, StringComparison.OrdinalIgnoreCase)
                || x.Department.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
        return items.OrderBy(x => x.FullName).ToList();
    }

    public async Task<Teacher?> GetAsync(string id) => (await store.GetTeachersAsync()).FirstOrDefault(x => x.Id == id);

    public async Task<Teacher?> GetByIdentityAsync(string? teacherCode, string? email, string? fullName)
    {
        var items = await store.GetTeachersAsync();
        if (!string.IsNullOrWhiteSpace(teacherCode))
        {
            var byCode = items.FirstOrDefault(x => x.TeacherCode.Equals(teacherCode, StringComparison.OrdinalIgnoreCase));
            if (byCode is not null) return byCode;
        }
        if (!string.IsNullOrWhiteSpace(email))
        {
            var byEmail = items.FirstOrDefault(x => x.Email.Equals(email, StringComparison.OrdinalIgnoreCase));
            if (byEmail is not null) return byEmail;
        }
        if (!string.IsNullOrWhiteSpace(fullName))
            return items.FirstOrDefault(x => x.FullName.Equals(fullName, StringComparison.OrdinalIgnoreCase));
        return null;
    }

    public async Task<(bool Ok, string Error)> SaveAsync(Teacher teacher, string? initialPassword = null)
    {
        teacher.TeacherCode = (teacher.TeacherCode ?? "").Trim().ToUpperInvariant();
        teacher.FullName = (teacher.FullName ?? "").Trim();
        teacher.Email = (teacher.Email ?? "").Trim();
        teacher.Department = string.IsNullOrWhiteSpace(teacher.Department) ? "Computing" : teacher.Department.Trim();

        if (string.IsNullOrWhiteSpace(teacher.TeacherCode) || string.IsNullOrWhiteSpace(teacher.FullName))
            return (false, "Teacher code and full name are required.");
        if (string.IsNullOrWhiteSpace(teacher.Email) || !teacher.Email.Contains('@'))
            return (false, "Enter a valid email address.");

        var items = await store.GetTeachersAsync();
        if (items.Any(x => x.TeacherCode.Equals(teacher.TeacherCode, StringComparison.OrdinalIgnoreCase) && x.Id != teacher.Id))
            return (false, "That teacher code already exists.");
        if (items.Any(x => x.Email.Equals(teacher.Email, StringComparison.OrdinalIgnoreCase) && x.Id != teacher.Id))
            return (false, "That email address is already registered to another teacher.");

        var existing = string.IsNullOrWhiteSpace(teacher.Id) ? null : items.FirstOrDefault(x => x.Id == teacher.Id);
        var previousCode = existing?.TeacherCode ?? teacher.TeacherCode;
        var previousEmail = existing?.Email ?? teacher.Email;
        var previousName = existing?.FullName ?? teacher.FullName;

        if (string.IsNullOrWhiteSpace(teacher.Id)) teacher.Id = Guid.NewGuid().ToString("N");
        if (existing is not null) items[items.FindIndex(x => x.Id == teacher.Id)] = teacher;
        else items.Add(teacher);

        await store.SaveTeachersAsync(items);
        await SyncTeacherUserAsync(teacher, previousCode, previousEmail, initialPassword);

        // Propagate updated teacher name/code to schedules and courses.
        var schedules = await store.GetSchedulesAsync();
        bool schChanged = false;
        foreach (var sch in schedules.Where(s => s.TeacherCode.Equals(previousCode, StringComparison.OrdinalIgnoreCase)))
        {
            sch.TeacherCode = teacher.TeacherCode;
            sch.TeacherName = teacher.FullName;
            schChanged = true;
        }
        if (schChanged) await store.SaveSchedulesAsync(schedules);

        if (!previousName.Equals(teacher.FullName, StringComparison.Ordinal))
        {
            var courses = await store.GetCoursesAsync();
            bool courseChanged = false;
            foreach (var c in courses.Where(c => c.TeacherName.Equals(previousName, StringComparison.OrdinalIgnoreCase)))
            {
                c.TeacherName = teacher.FullName;
                courseChanged = true;
            }
            if (courseChanged) await store.SaveCoursesAsync(courses);
        }

        return (true, "");
    }

    private async Task SyncTeacherUserAsync(Teacher teacher, string previousCode, string previousEmail, string? initialPassword)
    {
        var users = await store.GetUsersAsync();
        var user = users.FirstOrDefault(u =>
            u.Role == "Teacher" &&
            ((!string.IsNullOrWhiteSpace(u.TeacherCode) && u.TeacherCode.Equals(previousCode, StringComparison.OrdinalIgnoreCase)) ||
             (!string.IsNullOrWhiteSpace(u.Email) && u.Email.Equals(previousEmail, StringComparison.OrdinalIgnoreCase)) ||
             u.Username.Equals(previousCode, StringComparison.OrdinalIgnoreCase)));

        if (user is null)
        {
            var username = teacher.TeacherCode.ToLowerInvariant();
            if (users.Any(u => u.Username.Equals(username, StringComparison.OrdinalIgnoreCase)))
                username = teacher.Email.ToLowerInvariant();

            user = new AppUser
            {
                Username = username,
                DisplayName = teacher.FullName,
                Email = teacher.Email,
                TeacherCode = teacher.TeacherCode,
                Role = "Teacher",
                IsActive = teacher.IsActive
            };
            var password = string.IsNullOrWhiteSpace(initialPassword) ? "Teacher123!" : initialPassword;
            user.PasswordHash = store.HashPassword(user, password);
            users.Add(user);
        }
        else
        {
            user.DisplayName = teacher.FullName;
            user.Email = teacher.Email;
            user.TeacherCode = teacher.TeacherCode;
            user.IsActive = teacher.IsActive;
            if (!string.IsNullOrWhiteSpace(initialPassword))
                user.PasswordHash = store.HashPassword(user, initialPassword);
        }

        await store.SaveUsersAsync(users);
    }

    public async Task<(bool Ok, string Error)> DeleteAsync(string id)
    {
        var items = await store.GetTeachersAsync();
        var target = items.FirstOrDefault(x => x.Id == id);
        if (target is null)
            return (false, "Không tìm thấy giáo viên.");

        var schedules = await store.GetSchedulesAsync();
        var assignedCount = schedules.Count(s =>
            s.TeacherCode.Equals(target.TeacherCode, StringComparison.OrdinalIgnoreCase) ||
            (string.IsNullOrWhiteSpace(s.TeacherCode) && s.TeacherName.Equals(target.FullName, StringComparison.OrdinalIgnoreCase)));
        if (assignedCount > 0)
            return (false, $"Không thể xoá giáo viên {target.FullName} ({target.TeacherCode}) vì đang có {assignedCount} lịch dạy trên hệ thống. Chỉ có thể xoá khi giáo viên không có lớp dạy.");

        items.RemoveAll(x => x.Id == id);
        await store.SaveTeachersAsync(items);

        var users = await store.GetUsersAsync();
        if (users.RemoveAll(u => u.Role == "Teacher" && (u.TeacherCode.Equals(target.TeacherCode, StringComparison.OrdinalIgnoreCase) || u.Email.Equals(target.Email, StringComparison.OrdinalIgnoreCase))) > 0)
            await store.SaveUsersAsync(users);

        return (true, "");
    }
}

public interface IUserService
{
    Task<AppUser?> AuthenticateAsync(string identifier, string password);
    Task<AppUser?> GetByIdAsync(string id);
    Task<(bool Ok, string Error)> ChangePasswordAsync(string userId, string currentPassword, string newPassword);
}

public sealed class UserService(CsvStore store) : IUserService
{
    public async Task<AppUser?> AuthenticateAsync(string identifier, string password)
    {
        var key = identifier.Trim();
        var user = (await store.GetUsersAsync()).FirstOrDefault(x =>
            x.IsActive &&
            (x.Username.Equals(key, StringComparison.OrdinalIgnoreCase) ||
             (!string.IsNullOrWhiteSpace(x.Email) && x.Email.Equals(key, StringComparison.OrdinalIgnoreCase))));

        if (user is null || !store.VerifyPassword(user, password))
            return null;

        if (user.Role == "Student")
        {
            var student = (await store.GetStudentsAsync()).FirstOrDefault(s =>
                (!string.IsNullOrWhiteSpace(user.StudentNumber) && s.StudentNumber.Equals(user.StudentNumber, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(user.Email) && s.Email.Equals(user.Email, StringComparison.OrdinalIgnoreCase)));
            if (student is not null)
            {
                if (!student.IsActive) return null;
                user.StudentNumber = student.StudentNumber;
                user.Email = student.Email;
                user.DisplayName = student.FullName;
            }
        }
        else if (user.Role == "Teacher")
        {
            var teacher = (await store.GetTeachersAsync()).FirstOrDefault(t =>
                (!string.IsNullOrWhiteSpace(user.TeacherCode) && t.TeacherCode.Equals(user.TeacherCode, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(user.Email) && t.Email.Equals(user.Email, StringComparison.OrdinalIgnoreCase)) ||
                t.FullName.Equals(user.DisplayName, StringComparison.OrdinalIgnoreCase));
            if (teacher is not null)
            {
                if (!teacher.IsActive) return null;
                user.TeacherCode = teacher.TeacherCode;
                user.Email = teacher.Email;
                user.DisplayName = teacher.FullName;
            }
        }

        return user;
    }

    public async Task<AppUser?> GetByIdAsync(string id) => (await store.GetUsersAsync()).FirstOrDefault(x => x.Id == id);

    public async Task<(bool Ok, string Error)> ChangePasswordAsync(string userId, string currentPassword, string newPassword)
    {
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            return (false, "New password must be at least 6 characters.");

        var users = await store.GetUsersAsync();
        var user = users.FirstOrDefault(x => x.Id == userId);
        if (user is null) return (false, "Account not found.");
        if (!store.VerifyPassword(user, currentPassword))
            return (false, "Current password is incorrect.");

        user.PasswordHash = store.HashPassword(user, newPassword);
        await store.SaveUsersAsync(users);
        return (true, "");
    }
}

public interface ICourseService
{
    Task<List<Course>> GetAllAsync();
    Task<Course?> GetByCodeAsync(string code);
    Task<(bool Ok, string Error)> SaveAsync(Course course);
    Task DeleteAsync(string id);
}

public sealed class CourseService(CsvStore store) : ICourseService
{
    public async Task<List<Course>> GetAllAsync() => (await store.GetCoursesAsync()).OrderBy(x => x.Code).ToList();

    public async Task<Course?> GetByCodeAsync(string code) =>
        (await store.GetCoursesAsync()).FirstOrDefault(x => x.Code.Equals(code, StringComparison.OrdinalIgnoreCase));

    public async Task<(bool Ok, string Error)> SaveAsync(Course course)
    {
        course.Code = (course.Code ?? "").Trim().ToUpperInvariant();
        course.Name = (course.Name ?? "").Trim();
        course.TeacherName = (course.TeacherName ?? "").Trim();
        course.TeacherCode = (course.TeacherCode ?? "").Trim().ToUpperInvariant();
        course.Description = (course.Description ?? "").Trim();
        if (course.Credits < 1 || course.Credits > 10) course.Credits = 3;

        if (string.IsNullOrWhiteSpace(course.Code) || string.IsNullOrWhiteSpace(course.Name))
            return (false, "Course code and name are required.");

        var items = await store.GetCoursesAsync();
        if (items.Any(x => x.Code.Equals(course.Code, StringComparison.OrdinalIgnoreCase) && x.Id != course.Id))
            return (false, "That course code already exists.");

        // Resolve teacher code / name consistently from teachers.csv.
        var teachers = await store.GetTeachersAsync();
        var matchedTeacher = !string.IsNullOrWhiteSpace(course.TeacherCode)
            ? teachers.FirstOrDefault(t => t.TeacherCode.Equals(course.TeacherCode, StringComparison.OrdinalIgnoreCase))
            : null;
        if (matchedTeacher is null && !string.IsNullOrWhiteSpace(course.TeacherName))
            matchedTeacher = teachers.FirstOrDefault(t => t.FullName.Equals(course.TeacherName, StringComparison.OrdinalIgnoreCase));
        if (matchedTeacher is not null)
        {
            course.TeacherCode = matchedTeacher.TeacherCode;
            course.TeacherName = matchedTeacher.FullName;
        }
        else if (string.IsNullOrWhiteSpace(course.TeacherName))
        {
            course.TeacherCode = "";
        }

        var existing = string.IsNullOrWhiteSpace(course.Id) ? null : items.FirstOrDefault(x => x.Id == course.Id);
        var previousCode = existing?.Code ?? course.Code;

        if (string.IsNullOrWhiteSpace(course.Id)) course.Id = Guid.NewGuid().ToString("N");
        if (existing is not null) items[items.FindIndex(x => x.Id == course.Id)] = course;
        else items.Add(course);
        await store.SaveCoursesAsync(items);

        if (!previousCode.Equals(course.Code, StringComparison.OrdinalIgnoreCase))
            await PropagateCourseCodeRenameAsync(previousCode, course.Code);

        return (true, "");
    }

    private async Task PropagateCourseCodeRenameAsync(string oldCode, string newCode)
    {
        var enrollments = await store.GetEnrollmentsAsync();
        if (enrollments.Any(e => e.CourseCode.Equals(oldCode, StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var e in enrollments.Where(e => e.CourseCode.Equals(oldCode, StringComparison.OrdinalIgnoreCase)))
                e.CourseCode = newCode;
            await store.SaveEnrollmentsAsync(enrollments);
        }

        var marks = await store.GetMarksAsync();
        if (marks.Any(m => m.CourseCode.Equals(oldCode, StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var m in marks.Where(m => m.CourseCode.Equals(oldCode, StringComparison.OrdinalIgnoreCase)))
                m.CourseCode = newCode;
            await store.SaveMarksAsync(marks);
        }

        var schedules = await store.GetSchedulesAsync();
        if (schedules.Any(s => s.CourseCode.Equals(oldCode, StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var s in schedules.Where(s => s.CourseCode.Equals(oldCode, StringComparison.OrdinalIgnoreCase)))
                s.CourseCode = newCode;
            await store.SaveSchedulesAsync(schedules);
        }

        var fees = await store.GetCourseFeesAsync();
        if (fees.Any(f => f.CourseCode.Equals(oldCode, StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var f in fees.Where(f => f.CourseCode.Equals(oldCode, StringComparison.OrdinalIgnoreCase)))
                f.CourseCode = newCode;
            await store.SaveCourseFeesAsync(fees);
        }

        var payments = await store.GetTuitionPaymentsAsync();
        if (payments.Any(p => p.CourseCode.Equals(oldCode, StringComparison.OrdinalIgnoreCase)))
        {
            foreach (var p in payments.Where(p => p.CourseCode.Equals(oldCode, StringComparison.OrdinalIgnoreCase)))
                p.CourseCode = newCode;
            await store.SaveTuitionPaymentsAsync(payments);
        }
    }

    public async Task DeleteAsync(string id)
    {
        var items = await store.GetCoursesAsync();
        var target = items.FirstOrDefault(x => x.Id == id);
        items.RemoveAll(x => x.Id == id);
        await store.SaveCoursesAsync(items);

        if (target is not null)
        {
            var enrollments = await store.GetEnrollmentsAsync();
            if (enrollments.RemoveAll(e => e.CourseCode.Equals(target.Code, StringComparison.OrdinalIgnoreCase)) > 0)
                await store.SaveEnrollmentsAsync(enrollments);

            var schedules = await store.GetSchedulesAsync();
            if (schedules.RemoveAll(s => s.CourseCode.Equals(target.Code, StringComparison.OrdinalIgnoreCase)) > 0)
                await store.SaveSchedulesAsync(schedules);
        }
    }
}

public interface IEnrollmentService
{
    Task<List<Enrollment>> GetAllAsync();
    Task<List<Enrollment>> GetByStudentAsync(string studentNumber);
    Task<List<Enrollment>> GetByCourseAsync(string courseCode);
    Task<(bool Ok, string Error)> EnrollAsync(string studentNumber, string courseCode);
    Task<(int Added, string Error)> EnrollManyAsync(string studentNumber, IEnumerable<string> courseCodes);
    Task<(int Added, string Error)> EnrollStudentsInCourseAsync(string courseCode, IEnumerable<string> studentNumbers);
    Task<(bool Ok, string Error)> DropAsync(string studentNumber, string courseCode);
}

public sealed class EnrollmentService(CsvStore store, INotificationService notifications) : IEnrollmentService
{
    public async Task<List<Enrollment>> GetAllAsync() => await store.GetEnrollmentsAsync();

    public async Task<List<Enrollment>> GetByStudentAsync(string studentNumber) =>
        (await store.GetEnrollmentsAsync())
            .Where(x => x.StudentNumber.Equals(studentNumber.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(x => x.CourseCode)
            .ToList();

    public async Task<List<Enrollment>> GetByCourseAsync(string courseCode) =>
        (await store.GetEnrollmentsAsync())
            .Where(x => x.CourseCode.Equals(courseCode.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();

    public async Task<(bool Ok, string Error)> EnrollAsync(string studentNumber, string courseCode)
    {
        var stuNum = (studentNumber ?? "").Trim();
        var cCode = (courseCode ?? "").Trim();
        if (string.IsNullOrWhiteSpace(stuNum) || string.IsNullOrWhiteSpace(cCode))
            return (false, "Vui lòng chọn sinh viên và môn học.");

        var students = await store.GetStudentsAsync();
        var student = students.FirstOrDefault(s => s.StudentNumber.Equals(stuNum, StringComparison.OrdinalIgnoreCase) && s.IsActive);
        if (student is null) return (false, "Không tìm thấy sinh viên đang hoạt động.");

        var courses = await store.GetCoursesAsync();
        var course = courses.FirstOrDefault(c => c.Code.Equals(cCode, StringComparison.OrdinalIgnoreCase));
        if (course is null) return (false, "Khóa học không tồn tại.");

        var enrollments = await store.GetEnrollmentsAsync();
        if (enrollments.Any(e => e.StudentNumber.Equals(student.StudentNumber, StringComparison.OrdinalIgnoreCase) && e.CourseCode.Equals(course.Code, StringComparison.OrdinalIgnoreCase)))
            return (false, $"Sinh viên {student.FullName} ({student.StudentNumber}) đã có trong khóa học {course.Code}.");

        enrollments.Add(new Enrollment
        {
            StudentNumber = student.StudentNumber,
            CourseCode = course.Code,
            EnrolledAt = DateTime.UtcNow
        });
        await store.SaveEnrollmentsAsync(enrollments);
        await notifications.CreateAsync(new Notification
        {
            Title = $"Ghi danh môn {course.Code}",
            Message = $"Bạn đã tham gia khóa học {course.Code} — {course.Name}.",
            Category = "Enrollment",
            TargetRole = "Student",
            TargetCode = student.StudentNumber,
            LinkUrl = "/Portal/Courses",
            CreatedBy = "Academic Portal"
        });
        return (true, "");
    }

    public async Task<(int Added, string Error)> EnrollManyAsync(string studentNumber, IEnumerable<string> courseCodes)
    {
        var stuNum = (studentNumber ?? "").Trim();
        var codes = courseCodes.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (codes.Count == 0) return (0, "Vui lòng chọn ít nhất một khóa học.");

        var students = await store.GetStudentsAsync();
        var student = students.FirstOrDefault(s => s.StudentNumber.Equals(stuNum, StringComparison.OrdinalIgnoreCase) && s.IsActive);
        if (student is null) return (0, "Không tìm thấy sinh viên đang hoạt động.");

        var courses = await store.GetCoursesAsync();
        var enrollments = await store.GetEnrollmentsAsync();
        int added = 0;

        foreach (var code in codes)
        {
            var course = courses.FirstOrDefault(c => c.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
            if (course is null) continue;
            if (enrollments.Any(e => e.StudentNumber.Equals(student.StudentNumber, StringComparison.OrdinalIgnoreCase) && e.CourseCode.Equals(course.Code, StringComparison.OrdinalIgnoreCase)))
                continue;

            enrollments.Add(new Enrollment
            {
                StudentNumber = student.StudentNumber,
                CourseCode = course.Code,
                EnrolledAt = DateTime.UtcNow
            });
            added++;
        }

        if (added > 0)
        {
            await store.SaveEnrollmentsAsync(enrollments);
            foreach (var code in codes)
            {
                var c = courses.FirstOrDefault(x => x.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
                if (c is null) continue;
                await notifications.CreateAsync(new Notification
                {
                    Title = $"Ghi danh môn {c.Code}",
                    Message = $"Bạn đã tham gia khóa học {c.Code} — {c.Name}.",
                    Category = "Enrollment",
                    TargetRole = "Student",
                    TargetCode = student.StudentNumber,
                    LinkUrl = "/Portal/Courses",
                    CreatedBy = "Academic Portal"
                });
            }
        }
        return added > 0 ? (added, "") : (0, "Các khóa học đã chọn đều đã được đăng ký hoặc không hợp lệ.");
    }

    public async Task<(int Added, string Error)> EnrollStudentsInCourseAsync(string courseCode, IEnumerable<string> studentNumbers)
    {
        var cCode = (courseCode ?? "").Trim();
        var numbers = studentNumbers.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (numbers.Count == 0) return (0, "Vui lòng chọn ít nhất một sinh viên để thêm vào khóa học.");

        var courses = await store.GetCoursesAsync();
        var course = courses.FirstOrDefault(c => c.Code.Equals(cCode, StringComparison.OrdinalIgnoreCase));
        if (course is null) return (0, "Khóa học không tồn tại.");

        var students = await store.GetStudentsAsync();
        var enrollments = await store.GetEnrollmentsAsync();
        int added = 0;

        foreach (var num in numbers)
        {
            var student = students.FirstOrDefault(s => s.StudentNumber.Equals(num, StringComparison.OrdinalIgnoreCase) && s.IsActive);
            if (student is null) continue;
            if (enrollments.Any(e => e.StudentNumber.Equals(student.StudentNumber, StringComparison.OrdinalIgnoreCase) && e.CourseCode.Equals(course.Code, StringComparison.OrdinalIgnoreCase)))
                continue;

            enrollments.Add(new Enrollment
            {
                StudentNumber = student.StudentNumber,
                CourseCode = course.Code,
                EnrolledAt = DateTime.UtcNow
            });
            added++;
        }

        if (added > 0)
        {
            await store.SaveEnrollmentsAsync(enrollments);
            foreach (var num in numbers)
            {
                await notifications.CreateAsync(new Notification
                {
                    Title = $"Được thêm vào khóa học {course.Code}",
                    Message = $"Quản trị viên đã ghi danh bạn vào khóa học {course.Code} — {course.Name}.",
                    Category = "Enrollment",
                    TargetRole = "Student",
                    TargetCode = num.ToUpperInvariant(),
                    LinkUrl = "/Portal/Courses",
                    CreatedBy = "Administrator"
                });
            }
        }
        return added > 0 ? (added, "") : (0, "Các sinh viên đã chọn đều đã có trong khóa học hoặc chưa kích hoạt.");
    }

    public async Task<(bool Ok, string Error)> DropAsync(string studentNumber, string courseCode)
    {
        var stuNum = (studentNumber ?? "").Trim();
        var cCode = (courseCode ?? "").Trim();

        var marks = await store.GetMarksAsync();
        if (marks.Any(m => m.StudentNumber.Equals(stuNum, StringComparison.OrdinalIgnoreCase) && m.CourseCode.Equals(cCode, StringComparison.OrdinalIgnoreCase)))
            return (false, $"Không thể huỷ ghi danh môn {cCode} vì đã có điểm.");

        var payments = await store.GetTuitionPaymentsAsync();
        if (payments.Any(p => p.StudentNumber.Equals(stuNum, StringComparison.OrdinalIgnoreCase) && p.CourseCode.Equals(cCode, StringComparison.OrdinalIgnoreCase)))
            return (false, $"Không thể huỷ ghi danh môn {cCode} vì đã có giao dịch học phí.");

        var enrollments = await store.GetEnrollmentsAsync();
        var removed = enrollments.RemoveAll(e =>
            e.StudentNumber.Equals(stuNum, StringComparison.OrdinalIgnoreCase) &&
            e.CourseCode.Equals(cCode, StringComparison.OrdinalIgnoreCase));
        if (removed == 0) return (false, "Không tìm thấy bản ghi đăng ký môn học.");

        await store.SaveEnrollmentsAsync(enrollments);
        return (true, "");
    }
}

public interface IMarkService
{
    Task<List<Mark>> GetAllAsync(string? studentNumber = null, string? courseCode = null);
    Task<Mark?> GetAsync(string id);
    Task<(bool Ok, string Error)> SaveAsync(Mark mark);
    Task DeleteAsync(string id);
}

public sealed class MarkService(CsvStore store, INotificationService notifications) : IMarkService
{
    public async Task<List<Mark>> GetAllAsync(string? studentNumber = null, string? courseCode = null)
    {
        var items = await store.GetMarksAsync();
        if (!string.IsNullOrWhiteSpace(studentNumber))
            items = items.Where(x => x.StudentNumber.Equals(studentNumber, StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrWhiteSpace(courseCode))
            items = items.Where(x => x.CourseCode.Equals(courseCode, StringComparison.OrdinalIgnoreCase)).ToList();
        return items.OrderBy(x => x.StudentNumber).ThenBy(x => x.CourseCode).ThenBy(x => x.Assessment).ToList();
    }

    public async Task<Mark?> GetAsync(string id) => (await store.GetMarksAsync()).FirstOrDefault(x => x.Id == id);

    public async Task<(bool Ok, string Error)> SaveAsync(Mark mark)
    {
        mark.StudentNumber = (mark.StudentNumber ?? "").Trim().ToUpperInvariant();
        mark.CourseCode = (mark.CourseCode ?? "").Trim().ToUpperInvariant();
        mark.Assessment = (mark.Assessment ?? "").Trim();

        if (string.IsNullOrWhiteSpace(mark.StudentNumber) || string.IsNullOrWhiteSpace(mark.CourseCode) || string.IsNullOrWhiteSpace(mark.Assessment))
            return (false, "Student, course, and assessment name are required.");
        if (mark.Score < 0 || mark.Score > 100)
            return (false, "Score must be between 0 and 100.");

        var students = await store.GetStudentsAsync();
        var student = students.FirstOrDefault(s => s.StudentNumber.Equals(mark.StudentNumber, StringComparison.OrdinalIgnoreCase));
        if (student is null) return (false, "Selected student does not exist.");

        var courses = await store.GetCoursesAsync();
        var course = courses.FirstOrDefault(c => c.Code.Equals(mark.CourseCode, StringComparison.OrdinalIgnoreCase));
        if (course is null) return (false, "Selected course does not exist.");

        mark.StudentNumber = student.StudentNumber;
        mark.CourseCode = course.Code;
        mark.UpdatedAt = DateTime.UtcNow;

        var items = await store.GetMarksAsync();
        if (string.IsNullOrWhiteSpace(mark.Id)) mark.Id = Guid.NewGuid().ToString("N");
        var idx = items.FindIndex(x => x.Id == mark.Id);
        if (idx >= 0) items[idx] = mark;
        else items.Add(mark);

        await store.SaveMarksAsync(items);

        await notifications.CreateAsync(new Notification
        {
            Title = $"Cập nhật điểm {course.Code}",
            Message = $"Bài đánh giá \"{mark.Assessment}\" đã được chấm {mark.Score:0.#}/100 ({mark.BtecGrade}).",
            Category = "Grade",
            TargetRole = "Student",
            TargetCode = student.StudentNumber,
            LinkUrl = $"/Portal/Transcript?courseCode={course.Code}",
            CreatedBy = "Academic Assessment"
        });

        var enrollments = await store.GetEnrollmentsAsync();
        if (!enrollments.Any(e => e.StudentNumber.Equals(student.StudentNumber, StringComparison.OrdinalIgnoreCase) && e.CourseCode.Equals(course.Code, StringComparison.OrdinalIgnoreCase)))
        {
            enrollments.Add(new Enrollment { StudentNumber = student.StudentNumber, CourseCode = course.Code, EnrolledAt = DateTime.UtcNow });
            await store.SaveEnrollmentsAsync(enrollments);
        }

        return (true, "");
    }

    public async Task DeleteAsync(string id)
    {
        var items = await store.GetMarksAsync();
        items.RemoveAll(x => x.Id == id);
        await store.SaveMarksAsync(items);
    }
}

public sealed class TeacherScope
{
    public Teacher? Teacher { get; init; }
    public List<ScheduleDetailItem> Schedules { get; init; } = new();
    public HashSet<string> CourseCodes { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> StudentNumbers { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, HashSet<string>> StudentsByCourse { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public bool CanAccessStudent(string studentNumber) => StudentNumbers.Contains(studentNumber);
    public bool CanAccessCourse(string courseCode) => CourseCodes.Contains(courseCode);
    public bool CanManageMark(string studentNumber, string courseCode) =>
        StudentsByCourse.TryGetValue(courseCode, out var set) && set.Contains(studentNumber);
}

public interface IScheduleService
{
    Task<List<ScheduleDetailItem>> GetAllDetailsAsync(string? teacherCode = null, string? studentNumber = null, string? courseCode = null, string? dayOfWeek = null, string? session = null);
    Task<List<ScheduleDetailItem>> GetForStudentAsync(string studentNumber);
    Task<List<ScheduleDetailItem>> GetForTeacherAsync(Teacher? teacher, string? fallbackName = null);
    Task<TeacherScope> GetTeacherScopeAsync(Teacher? teacher, string? fallbackName = null);
    Task<ClassSchedule?> GetAsync(string id);
    Task<(bool Ok, string Error)> SaveAsync(ClassSchedule schedule);
    Task DeleteAsync(string id);
}

public sealed class ScheduleService(CsvStore store, INotificationService notifications) : IScheduleService
{
    private static int DayIndex(string day)
    {
        var idx = Array.FindIndex(ClassSchedule.DaysOrder, d => d.Equals(day, StringComparison.OrdinalIgnoreCase));
        return idx >= 0 ? idx : 99;
    }

    private static int SessionIndex(string session)
    {
        var idx = Array.FindIndex(ClassSchedule.SessionOptions, s => s.Equals(session, StringComparison.OrdinalIgnoreCase));
        return idx >= 0 ? idx : 99;
    }

    public async Task<List<ScheduleDetailItem>> GetAllDetailsAsync(
        string? teacherCode = null,
        string? studentNumber = null,
        string? courseCode = null,
        string? dayOfWeek = null,
        string? session = null)
    {
        var schedules = await store.GetSchedulesAsync();
        var courses = (await store.GetCoursesAsync()).ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
        var teachers = (await store.GetTeachersAsync()).ToDictionary(t => t.TeacherCode, StringComparer.OrdinalIgnoreCase);
        var students = (await store.GetStudentsAsync()).Where(s => s.IsActive).ToList();
        var studentByNum = students.ToDictionary(s => s.StudentNumber, StringComparer.OrdinalIgnoreCase);
        var enrollments = await store.GetEnrollmentsAsync();

        // Students already assigned to an explicit class for a course must not bleed into auto-enrollment slots of other classes for the same course.
        var explicitlyAssignedByCourse = schedules
            .Where(s => s.StudentNumbers.Count > 0)
            .GroupBy(s => s.CourseCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => g.SelectMany(x => x.StudentNumbers).ToHashSet(StringComparer.OrdinalIgnoreCase),
                StringComparer.OrdinalIgnoreCase);

        var details = schedules.Select(s =>
        {
            var isAuto = s.StudentNumbers.Count == 0;
            List<Student> classStudents;
            if (!isAuto)
            {
                classStudents = s.StudentNumbers
                    .Select(num => studentByNum.TryGetValue(num, out var st) ? st : null)
                    .Where(st => st is not null)
                    .Cast<Student>()
                    .OrderBy(st => st.FullName)
                    .ToList();
            }
            else
            {
                explicitlyAssignedByCourse.TryGetValue(s.CourseCode, out var assignedElsewhere);
                var enrolledNums = enrollments
                    .Where(e => e.CourseCode.Equals(s.CourseCode, StringComparison.OrdinalIgnoreCase))
                    .Select(e => e.StudentNumber)
                    .Where(num => assignedElsewhere is null || !assignedElsewhere.Contains(num))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                classStudents = students
                    .Where(st => enrolledNums.Contains(st.StudentNumber))
                    .OrderBy(st => st.FullName)
                    .ToList();
            }

            teachers.TryGetValue(s.TeacherCode, out var teacher);
            courses.TryGetValue(s.CourseCode, out var course);

            return new ScheduleDetailItem
            {
                Schedule = s,
                CourseName = course?.Name ?? s.CourseCode,
                Teacher = teacher,
                Students = classStudents,
                IsAutoFromEnrollment = isAuto
            };
        }).ToList();

        if (!string.IsNullOrWhiteSpace(teacherCode))
            details = details.Where(d => d.Schedule.TeacherCode.Equals(teacherCode, StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrWhiteSpace(studentNumber))
            details = details.Where(d => d.Students.Any(st => st.StudentNumber.Equals(studentNumber, StringComparison.OrdinalIgnoreCase))).ToList();
        if (!string.IsNullOrWhiteSpace(courseCode))
            details = details.Where(d => d.Schedule.CourseCode.Equals(courseCode, StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrWhiteSpace(dayOfWeek))
            details = details.Where(d => d.Schedule.DayOfWeek.Equals(dayOfWeek, StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrWhiteSpace(session))
            details = details.Where(d => d.Schedule.Session.Equals(session, StringComparison.OrdinalIgnoreCase)).ToList();

        return details
            .OrderBy(d => DayIndex(d.Schedule.DayOfWeek))
            .ThenBy(d => SessionIndex(d.Schedule.Session))
            .ThenBy(d => d.Schedule.ClassName)
            .ToList();
    }

    public async Task<List<ScheduleDetailItem>> GetForStudentAsync(string studentNumber) =>
        await GetAllDetailsAsync(studentNumber: studentNumber);

    public async Task<List<ScheduleDetailItem>> GetForTeacherAsync(Teacher? teacher, string? fallbackName = null)
    {
        var all = await GetAllDetailsAsync();
        if (teacher is not null)
            return all.Where(d => d.Schedule.TeacherCode.Equals(teacher.TeacherCode, StringComparison.OrdinalIgnoreCase)).ToList();
        if (!string.IsNullOrWhiteSpace(fallbackName))
            return all.Where(d => d.Schedule.TeacherName.Equals(fallbackName, StringComparison.OrdinalIgnoreCase)).ToList();
        return new List<ScheduleDetailItem>();
    }

    public async Task<TeacherScope> GetTeacherScopeAsync(Teacher? teacher, string? fallbackName = null)
    {
        var allDetails = await GetAllDetailsAsync();
        var mySchedules = teacher is not null
            ? allDetails.Where(d => d.Schedule.TeacherCode.Equals(teacher.TeacherCode, StringComparison.OrdinalIgnoreCase)).ToList()
            : (!string.IsNullOrWhiteSpace(fallbackName)
                ? allDetails.Where(d => d.Schedule.TeacherName.Equals(fallbackName, StringComparison.OrdinalIgnoreCase)).ToList()
                : new List<ScheduleDetailItem>());

        var courseCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var studentNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var studentsByCourse = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in mySchedules)
        {
            courseCodes.Add(item.Schedule.CourseCode);
            if (!studentsByCourse.TryGetValue(item.Schedule.CourseCode, out var set))
            {
                set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                studentsByCourse[item.Schedule.CourseCode] = set;
            }
            foreach (var st in item.Students)
            {
                studentNumbers.Add(st.StudentNumber);
                set.Add(st.StudentNumber);
            }
        }

        // For courses assigned to this teacher in courses.csv that have no schedules at all yet, include enrolled students of that unscheduled course.
        var allCourses = await store.GetCoursesAsync();
        var coursesWithAnySchedule = allDetails.Select(d => d.Schedule.CourseCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var myAssignedCourses = allCourses.Where(c =>
            (teacher is not null && !string.IsNullOrWhiteSpace(c.TeacherCode) && c.TeacherCode.Equals(teacher.TeacherCode, StringComparison.OrdinalIgnoreCase)) ||
            (teacher is not null && c.TeacherName.Equals(teacher.FullName, StringComparison.OrdinalIgnoreCase)) ||
            (teacher is null && !string.IsNullOrWhiteSpace(fallbackName) && c.TeacherName.Equals(fallbackName, StringComparison.OrdinalIgnoreCase))).ToList();

        if (myAssignedCourses.Count > 0)
        {
            var enrollments = await store.GetEnrollmentsAsync();
            var activeStudents = (await store.GetStudentsAsync()).Where(s => s.IsActive).Select(s => s.StudentNumber).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var c in myAssignedCourses)
            {
                if (coursesWithAnySchedule.Contains(c.Code)) continue;
                courseCodes.Add(c.Code);
                if (!studentsByCourse.TryGetValue(c.Code, out var set))
                {
                    set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    studentsByCourse[c.Code] = set;
                }
                foreach (var e in enrollments.Where(x => x.CourseCode.Equals(c.Code, StringComparison.OrdinalIgnoreCase) && activeStudents.Contains(x.StudentNumber)))
                {
                    studentNumbers.Add(e.StudentNumber);
                    set.Add(e.StudentNumber);
                }
            }
        }

        return new TeacherScope
        {
            Teacher = teacher,
            Schedules = mySchedules,
            CourseCodes = courseCodes,
            StudentNumbers = studentNumbers,
            StudentsByCourse = studentsByCourse
        };
    }

    public async Task<ClassSchedule?> GetAsync(string id) =>
        (await store.GetSchedulesAsync()).FirstOrDefault(x => x.Id == id);

    public async Task<(bool Ok, string Error)> SaveAsync(ClassSchedule schedule)
    {
        schedule.ClassName = (schedule.ClassName ?? "").Trim().ToUpperInvariant();
        schedule.CourseCode = (schedule.CourseCode ?? "").Trim().ToUpperInvariant();
        schedule.TeacherCode = (schedule.TeacherCode ?? "").Trim().ToUpperInvariant();
        schedule.DayOfWeek = (schedule.DayOfWeek ?? "").Trim();
        schedule.Session = (schedule.Session ?? "").Trim();
        schedule.Room = (schedule.Room ?? "").Trim();
        schedule.Notes = (schedule.Notes ?? "").Trim();
        schedule.StudentNumbers = schedule.StudentNumbers
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim().ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (string.IsNullOrWhiteSpace(schedule.ClassName) ||
            string.IsNullOrWhiteSpace(schedule.CourseCode) ||
            string.IsNullOrWhiteSpace(schedule.TeacherCode) ||
            string.IsNullOrWhiteSpace(schedule.DayOfWeek) ||
            string.IsNullOrWhiteSpace(schedule.Session))
        {
            return (false, "Class name, course, teacher, day of week, and session are required.");
        }

        var courses = await store.GetCoursesAsync();
        var course = courses.FirstOrDefault(c => c.Code.Equals(schedule.CourseCode, StringComparison.OrdinalIgnoreCase));
        if (course is null) return (false, "Selected course does not exist.");

        var teachers = await store.GetTeachersAsync();
        var teacher = teachers.FirstOrDefault(t => t.TeacherCode.Equals(schedule.TeacherCode, StringComparison.OrdinalIgnoreCase) && t.IsActive);
        if (teacher is null) return (false, "Selected active teacher does not exist.");

        var existingAll = await store.GetSchedulesAsync();
        var sameSlot = existingAll.Where(x =>
            x.Id != schedule.Id &&
            x.DayOfWeek.Equals(schedule.DayOfWeek, StringComparison.OrdinalIgnoreCase) &&
            x.Session.Equals(schedule.Session, StringComparison.OrdinalIgnoreCase)).ToList();

        var teacherConflict = sameSlot.FirstOrDefault(x => x.TeacherCode.Equals(teacher.TeacherCode, StringComparison.OrdinalIgnoreCase));
        if (teacherConflict is not null)
            return (false, $"Teacher {teacher.FullName} already teaches class {teacherConflict.ClassName} on {schedule.DayOfWeek} ({schedule.Session}).");

        var classConflict = sameSlot.FirstOrDefault(x => x.ClassName.Equals(schedule.ClassName, StringComparison.OrdinalIgnoreCase));
        if (classConflict is not null)
            return (false, $"Class {schedule.ClassName} already has {classConflict.CourseCode} scheduled on {schedule.DayOfWeek} ({schedule.Session}).");

        if (!string.IsNullOrWhiteSpace(schedule.Room))
        {
            var roomConflict = sameSlot.FirstOrDefault(x => x.Room.Equals(schedule.Room, StringComparison.OrdinalIgnoreCase));
            if (roomConflict is not null)
                return (false, $"Room {schedule.Room} is already booked by class {roomConflict.ClassName} on {schedule.DayOfWeek} ({schedule.Session}).");
        }

        schedule.CourseCode = course.Code;
        schedule.TeacherCode = teacher.TeacherCode;
        schedule.TeacherName = teacher.FullName;
        schedule.UpdatedAt = DateTime.UtcNow;

        if (string.IsNullOrWhiteSpace(schedule.Id)) schedule.Id = Guid.NewGuid().ToString("N");
        var idx = existingAll.FindIndex(x => x.Id == schedule.Id);
        if (idx >= 0) existingAll[idx] = schedule;
        else existingAll.Add(schedule);

        await store.SaveSchedulesAsync(existingAll);

        await notifications.CreateAsync(new Notification
        {
            Title = $"Lịch dạy lớp {schedule.ClassName} ({schedule.CourseCode})",
            Message = $"Lớp {schedule.ClassName} — {course.Name} được xếp lịch vào {schedule.DayOfWeek} ({schedule.Session}) tại phòng {(string.IsNullOrWhiteSpace(schedule.Room) ? "TBA" : schedule.Room)}.",
            Category = "Schedule",
            TargetRole = "Teacher",
            TargetCode = teacher.TeacherCode,
            LinkUrl = "/Schedules/Teaching",
            CreatedBy = "Administrator"
        });

        var targetStudents = schedule.StudentNumbers.Count > 0
            ? schedule.StudentNumbers
            : (await store.GetEnrollmentsAsync())
                .Where(e => e.CourseCode.Equals(course.Code, StringComparison.OrdinalIgnoreCase))
                .Select(e => e.StudentNumber)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

        foreach (var stuNum in targetStudents)
        {
            await notifications.CreateAsync(new Notification
            {
                Title = $"Lịch học lớp {schedule.ClassName} ({schedule.CourseCode})",
                Message = $"Môn {course.Name} học vào {schedule.DayOfWeek} ({schedule.Session}) tại {(string.IsNullOrWhiteSpace(schedule.Room) ? "TBA" : schedule.Room)} · GV: {teacher.FullName}.",
                Category = "Schedule",
                TargetRole = "Student",
                TargetCode = stuNum,
                LinkUrl = "/Portal/Schedule",
                CreatedBy = "Administrator"
            });
        }

        return (true, "");
    }

    public async Task DeleteAsync(string id)
    {
        var items = await store.GetSchedulesAsync();
        items.RemoveAll(x => x.Id == id);
        await store.SaveSchedulesAsync(items);
    }
}
