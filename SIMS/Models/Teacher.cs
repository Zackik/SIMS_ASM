namespace SIMS.Models;

public sealed class Teacher
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string TeacherCode { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Department { get; set; } = "Computing";
    public bool IsActive { get; set; } = true;
}
