namespace SIMS.Models;

public sealed class AppUser
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Username { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Email { get; set; } = "";
    public string StudentNumber { get; set; } = "";
    public string TeacherCode { get; set; } = "";
    public string Role { get; set; } = "Student";
    public string PasswordHash { get; set; } = "";
    public bool IsActive { get; set; } = true;
}
