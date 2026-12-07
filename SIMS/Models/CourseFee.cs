namespace SIMS.Models;

/// <summary>Tuition fee configuration attached to a course.</summary>
public sealed class CourseFee
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string CourseCode { get; set; } = "";
    /// <summary>Total amount a student must pay (VND).</summary>
    public decimal Amount { get; set; } = 0;
    /// <summary>Human-readable label, e.g. "Học phí HK1 2026"</summary>
    public string Label { get; set; } = "";
    public string Description { get; set; } = "";
    public DateTime DueDate { get; set; } = DateTime.Today.AddDays(30);
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
