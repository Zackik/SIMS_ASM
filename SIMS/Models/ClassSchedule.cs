namespace SIMS.Models;

public sealed class ClassSchedule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string ClassName { get; set; } = "";
    public string CourseCode { get; set; } = "";
    public string TeacherCode { get; set; } = "";
    public string TeacherName { get; set; } = "";
    public string DayOfWeek { get; set; } = "Monday";
    public string Session { get; set; } = "Morning (07:30 - 11:30)";
    public string Room { get; set; } = "";
    public List<string> StudentNumbers { get; set; } = new();
    public string Notes { get; set; } = "";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public static readonly string[] DaysOrder =
    {
        "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"
    };

    public static readonly string[] SessionOptions =
    {
        "Morning (07:30 - 11:30)",
        "Afternoon (13:00 - 17:00)",
        "Evening (18:00 - 21:00)"
    };
}
