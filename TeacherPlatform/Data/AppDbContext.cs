using Microsoft.EntityFrameworkCore;

namespace TeacherPlatform.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Teacher> Teachers => Set<Teacher>();
    public DbSet<AcademicYear> AcademicYears => Set<AcademicYear>();
    public DbSet<Level> Levels => Set<Level>();
    public DbSet<GradingCriteria> GradingCriteria => Set<GradingCriteria>();
    public DbSet<ClassGroup> Classes => Set<ClassGroup>();
    public DbSet<ScheduleSlot> ScheduleSlots => Set<ScheduleSlot>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<Enrollment> Enrollments => Set<Enrollment>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<Attendance> Attendances => Set<Attendance>();
    public DbSet<Homework> Homeworks => Set<Homework>();
    public DbSet<HomeworkSubmission> HomeworkSubmissions => Set<HomeworkSubmission>();
    public DbSet<Exam> Exams => Set<Exam>();
    public DbSet<ExamGrade> ExamGrades => Set<ExamGrade>();
    public DbSet<MonthlyFee> MonthlyFees => Set<MonthlyFee>();
    public DbSet<AssessmentPeriod> AssessmentPeriods => Set<AssessmentPeriod>();
    public DbSet<PerformanceSnapshot> PerformanceSnapshots => Set<PerformanceSnapshot>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Default: deleting a parent is blocked while children exist (RESTRICT).
        // Explicit Cascade rules below override this for lesson/homework/exam children only.
        foreach (var fk in b.Model.GetEntityTypes().SelectMany(t => t.GetForeignKeys()))
            fk.DeleteBehavior = DeleteBehavior.Restrict;

        // Accent/hamza-insensitive Arabic collation: keeps alphabetical order and search
        // the same on every SQL Server (local and hosting).
        const string Ar = "Arabic_CI_AI";

        b.Entity<Teacher>(e =>
        {
            e.HasIndex(x => x.Email).IsUnique();
            e.HasIndex(x => x.Username).IsUnique();
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Username).HasMaxLength(60);
            e.Property(x => x.PasswordHash).HasMaxLength(200);
            e.Property(x => x.RecoveryCodeHash).HasMaxLength(200);
        });

        b.Entity<AcademicYear>(e =>
        {
            e.Property(x => x.Label).HasMaxLength(20);
            e.HasIndex(x => x.Label).IsUnique();
        });

        b.Entity<Level>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(60).UseCollation(Ar);
            e.HasIndex(x => x.Name).IsUnique();
            e.HasOne(x => x.NextLevel).WithMany().HasForeignKey(x => x.NextLevelId);
        });

        b.Entity<GradingCriteria>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.AttendanceWeight).HasPrecision(5, 2);
            e.Property(x => x.HomeworkWeight).HasPrecision(5, 2);
            e.Property(x => x.ExamWeight).HasPrecision(5, 2);
            e.ToTable(t => t.HasCheckConstraint("CK_GradingCriteria_Weights",
                "[AttendanceWeight] > 0 AND [HomeworkWeight] > 0 AND [ExamWeight] > 0"));
        });

        b.Entity<ClassGroup>(e =>
        {
            e.ToTable("Classes");
            e.Property(x => x.Name).HasMaxLength(80).UseCollation(Ar);
            // Allows several classes (sections) in one level, but no duplicate names.
            e.HasIndex(x => new { x.LevelId, x.AcademicYearId, x.Name }).IsUnique();
        });

        b.Entity<ScheduleSlot>(e =>
        {
            e.Property(x => x.Day).HasConversion<string>().HasMaxLength(12);
            e.HasOne(x => x.ClassGroup).WithMany(c => c.ScheduleSlots)
                .HasForeignKey(x => x.ClassGroupId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Student>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(20);
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.FullName).HasMaxLength(120).UseCollation(Ar);
            e.HasIndex(x => x.FullName);
            e.Property(x => x.GuardianContact).HasMaxLength(40);
            e.HasQueryFilter(x => x.DeletedAt == null);   // soft delete
        });

        b.Entity<Enrollment>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            // One enrollment per student per academic year.
            e.HasIndex(x => new { x.StudentId, x.AcademicYearId }).IsUnique();
        });

        b.Entity<Lesson>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(120);
            e.HasIndex(x => new { x.ClassGroupId, x.Number }).IsUnique();
            e.HasOne(x => x.ClassGroup).WithMany(c => c.Lessons)
                .HasForeignKey(x => x.ClassGroupId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Attendance>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.HasIndex(x => new { x.LessonId, x.EnrollmentId }).IsUnique();
            // Deleting a lesson deletes its attendance rows (FR-56).
            e.HasOne(x => x.Lesson).WithMany(l => l.Attendances)
                .HasForeignKey(x => x.LessonId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Homework>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(120);
            e.Property(x => x.Description).HasMaxLength(500);
            // A lesson that still has homework cannot be deleted.
            e.HasOne(x => x.Lesson).WithMany(l => l.Homeworks)
                .HasForeignKey(x => x.LessonId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ClassGroup).WithMany(c => c.Homeworks)
                .HasForeignKey(x => x.ClassGroupId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<HomeworkSubmission>(e =>
        {
            e.HasIndex(x => new { x.HomeworkId, x.EnrollmentId }).IsUnique();
            e.HasOne(x => x.Homework).WithMany(h => h.Submissions)
                .HasForeignKey(x => x.HomeworkId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Exam>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.MaxGrade).HasPrecision(6, 2);
            e.ToTable(t => t.HasCheckConstraint("CK_Exam_MaxGrade", "[MaxGrade] > 0"));
            e.HasOne(x => x.ClassGroup).WithMany(c => c.Exams)
                .HasForeignKey(x => x.ClassGroupId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ExamGrade>(e =>
        {
            e.Property(x => x.Grade).HasPrecision(6, 2);
            e.ToTable(t => t.HasCheckConstraint("CK_ExamGrade_NotNegative", "[Grade] IS NULL OR [Grade] >= 0"));
            e.HasIndex(x => new { x.ExamId, x.EnrollmentId }).IsUnique();
            e.HasOne(x => x.Exam).WithMany(x => x.Grades)
                .HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<MonthlyFee>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(10);
            e.ToTable(t => t.HasCheckConstraint("CK_MonthlyFee_Month", "[Month] BETWEEN 1 AND 12"));
            e.HasIndex(x => new { x.EnrollmentId, x.Month }).IsUnique();
        });

        b.Entity<AssessmentPeriod>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(60);
        });

        b.Entity<PerformanceSnapshot>(e =>
        {
            e.Property(x => x.AttendancePct).HasPrecision(5, 2);
            e.Property(x => x.HomeworkPct).HasPrecision(5, 2);
            e.Property(x => x.ExamPct).HasPrecision(5, 2);
            e.Property(x => x.OverallGrade).HasPrecision(5, 2);
            e.Property(x => x.GrowthIndicator).HasPrecision(6, 2);
            e.HasIndex(x => new { x.EnrollmentId, x.AssessmentPeriodId }).IsUnique();
        });
    }
}
