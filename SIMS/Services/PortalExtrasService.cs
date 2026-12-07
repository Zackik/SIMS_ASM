using SIMS.Models;

namespace SIMS.Services;

public interface INotificationService
{
    Task<List<Notification>> GetForUserAsync(string role, string? studentNumber, string? teacherCode, string? username);
    Task<List<Notification>> GetAllAsync();
    Task<int> GetUnreadCountAsync(string role, string? studentNumber, string? teacherCode, string? username, string userKey);
    Task<(bool Ok, string Error)> CreateAsync(Notification notification);
    Task MarkAsReadAsync(string id, string userKey);
    Task MarkAllAsReadAsync(string role, string? studentNumber, string? teacherCode, string? username, string userKey);
    Task DeleteAsync(string id);
}

public sealed class NotificationService(CsvStore store) : INotificationService
{
    private static bool MatchesUser(Notification n, string role, string? studentNumber, string? teacherCode, string? username)
    {
        var roleOk = n.TargetRole.Equals("All", StringComparison.OrdinalIgnoreCase) ||
                     n.TargetRole.Equals(role, StringComparison.OrdinalIgnoreCase);
        if (!roleOk) return false;

        if (string.IsNullOrWhiteSpace(n.TargetCode)) return true;

        return (!string.IsNullOrWhiteSpace(studentNumber) && n.TargetCode.Equals(studentNumber, StringComparison.OrdinalIgnoreCase)) ||
               (!string.IsNullOrWhiteSpace(teacherCode) && n.TargetCode.Equals(teacherCode, StringComparison.OrdinalIgnoreCase)) ||
               (!string.IsNullOrWhiteSpace(username) && n.TargetCode.Equals(username, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<List<Notification>> GetForUserAsync(string role, string? studentNumber, string? teacherCode, string? username) =>
        (await store.GetNotificationsAsync())
            .Where(n => MatchesUser(n, role, studentNumber, teacherCode, username))
            .OrderByDescending(n => n.CreatedAt)
            .ToList();

    public async Task<List<Notification>> GetAllAsync() =>
        (await store.GetNotificationsAsync()).OrderByDescending(n => n.CreatedAt).ToList();

    public async Task<int> GetUnreadCountAsync(string role, string? studentNumber, string? teacherCode, string? username, string userKey)
    {
        var list = await GetForUserAsync(role, studentNumber, teacherCode, username);
        return list.Count(n => !n.IsReadBy(userKey));
    }

    public async Task<(bool Ok, string Error)> CreateAsync(Notification notification)
    {
        notification.Title = (notification.Title ?? "").Trim();
        notification.Message = (notification.Message ?? "").Trim();
        notification.Category = string.IsNullOrWhiteSpace(notification.Category) ? "System" : notification.Category.Trim();
        notification.TargetRole = string.IsNullOrWhiteSpace(notification.TargetRole) ? "All" : notification.TargetRole.Trim();
        notification.TargetCode = (notification.TargetCode ?? "").Trim().ToUpperInvariant();
        notification.LinkUrl = (notification.LinkUrl ?? "").Trim();
        notification.CreatedBy = string.IsNullOrWhiteSpace(notification.CreatedBy) ? "System" : notification.CreatedBy.Trim();

        if (string.IsNullOrWhiteSpace(notification.Title) || string.IsNullOrWhiteSpace(notification.Message))
            return (false, "Tiêu đề và nội dung thông báo là bắt buộc.");

        if (string.IsNullOrWhiteSpace(notification.Id)) notification.Id = Guid.NewGuid().ToString("N");
        notification.CreatedAt = DateTime.UtcNow;

        var items = await store.GetNotificationsAsync();
        items.Add(notification);
        await store.SaveNotificationsAsync(items);
        return (true, "");
    }

    public async Task MarkAsReadAsync(string id, string userKey)
    {
        if (string.IsNullOrWhiteSpace(userKey)) return;
        var items = await store.GetNotificationsAsync();
        var item = items.FirstOrDefault(n => n.Id == id);
        if (item is null || item.IsReadBy(userKey)) return;
        item.ReadByUsers.Add(userKey);
        await store.SaveNotificationsAsync(items);
    }

    public async Task MarkAllAsReadAsync(string role, string? studentNumber, string? teacherCode, string? username, string userKey)
    {
        if (string.IsNullOrWhiteSpace(userKey)) return;
        var items = await store.GetNotificationsAsync();
        bool changed = false;
        foreach (var n in items.Where(n => MatchesUser(n, role, studentNumber, teacherCode, username)))
        {
            if (!n.IsReadBy(userKey))
            {
                n.ReadByUsers.Add(userKey);
                changed = true;
            }
        }
        if (changed) await store.SaveNotificationsAsync(items);
    }

    public async Task DeleteAsync(string id)
    {
        var items = await store.GetNotificationsAsync();
        if (items.RemoveAll(n => n.Id == id) > 0)
            await store.SaveNotificationsAsync(items);
    }
}

public interface ITeacherReviewService
{
    Task<List<TeacherReview>> GetAllAsync();
    Task<List<TeacherReview>> GetByTeacherAsync(string teacherCode);
    Task<List<TeacherReview>> GetByStudentAsync(string studentNumber);
    Task<Dictionary<string, TeacherRatingSummary>> GetSummariesByTeacherAsync();
    Task<(bool Ok, string Error)> SaveReviewAsync(TeacherReview review);
}

public sealed class TeacherReviewService(CsvStore store, IScheduleService schedules, INotificationService notifications) : ITeacherReviewService
{
    public async Task<List<TeacherReview>> GetAllAsync() =>
        (await store.GetTeacherReviewsAsync()).OrderByDescending(r => r.CreatedAt).ToList();

    public async Task<List<TeacherReview>> GetByTeacherAsync(string teacherCode) =>
        (await store.GetTeacherReviewsAsync())
            .Where(r => r.TeacherCode.Equals(teacherCode.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => r.CreatedAt)
            .ToList();

    public async Task<List<TeacherReview>> GetByStudentAsync(string studentNumber) =>
        (await store.GetTeacherReviewsAsync())
            .Where(r => r.StudentNumber.Equals(studentNumber.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(r => r.CreatedAt)
            .ToList();

    public async Task<Dictionary<string, TeacherRatingSummary>> GetSummariesByTeacherAsync()
    {
        var all = await store.GetTeacherReviewsAsync();
        return all.GroupBy(r => r.TeacherCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => new TeacherRatingSummary
                {
                    AverageRating = Math.Round(g.Average(x => x.Rating), 1),
                    ReviewCount = g.Count()
                },
                StringComparer.OrdinalIgnoreCase);
    }

    public async Task<(bool Ok, string Error)> SaveReviewAsync(TeacherReview review)
    {
        review.StudentNumber = (review.StudentNumber ?? "").Trim().ToUpperInvariant();
        review.TeacherCode = (review.TeacherCode ?? "").Trim().ToUpperInvariant();
        review.CourseCode = (review.CourseCode ?? "").Trim().ToUpperInvariant();
        review.ClassName = (review.ClassName ?? "").Trim().ToUpperInvariant();
        review.Comment = (review.Comment ?? "").Trim();

        if (string.IsNullOrWhiteSpace(review.StudentNumber) ||
            string.IsNullOrWhiteSpace(review.TeacherCode) ||
            string.IsNullOrWhiteSpace(review.CourseCode))
        {
            return (false, "Thiếu thông tin sinh viên, giáo viên hoặc môn học.");
        }

        if (review.Rating < 1 || review.Rating > 5 ||
            review.TeachingQuality < 1 || review.TeachingQuality > 5 ||
            review.Supportiveness < 1 || review.Supportiveness > 5)
        {
            return (false, "Điểm đánh giá phải từ 1 đến 5 sao.");
        }

        var student = (await store.GetStudentsAsync())
            .FirstOrDefault(s => s.StudentNumber.Equals(review.StudentNumber, StringComparison.OrdinalIgnoreCase) && s.IsActive);
        if (student is null) return (false, "Không tìm thấy hồ sơ sinh viên.");

        var teacher = (await store.GetTeachersAsync())
            .FirstOrDefault(t => t.TeacherCode.Equals(review.TeacherCode, StringComparison.OrdinalIgnoreCase));
        if (teacher is null) return (false, "Không tìm thấy giáo viên.");

        // Verify the student actually joined a scheduled class or enrolled in a course taught by this teacher.
        var mySchedules = await schedules.GetForStudentAsync(student.StudentNumber);
        var joinedSchedule = mySchedules.FirstOrDefault(s =>
            s.Schedule.TeacherCode.Equals(teacher.TeacherCode, StringComparison.OrdinalIgnoreCase) &&
            s.Schedule.CourseCode.Equals(review.CourseCode, StringComparison.OrdinalIgnoreCase));

        bool hasAccess = joinedSchedule is not null;
        if (!hasAccess)
        {
            var enrollments = await store.GetEnrollmentsAsync();
            var courses = await store.GetCoursesAsync();
            var enrolled = enrollments.Any(e =>
                e.StudentNumber.Equals(student.StudentNumber, StringComparison.OrdinalIgnoreCase) &&
                e.CourseCode.Equals(review.CourseCode, StringComparison.OrdinalIgnoreCase));
            var courseTaughtByTeacher = courses.Any(c =>
                c.Code.Equals(review.CourseCode, StringComparison.OrdinalIgnoreCase) &&
                ((!string.IsNullOrWhiteSpace(c.TeacherCode) && c.TeacherCode.Equals(teacher.TeacherCode, StringComparison.OrdinalIgnoreCase)) ||
                 c.TeacherName.Equals(teacher.FullName, StringComparison.OrdinalIgnoreCase)));
            hasAccess = enrolled && courseTaughtByTeacher;
        }

        if (!hasAccess)
            return (false, "Bạn chỉ có thể đánh giá giáo viên của lớp/khóa học mà bạn đang tham gia.");

        review.StudentName = student.FullName;
        review.TeacherName = teacher.FullName;
        if (string.IsNullOrWhiteSpace(review.ClassName) && joinedSchedule is not null)
            review.ClassName = joinedSchedule.Schedule.ClassName;
        review.CreatedAt = DateTime.UtcNow;

        var all = await store.GetTeacherReviewsAsync();
        var existingIdx = all.FindIndex(r =>
            r.StudentNumber.Equals(review.StudentNumber, StringComparison.OrdinalIgnoreCase) &&
            r.TeacherCode.Equals(review.TeacherCode, StringComparison.OrdinalIgnoreCase) &&
            r.CourseCode.Equals(review.CourseCode, StringComparison.OrdinalIgnoreCase));

        if (existingIdx >= 0)
        {
            review.Id = all[existingIdx].Id;
            all[existingIdx] = review;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(review.Id)) review.Id = Guid.NewGuid().ToString("N");
            all.Add(review);
        }

        await store.SaveTeacherReviewsAsync(all);

        await notifications.CreateAsync(new Notification
        {
            Title = $"Đánh giá mới cho lớp {review.CourseCode}",
            Message = $"Sinh viên {student.FullName} vừa gửi đánh giá {review.Rating}/5 sao cho lớp {(string.IsNullOrWhiteSpace(review.ClassName) ? review.CourseCode : review.ClassName)}.",
            Category = "Review",
            TargetRole = "Teacher",
            TargetCode = teacher.TeacherCode,
            LinkUrl = "/Schedules/Teaching",
            CreatedBy = student.FullName
        });

        return (true, "");
    }
}
