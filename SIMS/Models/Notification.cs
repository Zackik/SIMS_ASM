namespace SIMS.Models;

public sealed class Notification
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public string Category { get; set; } = "System"; // Schedule | Grade | Enrollment | Tuition | Review | System
    public string TargetRole { get; set; } = "All";  // All | Student | Teacher | Administrator
    public string TargetCode { get; set; } = "";     // StudentNumber or TeacherCode when targeted
    public string LinkUrl { get; set; } = "";
    public string CreatedBy { get; set; } = "System";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<string> ReadByUsers { get; set; } = new();

    public bool IsReadBy(string? userKey) =>
        !string.IsNullOrWhiteSpace(userKey) &&
        ReadByUsers.Contains(userKey, StringComparer.OrdinalIgnoreCase);
}
