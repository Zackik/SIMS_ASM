namespace SIMS.Models;

public sealed class Mark
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string StudentNumber { get; set; } = "";
    public string CourseCode { get; set; } = "";
    public string Assessment { get; set; } = "";
    public decimal Score { get; set; }
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public string BtecGrade => Score switch
    {
        >= 70m => "Distinction",
        >= 60m => "Merit",
        >= 40m => "Pass",
        _ => "Refer"
    };
}
