namespace SIMS.Models;

public sealed class Student
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string StudentNumber { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Course { get; set; } = "";
    public DateTime EnrollmentDate { get; set; } = DateTime.Today;
    public bool IsActive { get; set; } = true;
}
