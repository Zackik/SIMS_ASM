namespace SIMS.Models;

public sealed class StudentCoursesViewModel
{
    public Student Student { get; set; } = new();
    public string? Search { get; set; }
    public List<EnrolledCourseItem> EnrolledCourses { get; set; } = new();
    public List<Course> AvailableCourses { get; set; } = new();
}

public sealed class EnrolledCourseItem
{
    public Course Course { get; set; } = new();
    public DateTime EnrolledAt { get; set; }
    public int MarkCount { get; set; }
    public decimal? AverageScore { get; set; }
}

public sealed class StudentTranscriptViewModel
{
    public Student Student { get; set; } = new();
    public string? CourseCode { get; set; }
    public List<Course> EnrolledCourses { get; set; } = new();
    public List<TranscriptCourseGroup> CourseGroups { get; set; } = new();
    public int TotalCourses { get; set; }
    public int TotalAssessments { get; set; }
    public decimal? OverallAverage { get; set; }
    public string OverallGrade => OverallAverage switch
    {
        null => "Pending",
        >= 70m => "Distinction",
        >= 60m => "Merit",
        >= 40m => "Pass",
        _ => "Refer"
    };
}

public sealed class TranscriptCourseGroup
{
    public Course Course { get; set; } = new();
    public DateTime EnrolledAt { get; set; }
    public List<Mark> Marks { get; set; } = new();
    public decimal? CourseAverage => Marks.Count == 0 ? null : Math.Round(Marks.Average(m => m.Score), 1);
    public string CourseGrade => CourseAverage switch
    {
        null => "Pending",
        >= 70m => "Distinction",
        >= 60m => "Merit",
        >= 40m => "Pass",
        _ => "Refer"
    };
}

public sealed class MarkListItem
{
    public Mark Mark { get; set; } = new();
    public string StudentName { get; set; } = "";
    public string CourseName { get; set; } = "";
}

public sealed class ScheduleDetailItem
{
    public ClassSchedule Schedule { get; set; } = new();
    public string CourseName { get; set; } = "";
    public Teacher? Teacher { get; set; }
    public List<Student> Students { get; set; } = new();
    public bool IsAutoFromEnrollment { get; set; }
}

public sealed class ScheduleBoardViewModel
{
    public string? TeacherCode { get; set; }
    public string? StudentNumber { get; set; }
    public string? CourseCode { get; set; }
    public string? DayOfWeek { get; set; }
    public string? Session { get; set; }
    public List<Teacher> Teachers { get; set; } = new();
    public List<Student> Students { get; set; } = new();
    public List<Course> Courses { get; set; } = new();
    public List<ScheduleDetailItem> Items { get; set; } = new();
}

public sealed class StudentScheduleViewModel
{
    public Student Student { get; set; } = new();
    public List<ScheduleDetailItem> Items { get; set; } = new();
    public List<TeacherReview> MyReviews { get; set; } = new();
}

public sealed class TeacherScheduleViewModel
{
    public Teacher? Teacher { get; set; }
    public string DisplayName { get; set; } = "";
    public List<ScheduleDetailItem> Items { get; set; } = new();
    public List<TeacherReview> Reviews { get; set; } = new();
    public double AverageRating => Reviews.Count == 0 ? 0 : Math.Round(Reviews.Average(r => r.Rating), 1);
}

public sealed class TeacherRatingSummary
{
    public double AverageRating { get; set; }
    public int ReviewCount { get; set; }
}

public sealed class CourseStudentsViewModel
{
    public Course Course { get; set; } = new();
    public List<Student> EnrolledStudents { get; set; } = new();
    public List<Student> AvailableStudents { get; set; } = new();
    public Dictionary<string, DateTime> EnrolledAtMap { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

