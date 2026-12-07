namespace SIMS.Models;

public sealed class TeacherReview
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string StudentNumber { get; set; } = "";
    public string StudentName { get; set; } = "";
    public string TeacherCode { get; set; } = "";
    public string TeacherName { get; set; } = "";
    public string CourseCode { get; set; } = "";
    public string ClassName { get; set; } = "";
    public int Rating { get; set; } = 5;
    public int TeachingQuality { get; set; } = 5;
    public int Supportiveness { get; set; } = 5;
    public string Comment { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
