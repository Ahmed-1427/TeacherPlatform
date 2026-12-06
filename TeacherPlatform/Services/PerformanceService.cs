using Microsoft.EntityFrameworkCore;
using TeacherPlatform.Data;

namespace TeacherPlatform.Services;

public record PerfRow(int EnrollmentId, int StudentId, string Code, string Name, EnrollmentStatus Status,
    decimal? Attendance, int Present, int AttTotal,
    decimal? Homework, int Submitted, int HwTotal,
    decimal? Exam, int ExamCount,
    decimal? Overall);
public record RankedRow(PerfRow Row, int? Rank);
public record AbsentLesson(int Number, string? Title, DateOnly Date);

/// <summary>
/// Performance of a student = the average of the parts that have data:
/// attendance %, homework submission %, exam %. A part with no data is skipped (not counted as zero).
/// Everything is computed from lesson dates and exam dates, for the whole year or for one period.
/// </summary>
public class PerformanceService
{
    private readonly AppDbContext _db;
    public PerformanceService(AppDbContext db) => _db = db;

    public async Task<List<PerfRow>> ComputeAsync(int teacherId, int classId, DateOnly? from, DateOnly? to, int? onlyEnrollmentId = null)
    {
        var enrollQuery = _db.Enrollments.AsNoTracking()
            .Where(e => e.ClassGroupId == classId && e.ClassGroup.TeacherId == teacherId
                        && e.Status != EnrollmentStatus.Withdrawn && e.Student.DeletedAt == null);
        if (onlyEnrollmentId != null) enrollQuery = enrollQuery.Where(e => e.Id == onlyEnrollmentId);

        var enrolls = await enrollQuery.OrderBy(e => e.Student.FullName)
            .Select(e => new { e.Id, e.StudentId, e.Student.Code, e.Student.FullName, e.Status })
            .ToListAsync();
        var ids = enrolls.Select(e => e.Id).ToList();
        var hasRange = from != null || to != null;
        var f = from ?? DateOnly.MinValue;
        var t = to ?? DateOnly.MaxValue;

        // Attendance (by lesson date)
        var att = await _db.Attendances.AsNoTracking()
            .Where(a => ids.Contains(a.EnrollmentId) && a.Lesson.LessonDate >= f && a.Lesson.LessonDate <= t)
            .Select(a => new { a.EnrollmentId, a.Status }).ToListAsync();
        var attBy = att.GroupBy(a => a.EnrollmentId).ToDictionary(g => g.Key, g => g.Select(x => x.Status).ToList());

        // Homework (by the date of its lesson)
        var hwQuery = _db.HomeworkSubmissions.AsNoTracking().Where(s => ids.Contains(s.EnrollmentId));
        if (hasRange)
            hwQuery = hwQuery.Where(s => s.Homework.Lesson != null
                                         && s.Homework.Lesson.LessonDate >= f && s.Homework.Lesson.LessonDate <= t);
        var hw = await hwQuery.Select(s => new { s.EnrollmentId, s.Submitted }).ToListAsync();
        var hwBy = hw.GroupBy(h => h.EnrollmentId).ToDictionary(g => g.Key, g => g.Select(x => x.Submitted).ToList());

        // Exams (by exam date)
        var exQuery = _db.ExamGrades.AsNoTracking().Where(g => ids.Contains(g.EnrollmentId) && g.Grade != null);
        if (hasRange)
            exQuery = exQuery.Where(g => g.Exam.ExamDate != null && g.Exam.ExamDate >= f && g.Exam.ExamDate <= t);
        var ex = await exQuery.Select(g => new { g.EnrollmentId, g.Grade, g.Exam.MaxGrade }).ToListAsync();
        var exBy = ex.GroupBy(x => x.EnrollmentId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Grade!.Value / x.MaxGrade * 100m).ToList());

        return enrolls.Select(e =>
        {
            attBy.TryGetValue(e.Id, out var aList); aList ??= new List<AttendanceStatus>();
            hwBy.TryGetValue(e.Id, out var hList); hList ??= new List<bool>();
            exBy.TryGetValue(e.Id, out var xList); xList ??= new List<decimal>();

            var present = aList.Count(s => s == AttendanceStatus.Present);
            var submitted = hList.Count(s => s);
            decimal? attPct = aList.Count > 0 ? Math.Round(present * 100m / aList.Count, 1) : null;
            decimal? hwPct = hList.Count > 0 ? Math.Round(submitted * 100m / hList.Count, 1) : null;
            decimal? exPct = xList.Count > 0 ? Math.Round(xList.Average(), 1) : null;

            var parts = new List<decimal>();
            if (attPct != null) parts.Add(attPct.Value);
            if (hwPct != null) parts.Add(hwPct.Value);
            if (exPct != null) parts.Add(exPct.Value);
            decimal? overall = parts.Count > 0 ? Math.Round(parts.Average(), 1) : null;

            return new PerfRow(e.Id, e.StudentId, e.Code, e.FullName, e.Status,
                attPct, present, aList.Count, hwPct, submitted, hList.Count, exPct, xList.Count, overall);
        }).ToList();
    }

    /// <summary>Ranks by overall grade. Equal grades share the same rank. Students with no data are not ranked.</summary>
    public static List<RankedRow> Rank(List<PerfRow> rows)
    {
        var withGrade = rows.Where(r => r.Overall != null).ToList();
        var ranked = withGrade
            .Select(r => new RankedRow(r, 1 + withGrade.Count(o => o.Overall > r.Overall)))
            .OrderBy(r => r.Rank).ToList();                       // stable: keeps the alphabetical order inside a rank
        var rest = rows.Where(r => r.Overall == null).Select(r => new RankedRow(r, null));
        return ranked.Concat(rest).ToList();
    }

    public Task<List<AbsentLesson>> AbsentLessonsAsync(int teacherId, int enrollmentId, DateOnly? from, DateOnly? to)
    {
        var f = from ?? DateOnly.MinValue;
        var t = to ?? DateOnly.MaxValue;
        return _db.Attendances.AsNoTracking()
            .Where(a => a.EnrollmentId == enrollmentId && a.Status == AttendanceStatus.Absent
                        && a.Enrollment.ClassGroup.TeacherId == teacherId
                        && a.Lesson.LessonDate >= f && a.Lesson.LessonDate <= t)
            .OrderBy(a => a.Lesson.LessonDate).ThenBy(a => a.Lesson.Number)
            .Select(a => new AbsentLesson(a.Lesson.Number, a.Lesson.Title, a.Lesson.LessonDate))
            .ToListAsync();
    }
}
