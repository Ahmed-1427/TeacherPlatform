namespace TeacherPlatform.Data;

// ---------- Enums (stored as readable text in the database) ----------
public enum AttendanceStatus { Present, Absent }
public enum FeeStatus { Paid, Unpaid }
public enum EnrollmentStatus { Active, Promoted, Graduated, Withdrawn }

// ---------- Account ----------
public class Teacher
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Email { get; set; } = "";
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string RecoveryCodeHash { get; set; } = "";
    public int FailedLoginCount { get; set; }
    public int FailedRecoveryCount { get; set; }
    public DateTime? LockedUntil { get; set; }

    public ICollection<ClassGroup> Classes { get; set; } = new List<ClassGroup>();
}

// ---------- Setup data ----------
public class AcademicYear
{
    public int Id { get; set; }
    public string Label { get; set; } = "";          // e.g. 2026/2027
    public DateOnly StartDate { get; set; }          // August
    public DateOnly EndDate { get; set; }            // May
    public bool IsCurrent { get; set; }
}

public class Level
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int? NextLevelId { get; set; }            // null = last level (graduation)
    public Level? NextLevel { get; set; }
}

public class GradingCriteria
{
    public int Id { get; set; }
    public int TeacherId { get; set; }
    public Teacher Teacher { get; set; } = null!;
    public string Name { get; set; } = "";
    // Ratios, not percentages: 1/1/1 means equal weights.
    public decimal AttendanceWeight { get; set; } = 1;
    public decimal HomeworkWeight { get; set; } = 1;
    public decimal ExamWeight { get; set; } = 1;
}

public class ClassGroup
{
    public int Id { get; set; }
    public int TeacherId { get; set; }
    public Teacher Teacher { get; set; } = null!;
    public int LevelId { get; set; }
    public Level Level { get; set; } = null!;
    public int AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;
    public int? GradingCriteriaId { get; set; }
    public GradingCriteria? GradingCriteria { get; set; }
    public string Name { get; set; } = "";

    public ICollection<ScheduleSlot> ScheduleSlots { get; set; } = new List<ScheduleSlot>();
    public ICollection<Lesson> Lessons { get; set; } = new List<Lesson>();
    public ICollection<Homework> Homeworks { get; set; } = new List<Homework>();
    public ICollection<Exam> Exams { get; set; } = new List<Exam>();
    public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();
}

public class ScheduleSlot
{
    public int Id { get; set; }
    public int ClassGroupId { get; set; }
    public ClassGroup ClassGroup { get; set; } = null!;
    public DayOfWeek Day { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
}

// ---------- Students ----------
public class Student
{
    public int Id { get; set; }
    public string Code { get; set; } = "";           // generated, unique (e.g. S-1001)
    public string FullName { get; set; } = "";
    public string? GuardianContact { get; set; }
    public DateTime? DeletedAt { get; set; }         // soft delete

    public ICollection<Enrollment> Enrollments { get; set; } = new List<Enrollment>();
}

// A student's place in a class for one academic year. Promotion creates a new
// Enrollment and keeps the old one, so previous-level records are preserved.
public class Enrollment
{
    public int Id { get; set; }
    public int StudentId { get; set; }
    public Student Student { get; set; } = null!;
    public int ClassGroupId { get; set; }
    public ClassGroup ClassGroup { get; set; } = null!;
    public int AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;
    public EnrollmentStatus Status { get; set; } = EnrollmentStatus.Active;
    // When the student joined this group. Default = start of the academic year. Lessons, homework,
    // exams and fees dated before it are not asked about for this student.
    public DateOnly JoinDate { get; set; }
}

// ---------- Lessons and attendance ----------
public class Lesson
{
    public int Id { get; set; }
    public int ClassGroupId { get; set; }
    public ClassGroup ClassGroup { get; set; } = null!;
    public int Number { get; set; }                  // "Lesson N" inside the class
    public string? Title { get; set; }
    public DateOnly LessonDate { get; set; }

    public ICollection<Attendance> Attendances { get; set; } = new List<Attendance>();
    public ICollection<Homework> Homeworks { get; set; } = new List<Homework>();
}

public class Attendance
{
    public int Id { get; set; }
    public int LessonId { get; set; }
    public Lesson Lesson { get; set; } = null!;
    public int EnrollmentId { get; set; }
    public Enrollment Enrollment { get; set; } = null!;
    public AttendanceStatus Status { get; set; }
}

// ---------- Homework (submitted or not, no grades) ----------
public class Homework
{
    public int Id { get; set; }
    public int ClassGroupId { get; set; }
    public ClassGroup ClassGroup { get; set; } = null!;
    public int? LessonId { get; set; }               // the lesson it was given in (required by the app)
    public Lesson? Lesson { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public DateOnly? Deadline { get; set; }

    public ICollection<HomeworkSubmission> Submissions { get; set; } = new List<HomeworkSubmission>();
}

public class HomeworkSubmission
{
    public int Id { get; set; }
    public int HomeworkId { get; set; }
    public Homework Homework { get; set; } = null!;
    public int EnrollmentId { get; set; }
    public Enrollment Enrollment { get; set; } = null!;
    public bool Submitted { get; set; }
}

// ---------- Exams ----------
public class Exam
{
    public int Id { get; set; }
    public int ClassGroupId { get; set; }
    public ClassGroup ClassGroup { get; set; } = null!;
    public string Name { get; set; } = "";
    public decimal MaxGrade { get; set; }
    public DateOnly? ExamDate { get; set; }

    public ICollection<ExamGrade> Grades { get; set; } = new List<ExamGrade>();
}

public class ExamGrade
{
    public int Id { get; set; }
    public int ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    public int EnrollmentId { get; set; }
    public Enrollment Enrollment { get; set; } = null!;
    public decimal? Grade { get; set; }              // validated 0..MaxGrade in the service layer
}

// ---------- Fees (Aug..May, status only, no online payment) ----------
public class MonthlyFee
{
    public int Id { get; set; }
    public int EnrollmentId { get; set; }
    public Enrollment Enrollment { get; set; } = null!;
    public int Month { get; set; }                   // calendar month 1..12
    public FeeStatus Status { get; set; }
}

// ---------- Growth tracking ----------
public class AssessmentPeriod
{
    public int Id { get; set; }
    public int AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;
    public string Name { get; set; } = "";
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
}

public class PerformanceSnapshot
{
    public int Id { get; set; }
    public int EnrollmentId { get; set; }
    public Enrollment Enrollment { get; set; } = null!;
    public int AssessmentPeriodId { get; set; }
    public AssessmentPeriod AssessmentPeriod { get; set; } = null!;
    public decimal? AttendancePct { get; set; }
    public decimal? HomeworkPct { get; set; }
    public decimal? ExamPct { get; set; }
    public decimal? OverallGrade { get; set; }
    public decimal? GrowthIndicator { get; set; }
    public DateTime ComputedAt { get; set; }
}
