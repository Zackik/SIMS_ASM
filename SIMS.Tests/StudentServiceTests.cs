using SIMS.Models;
using SIMS.Services;
using Xunit;

namespace SIMS.Tests;

public sealed class StudentServiceTests
{
    [Fact]
    public async Task GetAllAsync_FiltersCaseInsensitivelyAndSortsByName()
    {
        var service = CreateService(
            Student("2", "STU002", "Zoe Tran", "zoe@example.com"),
            Student("1", "STU001", "An Nguyen", "an@example.com"));

        var results = await service.GetAllAsync("stu00");

        Assert.Equal(new[] { "An Nguyen", "Zoe Tran" }, results.Select(student => student.FullName));
    }

    [Fact]
    public async Task GetAllAsync_SearchMatchesEmail()
    {
        var service = CreateService(Student("1", "STU001", "An Nguyen", "an@example.com"));

        var results = await service.GetAllAsync("EXAMPLE.COM");

        Assert.Single(results);
        Assert.Equal("STU001", results[0].StudentNumber);
    }

    [Fact]
    public async Task GetByIdentityAsync_PrefersStudentNumberThenFallsBackToEmail()
    {
        var student = Student("1", "STU001", "An Nguyen", "an@example.com");
        var service = CreateService(student);

        Assert.Same(student, await service.GetByIdentityAsync("stu001", "other@example.com"));
        Assert.Same(student, await service.GetByIdentityAsync(null, "AN@example.com"));
        Assert.Null(await service.GetByIdentityAsync(null, "missing@example.com"));
    }

    [Theory]
    [InlineData("", "An Nguyen", "an@example.com", "Student number and full name are required.")]
    [InlineData("STU001", "", "an@example.com", "Student number and full name are required.")]
    [InlineData("STU001", "An Nguyen", "", "Enter a valid email address.")]
    [InlineData("STU001", "An Nguyen", "not-an-email", "Enter a valid email address.")]
    public async Task SaveAsync_RejectsInvalidStudentData(string number, string name, string email, string expectedError)
    {
        var repository = new FakeStudentRepository();
        var synchronizer = new FakeStudentAccountSynchronizer();
        var service = new StudentService(repository, synchronizer);

        var result = await service.SaveAsync(Student("", number, name, email));

        Assert.False(result.Ok);
        Assert.Equal(expectedError, result.Error);
        Assert.Empty(repository.Students);
        Assert.Empty(synchronizer.SynchronizedStudents);
    }

    [Fact]
    public async Task SaveAsync_RejectsDuplicateStudentNumberWithoutSaving()
    {
        var repository = new FakeStudentRepository(Student("existing", "STU001", "An Nguyen", "an@example.com"));
        var synchronizer = new FakeStudentAccountSynchronizer();
        var service = new StudentService(repository, synchronizer);

        var result = await service.SaveAsync(Student("", " stu001 ", "New Student", "new@example.com"));

        Assert.False(result.Ok);
        Assert.Equal("That student number already exists.", result.Error);
        Assert.Single(repository.Students);
        Assert.Empty(synchronizer.SynchronizedStudents);
    }

    [Fact]
    public async Task SaveAsync_RejectsDuplicateEmailWithoutSaving()
    {
        var repository = new FakeStudentRepository(Student("existing", "STU001", "An Nguyen", "an@example.com"));
        var synchronizer = new FakeStudentAccountSynchronizer();
        var service = new StudentService(repository, synchronizer);

        var result = await service.SaveAsync(Student("", "STU002", "New Student", " AN@example.com "));

        Assert.False(result.Ok);
        Assert.Equal("That email address is already registered to another student.", result.Error);
        Assert.Single(repository.Students);
        Assert.Empty(synchronizer.SynchronizedStudents);
    }

    [Fact]
    public async Task SaveAsync_CreatesAndNormalizesStudentThenSynchronizesAccount()
    {
        var repository = new FakeStudentRepository();
        var synchronizer = new FakeStudentAccountSynchronizer();
        var service = new StudentService(repository, synchronizer);
        var student = Student("", " stu009 ", "  Bao Nguyen ", " bao@example.com ", "  Computing ");

        var result = await service.SaveAsync(student, "Initial123!");

        Assert.True(result.Ok);
        Assert.Empty(result.Error);
        Assert.False(string.IsNullOrWhiteSpace(student.Id));
        Assert.Equal("STU009", student.StudentNumber);
        Assert.Equal("Bao Nguyen", student.FullName);
        Assert.Equal("bao@example.com", student.Email);
        Assert.Equal("Computing", student.Course);
        Assert.Same(student, Assert.Single(repository.Students));
        var synchronization = Assert.Single(synchronizer.SynchronizedStudents);
        Assert.Same(student, synchronization.Student);
        Assert.Equal("STU009", synchronization.PreviousStudentNumber);
        Assert.Equal("bao@example.com", synchronization.PreviousEmail);
        Assert.Equal("Initial123!", synchronization.InitialPassword);
    }

    [Fact]
    public async Task SaveAsync_UpdatesExistingStudentAndPassesPreviousIdentityToSynchronizer()
    {
        var existing = Student("id-1", "STU001", "An Nguyen", "an@example.com");
        var repository = new FakeStudentRepository(existing);
        var synchronizer = new FakeStudentAccountSynchronizer();
        var service = new StudentService(repository, synchronizer);
        var updated = Student("id-1", "STU010", "An Nguyen", "an.new@example.com");

        var result = await service.SaveAsync(updated);

        Assert.True(result.Ok);
        Assert.Single(repository.Students);
        Assert.Same(updated, repository.Students[0]);
        var synchronization = Assert.Single(synchronizer.SynchronizedStudents);
        Assert.Equal("STU001", synchronization.PreviousStudentNumber);
        Assert.Equal("an@example.com", synchronization.PreviousEmail);
    }

    [Fact]
    public async Task DeleteAsync_RemovesStudentAndSynchronizesAccountDeletion()
    {
        var student = Student("id-1", "STU001", "An Nguyen", "an@example.com");
        var repository = new FakeStudentRepository(student);
        var synchronizer = new FakeStudentAccountSynchronizer();
        var service = new StudentService(repository, synchronizer);

        await service.DeleteAsync("id-1");

        Assert.Empty(repository.Students);
        Assert.Same(student, Assert.Single(synchronizer.DeletedStudents));
    }

    private static StudentService CreateService(params Student[] students) =>
        new(new FakeStudentRepository(students), new FakeStudentAccountSynchronizer());

    private static Student Student(string id, string number, string name, string email, string course = "") => new()
    {
        Id = id,
        StudentNumber = number,
        FullName = name,
        Email = email,
        Course = course
    };

    private sealed class FakeStudentRepository(params Student[] students) : IStudentRepository
    {
        public List<Student> Students { get; private set; } = students.ToList();

        public Task<List<Student>> GetAllAsync() => Task.FromResult(Students.ToList());

        public Task SaveAllAsync(IEnumerable<Student> students)
        {
            Students = students.ToList();
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string id)
        {
            Students.RemoveAll(student => student.Id == id);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeStudentAccountSynchronizer : IStudentAccountSynchronizer
    {
        public List<(Student Student, string PreviousStudentNumber, string PreviousEmail, string? InitialPassword)> SynchronizedStudents { get; } = [];
        public List<Student> DeletedStudents { get; } = [];

        public Task SynchronizeAsync(Student student, string previousStudentNumber, string previousEmail, string? initialPassword)
        {
            SynchronizedStudents.Add((student, previousStudentNumber, previousEmail, initialPassword));
            return Task.CompletedTask;
        }

        public Task DeleteAsync(Student student)
        {
            DeletedStudents.Add(student);
            return Task.CompletedTask;
        }
    }
}


