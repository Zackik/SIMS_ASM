namespace SIMS.Models;

// ─── view models for the Finance / Tuition module ───────────────────────────

/// <summary>Per-student payment summary for one course fee.</summary>
public sealed class StudentFeeStatus
{
    public Student Student { get; set; } = new();
    public CourseFee Fee { get; set; } = new();
    public List<TuitionPayment> Payments { get; set; } = new();
    public decimal TotalPaid => Payments.Sum(p => p.AmountPaid);
    public decimal Remaining => Math.Max(0, Fee.Amount - TotalPaid);
    public bool IsFullyPaid => TotalPaid >= Fee.Amount;
    public string StatusLabel => IsFullyPaid ? "Đã thanh toán" : TotalPaid > 0 ? "Thanh toán một phần" : "Chưa thanh toán";
    public string StatusClass => IsFullyPaid ? "success" : TotalPaid > 0 ? "warning" : "danger";
}

/// <summary>Admin dashboard: cash-flow for a single course (all students, all fees).</summary>
public sealed class CourseCashFlowViewModel
{
    public Course Course { get; set; } = new();
    public Teacher? Teacher { get; set; }
    public List<CourseFee> Fees { get; set; } = new();
    public List<StudentFeeStatus> Statuses { get; set; } = new();
    public List<TuitionPayment> AllPayments { get; set; } = new();
    public decimal TotalExpected => Fees.Where(f => f.IsActive).Sum(f => f.Amount)
                                   * Statuses.Select(s => s.Student.StudentNumber).Distinct().Count();
    public decimal TotalCollected => AllPayments.Sum(p => p.AmountPaid);
    public decimal TotalOutstanding => Math.Max(0, TotalExpected - TotalCollected);
}

/// <summary>Admin dashboard: cash-flow summary per teacher (sum across courses they teach).</summary>
public sealed class TeacherCashFlowItem
{
    public Teacher Teacher { get; set; } = new();
    public List<Course> Courses { get; set; } = new();
    public decimal TotalExpected { get; set; }
    public decimal TotalCollected { get; set; }
    public decimal TotalOutstanding => Math.Max(0, TotalExpected - TotalCollected);
    public int StudentCount { get; set; }
}

/// <summary>Admin global finance overview.</summary>
public sealed class FinanceOverviewViewModel
{
    public List<CourseCashFlowViewModel> CourseCashFlows { get; set; } = new();
    public List<TeacherCashFlowItem> TeacherCashFlows { get; set; } = new();
    public decimal GrandTotalExpected => CourseCashFlows.Sum(c => c.TotalExpected);
    public decimal GrandTotalCollected => CourseCashFlows.Sum(c => c.TotalCollected);
    public decimal GrandTotalOutstanding => CourseCashFlows.Sum(c => c.TotalOutstanding);
    public List<TuitionPayment> RecentPayments { get; set; } = new();
}

/// <summary>Student portal: tuition status for all enrolled courses.</summary>
public sealed class StudentTuitionViewModel
{
    public Student Student { get; set; } = new();
    public List<StudentCourseTuition> CourseItems { get; set; } = new();
    public decimal TotalExpected => CourseItems.Sum(c => c.TotalFeeAmount);
    public decimal TotalPaid => CourseItems.Sum(c => c.TotalPaid);
    public decimal TotalRemaining => CourseItems.Sum(c => c.TotalRemaining);
}

public sealed class StudentCourseTuition
{
    public Course Course { get; set; } = new();
    public List<CourseFee> Fees { get; set; } = new();
    public List<TuitionPayment> Payments { get; set; } = new();
    public bool HasActiveFees => Fees.Any(f => f.IsActive);
    public decimal TotalFeeAmount => Fees.Where(f => f.IsActive).Sum(f => f.Amount);
    public decimal TotalPaid => Payments.Sum(p => p.AmountPaid);
    public decimal TotalRemaining => Math.Max(0, TotalFeeAmount - TotalPaid);
    public bool IsFullyPaid => HasActiveFees && TotalPaid >= TotalFeeAmount;
}

/// <summary>Admin: pay form data.</summary>
public sealed class RecordPaymentViewModel
{
    public Student Student { get; set; } = new();
    public Course Course { get; set; } = new();
    public CourseFee Fee { get; set; } = new();
    public decimal AlreadyPaid { get; set; }
    public decimal Remaining { get; set; }
    // form fields
    public string StudentNumber { get; set; } = "";
    public string CourseFeeId { get; set; } = "";
    public decimal AmountPaid { get; set; }
    public string Method { get; set; } = "Cash";
    public string Note { get; set; } = "";
}
