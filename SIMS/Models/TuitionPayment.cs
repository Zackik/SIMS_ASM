namespace SIMS.Models;

/// <summary>A single tuition payment made by a student for a specific course fee.</summary>
public sealed class TuitionPayment
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string StudentNumber { get; set; } = "";
    public string CourseCode { get; set; } = "";
    public string CourseFeeId { get; set; } = "";
    /// <summary>Amount actually paid in this transaction (VND).</summary>
    public decimal AmountPaid { get; set; } = 0;
    /// <summary>Method: Cash | Transfer | Other</summary>
    public string Method { get; set; } = "Cash";
    public string Note { get; set; } = "";
    /// <summary>Who recorded the payment: admin username or "student" for self-service.</summary>
    public string RecordedBy { get; set; } = "";
    public DateTime PaidAt { get; set; } = DateTime.UtcNow;
}
