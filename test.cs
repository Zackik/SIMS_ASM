// Before Refactoring: Tight coupling to CsvStore and mixed responsibilities
public sealed class StudentService(CsvStore store) : IStudentService
{
    public async Task<(bool Ok, string Error)> SaveAsync(Student student, string? initialPassword = null)
    {
        // 1. Validate and normalize student fields
        // 2. Read/write student records directly via concrete CsvStore
        var items = await store.GetStudentsAsync();
        await store.SaveStudentsAsync(items);
        // 3. Synchronize user credentials and hash passwords directly inside StudentService
    }
}


// After Refactoring: Segregated abstractions and Dependency Inversion
public interface IStudentRepository
{
    Task<List<Student>> GetAllAsync();
    Task SaveAllAsync(IEnumerable<Student> students);
    Task DeleteAsync(string id);
}

public interface IStudentAccountSynchronizer
{
    Task SynchronizeAsync(Student student, string previousStudentNumber,
        string previousEmail, string? initialPassword);
    Task DeleteAsync(Student student);
}

public sealed class StudentService(
    IStudentRepository repository,
    IStudentAccountSynchronizer accountSynchronizer) : IStudentService
{
    // Contains only validation, duplicate detection, search filtering, and orchestration
}


