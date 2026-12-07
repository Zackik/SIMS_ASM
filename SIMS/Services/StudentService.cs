using SIMS.Models;

namespace SIMS.Services;

/// <summary>Persistence boundary for student records and their student-owned references.</summary>
public interface IStudentRepository
{
    Task<List<Student>> GetAllAsync();
    Task SaveAllAsync(IEnumerable<Student> students);
    Task DeleteAsync(string id);
}

/// <summary>Owns synchronization between a student record and its login account.</summary>
public interface IStudentAccountSynchronizer
{
    Task SynchronizeAsync(Student student, string previousStudentNumber, string previousEmail, string? initialPassword);
    Task DeleteAsync(Student student);
}

public sealed class StudentService(
    IStudentRepository repository,
    IStudentAccountSynchronizer accountSynchronizer) : IStudentService
{
    public async Task<List<Student>> GetAllAsync(string? search = null)
    {
        var items = await repository.GetAllAsync();
        if (!string.IsNullOrWhiteSpace(search))
        {
            items = items.Where(student =>
                student.StudentNumber.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                student.FullName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                student.Email.Contains(search, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return items.OrderBy(student => student.FullName).ToList();
    }

    public async Task<Student?> GetAsync(string id) =>
        (await repository.GetAllAsync()).FirstOrDefault(student => student.Id == id);

    public async Task<Student?> GetByIdentityAsync(string? studentNumber, string? email)
    {
        var items = await repository.GetAllAsync();
        if (!string.IsNullOrWhiteSpace(studentNumber))
        {
            var byNumber = items.FirstOrDefault(student =>
                student.StudentNumber.Equals(studentNumber, StringComparison.OrdinalIgnoreCase));
            if (byNumber is not null) return byNumber;
        }

        return string.IsNullOrWhiteSpace(email)
            ? null
            : items.FirstOrDefault(student => student.Email.Equals(email, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<(bool Ok, string Error)> SaveAsync(Student student, string? initialPassword = null)
    {
        student.StudentNumber = (student.StudentNumber ?? "").Trim().ToUpperInvariant();
        student.FullName = (student.FullName ?? "").Trim();
        student.Email = (student.Email ?? "").Trim();
        student.Course = (student.Course ?? "").Trim();

        if (string.IsNullOrWhiteSpace(student.StudentNumber) || string.IsNullOrWhiteSpace(student.FullName))
            return (false, "Student number and full name are required.");
        if (string.IsNullOrWhiteSpace(student.Email) || !student.Email.Contains('@'))
            return (false, "Enter a valid email address.");

        var items = await repository.GetAllAsync();
        if (items.Any(existing => existing.StudentNumber.Equals(student.StudentNumber, StringComparison.OrdinalIgnoreCase)
            && existing.Id != student.Id))
            return (false, "That student number already exists.");
        if (items.Any(existing => existing.Email.Equals(student.Email, StringComparison.OrdinalIgnoreCase)
            && existing.Id != student.Id))
            return (false, "That email address is already registered to another student.");

        var existingStudent = string.IsNullOrWhiteSpace(student.Id)
            ? null
            : items.FirstOrDefault(existing => existing.Id == student.Id);
        var previousStudentNumber = existingStudent?.StudentNumber ?? student.StudentNumber;
        var previousEmail = existingStudent?.Email ?? student.Email;

        if (string.IsNullOrWhiteSpace(student.Id)) student.Id = Guid.NewGuid().ToString("N");
        if (existingStudent is null)
            items.Add(student);
        else
            items[items.FindIndex(existing => existing.Id == student.Id)] = student;

        await repository.SaveAllAsync(items);
        await accountSynchronizer.SynchronizeAsync(student, previousStudentNumber, previousEmail, initialPassword);
        return (true, "");
    }

    public async Task DeleteAsync(string id)
    {
        var target = await GetAsync(id);
        await repository.DeleteAsync(id);
        if (target is not null)
            await accountSynchronizer.DeleteAsync(target);
    }
}

/// <summary>CSV-backed implementation of the student persistence boundary.</summary>
public sealed class CsvStudentRepository(CsvStore store) : IStudentRepository
{
    public Task<List<Student>> GetAllAsync() => store.GetStudentsAsync();

    public Task SaveAllAsync(IEnumerable<Student> students) => store.SaveStudentsAsync(students);

    public async Task DeleteAsync(string id)
    {
        var students = await store.GetStudentsAsync();
        var target = students.FirstOrDefault(student => student.Id == id);
        students.RemoveAll(student => student.Id == id);
        await store.SaveStudentsAsync(students);

        if (target is null) return;

        var enrollments = await store.GetEnrollmentsAsync();
        if (enrollments.RemoveAll(enrollment => enrollment.StudentNumber.Equals(
            target.StudentNumber, StringComparison.OrdinalIgnoreCase)) > 0)
            await store.SaveEnrollmentsAsync(enrollments);

        var schedules = await store.GetSchedulesAsync();
        var schedulesChanged = false;
        foreach (var schedule in schedules)
        {
            if (schedule.StudentNumbers.RemoveAll(number => number.Equals(
                target.StudentNumber, StringComparison.OrdinalIgnoreCase)) > 0)
                schedulesChanged = true;
        }

        if (schedulesChanged)
            await store.SaveSchedulesAsync(schedules);
    }
}

/// <summary>CSV-backed account synchronization for student create, update and delete operations.</summary>
public sealed class CsvStudentAccountSynchronizer(CsvStore store) : IStudentAccountSynchronizer
{
    public async Task SynchronizeAsync(
        Student student,
        string previousStudentNumber,
        string previousEmail,
        string? initialPassword)
    {
        var users = await store.GetUsersAsync();
        var user = users.FirstOrDefault(candidate =>
            (!string.IsNullOrWhiteSpace(candidate.StudentNumber) && candidate.StudentNumber.Equals(previousStudentNumber, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(candidate.Email) && candidate.Email.Equals(previousEmail, StringComparison.OrdinalIgnoreCase)) ||
            candidate.Username.Equals(previousStudentNumber, StringComparison.OrdinalIgnoreCase));

        if (user is null)
        {
            var username = student.StudentNumber.ToLowerInvariant();
            if (users.Any(candidate => candidate.Username.Equals(username, StringComparison.OrdinalIgnoreCase)))
                username = student.Email.ToLowerInvariant();

            user = new AppUser
            {
                Username = username,
                DisplayName = student.FullName,
                Email = student.Email,
                StudentNumber = student.StudentNumber,
                Role = "Student",
                IsActive = student.IsActive
            };
            var password = string.IsNullOrWhiteSpace(initialPassword) ? "Student123!" : initialPassword;
            user.PasswordHash = store.HashPassword(user, password);
            users.Add(user);
        }
        else
        {
            user.DisplayName = student.FullName;
            user.Email = student.Email;
            user.StudentNumber = student.StudentNumber;
            user.IsActive = student.IsActive;
            if (!string.IsNullOrWhiteSpace(initialPassword))
                user.PasswordHash = store.HashPassword(user, initialPassword);
        }

        await store.SaveUsersAsync(users);
    }

    public async Task DeleteAsync(Student student)
    {
        var users = await store.GetUsersAsync();
        var removed = users.RemoveAll(user => user.Role == "Student" &&
            (user.StudentNumber.Equals(student.StudentNumber, StringComparison.OrdinalIgnoreCase) ||
             user.Email.Equals(student.Email, StringComparison.OrdinalIgnoreCase)));
        if (removed > 0)
            await store.SaveUsersAsync(users);
    }
}
