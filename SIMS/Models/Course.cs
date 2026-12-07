namespace SIMS.Models;

public sealed class Course
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string TeacherName { get; set; } = "";
    /// <summary>Teacher code – linked to Teacher.TeacherCode for detailed info.</summary>
    public string TeacherCode { get; set; } = "";
    /// <summary>What this course covers (mô tả môn học).</summary>
    public string Description { get; set; } = "";
    /// <summary>Number of credits.</summary>
    public int Credits { get; set; } = 3;
}
