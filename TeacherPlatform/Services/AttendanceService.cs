using Microsoft.EntityFrameworkCore;
using TeacherPlatform.Data;

namespace TeacherPlatform.Services;

public record SheetRow(int EnrollmentId, string Name, string? Status);
public record Sheet(int LessonId, int ClassId, string ClassName, int Number, string? Title, DateOnly Date, List<SheetRow> Rows);

/// <summary>Attendance sheet of one lesson: every student is Present or Absent (FR-17, FR-18).</summary>
public class AttendanceService
{
    private readonly AppDbContext _db;
    public AttendanceService(AppDbContext db) => _db = db;

    public async Task<Sheet?> GetSheetAsync(int teacherId, int lessonId)
    {
        var lesson = await _db.Lessons.AsNoTracking()
            .Where(l => l.Id == lessonId && l.ClassGroup.TeacherId == teacherId)
            .Select(l => new { l.Id, l.ClassGroupId, ClassName = l.ClassGroup.Name, l.Number, l.Title, l.LessonDate })
            .FirstOrDefaultAsync();
        if (lesson == null) return null;

        var marked = await _db.Attendances.AsNoTracking()
            .Where(a => a.LessonId == lessonId)
            .ToDictionaryAsync(a => a.EnrollmentId, a => a.Status);
        var markedIds = marked.Keys.ToList();

        // Alphabetical. Shows the students who are active in the group now, plus anyone who already
        // has a mark on THIS lesson (so a promoted student's old attendance is never hidden),
        // but a promoted student with no mark here is not asked for a new one.
        var students = await _db.Enrollments.AsNoTracking()
            .Where(e => e.ClassGroupId == lesson.ClassGroupId
                        && e.Student.DeletedAt == null
                        && (markedIds.Contains(e.Id)
                            || (e.Status == EnrollmentStatus.Active && e.JoinDate <= lesson.LessonDate)))
            .OrderBy(e => e.Student.FullName)
            .Select(e => new { e.Id, e.Student.FullName })
            .ToListAsync();

        var rows = students.Select(s => new SheetRow(
            s.Id, s.FullName, marked.TryGetValue(s.Id, out var st) ? st.ToString() : null)).ToList();

        return new Sheet(lesson.Id, lesson.ClassGroupId, lesson.ClassName, lesson.Number,
            lesson.Title, lesson.LessonDate, rows);
    }

    /// <summary>Saves the whole sheet. Every student must be marked first (UC-10 alternative flow).</summary>
    public async Task<Result> SaveAsync(int teacherId, int lessonId, IDictionary<int, string>? status)
    {
        var sheet = await GetSheetAsync(teacherId, lessonId);
        if (sheet == null) return Result.Fail("الدرس غير موجود.");
        if (sheet.Rows.Count == 0) return Result.Fail("لا يوجد طلبة في هذه المجموعة.");

        var chosen = new Dictionary<int, AttendanceStatus>();
        foreach (var row in sheet.Rows)
        {
            if (status == null || !status.TryGetValue(row.EnrollmentId, out var text)
                || !Enum.TryParse<AttendanceStatus>(text, out var parsed) || !Enum.IsDefined(parsed))
                return Result.Fail("علّم كل الطلبة (حاضر أو غائب) قبل الحفظ.");
            chosen[row.EnrollmentId] = parsed;
        }

        var existing = await _db.Attendances.Where(a => a.LessonId == lessonId).ToListAsync();
        foreach (var (enrollmentId, st) in chosen)
        {
            var current = existing.FirstOrDefault(a => a.EnrollmentId == enrollmentId);
            if (current == null)
                _db.Attendances.Add(new Attendance { LessonId = lessonId, EnrollmentId = enrollmentId, Status = st });
            else
                current.Status = st;
        }
        await _db.SaveChangesAsync();
        return Result.Success();
    }
}
