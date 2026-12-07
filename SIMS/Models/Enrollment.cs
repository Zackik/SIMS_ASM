namespace SIMS.Models;

public sealed class Enrollment
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string StudentNumber { get; set; } = "";
    public string CourseCode { get; set; } = "";
    public DateTime EnrolledAt { get; set; } = DateTime.UtcNow;
}
