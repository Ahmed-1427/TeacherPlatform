using Microsoft.EntityFrameworkCore;
using TeacherPlatform.Data;

namespace TeacherPlatform.Services;

public record HomeworkRow(int Id, string Title, DateOnly? Deadline, string? LessonLabel, DateOnly? LessonDate, int Recorded, int Submitted);
public record HwSheetRow(int EnrollmentId, string Name, bool Submitted);
public record HwSheet(int HomeworkId, int ClassId, string ClassName, string Title, DateOnly? Deadline, List<HwSheetRow> Rows);

/// <summary>
/// Homework belongs to a lesson (the lesson date is the homework date). It has no grades:
/// for each student it is only submitted or not.
/// </summary>
public class HomeworkService
{
    private readonly AppDbContext _db;
    public HomeworkService(AppDbContext db) => _db = db;

    public async Task<List<HomeworkRow>> ListAsync(int teacherId, int classId)
    {
        var rows = await _db.Homeworks.AsNoTracking()
            .Where(h => h.ClassGroupId == classId && h.ClassGroup.TeacherId == teacherId)
            .Select(h => new
            {
                h.Id, h.Title, h.Deadline,
                LessonNumber = (int?)h.Lesson!.Number,
                LessonTitle = h.Lesson!.Title,
                LessonDate = (DateOnly?)h.Lesson!.LessonDate,
                Recorded = h.Submissions.Count(),
                Submitted = h.Submissions.Count(s => s.Submitted)
            }).ToListAsync();

        // Newest lesson first; old homework without a lesson goes by its deadline.
        return rows
            .OrderByDescending(r => r.LessonDate ?? r.Deadline ?? DateOnly.MinValue).ThenByDescending(r => r.Id)
            .Select(r => new HomeworkRow(r.Id, r.Title, r.Deadline,
                r.LessonNumber == null ? null
                    : "الدرس " + r.LessonNumber + (string.IsNullOrWhiteSpace(r.LessonTitle) ? "" : " - " + r.LessonTitle),
                r.LessonDate, r.Recorded, r.Submitted))
            .ToList();
    }

    public Task<Homework?> GetOwnedAsync(int teacherId, int id) =>
        _db.Homeworks.FirstOrDefaultAsync(h => h.Id == id && h.ClassGroup.TeacherId == teacherId);

    public async Task<Result> AddAsync(int teacherId, int classId, int? lessonId, string? title, string? description, DateOnly? deadline)
    {
        var check = await ValidateAsync(teacherId, classId, lessonId, title, description, deadline);
        if (!check.Ok) return check;

        _db.Homeworks.Add(new Homework
        {
            ClassGroupId = classId, LessonId = lessonId, Title = title!.Trim(),
            Description = Clean(description), Deadline = deadline
        });
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> UpdateAsync(int teacherId, int id, int? lessonId, string? title, string? description, DateOnly? deadline)
    {
        var h = await GetOwnedAsync(teacherId, id);
        if (h == null) return Result.Fail("الواجب غير موجود.");
        var check = await ValidateAsync(teacherId, h.ClassGroupId, lessonId, title, description, deadline);
        if (!check.Ok) return check;

        h.LessonId = lessonId;
        h.Title = title!.Trim();
        h.Description = Clean(description);
        h.Deadline = deadline;
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<(Result Result, int Removed)> DeleteAsync(int teacherId, int id)
    {
        var h = await GetOwnedAsync(teacherId, id);
        if (h == null) return (Result.Fail("الواجب غير موجود."), 0);
        var removed = await _db.HomeworkSubmissions.CountAsync(s => s.HomeworkId == id);
        _db.Homeworks.Remove(h);          // its submission rows go with it
        await _db.SaveChangesAsync();
        return (Result.Success(), removed);
    }

    // ---------- Submission sheet ----------
    public async Task<HwSheet?> GetSheetAsync(int teacherId, int homeworkId)
    {
        var hw = await _db.Homeworks.AsNoTracking()
            .Where(h => h.Id == homeworkId && h.ClassGroup.TeacherId == teacherId)
            .Select(h => new { h.Id, h.ClassGroupId, ClassName = h.ClassGroup.Name, h.Title, h.Deadline,
                               LessonDate = (DateOnly?)h.Lesson!.LessonDate })
            .FirstOrDefaultAsync();
        if (hw == null) return null;

        var marks = await _db.HomeworkSubmissions.AsNoTracking()
            .Where(s => s.HomeworkId == homeworkId)
            .ToDictionaryAsync(s => s.EnrollmentId, s => s.Submitted);
        var recordedIds = marks.Keys.ToList();

        // Alphabetical: active students, plus anyone who already has a record on this homework.
        var onDate = hw.LessonDate ?? DateOnly.MaxValue;     // homework is dated by its lesson
        var students = await _db.Enrollments.AsNoTracking()
            .Where(e => e.ClassGroupId == hw.ClassGroupId
                        && e.Student.DeletedAt == null
                        && (recordedIds.Contains(e.Id)
                            || (e.Status == EnrollmentStatus.Active && e.JoinDate <= onDate)))
            .OrderBy(e => e.Student.FullName)
            .Select(e => new { e.Id, e.Student.FullName })
            .ToListAsync();

        var rows = students.Select(s => new HwSheetRow(s.Id, s.FullName,
            marks.TryGetValue(s.Id, out var v) && v)).ToList();
        return new HwSheet(hw.Id, hw.ClassGroupId, hw.ClassName, hw.Title, hw.Deadline, rows);
    }

    public async Task<Result> SaveSheetAsync(int teacherId, int homeworkId, int[]? submittedIds)
    {
        var sheet = await GetSheetAsync(teacherId, homeworkId);
        if (sheet == null) return Result.Fail("الواجب غير موجود.");
        if (sheet.Rows.Count == 0) return Result.Fail("لا يوجد طلبة في هذه المجموعة.");

        var chosen = (submittedIds ?? Array.Empty<int>()).ToHashSet();
        var existing = await _db.HomeworkSubmissions.Where(s => s.HomeworkId == homeworkId).ToListAsync();

        foreach (var row in sheet.Rows)      // ids that are not on the sheet are ignored
        {
            var value = chosen.Contains(row.EnrollmentId);
            var current = existing.FirstOrDefault(x => x.EnrollmentId == row.EnrollmentId);
            if (current == null)
                _db.HomeworkSubmissions.Add(new HomeworkSubmission
                    { HomeworkId = homeworkId, EnrollmentId = row.EnrollmentId, Submitted = value });
            else
                current.Submitted = value;
        }
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    // ---------- Helpers ----------
    private async Task<Result> ValidateAsync(int teacherId, int classId, int? lessonId, string? title, string? description, DateOnly? deadline)
    {
        if (string.IsNullOrWhiteSpace(title)) return Result.Fail("عنوان الواجب مطلوب.");
        if (title.Trim().Length > 120) return Result.Fail("عنوان الواجب طويل جداً.");
        if (description != null && description.Trim().Length > 500) return Result.Fail("الوصف طويل جداً.");

        var year = await YearGuard.CheckDateAsync(_db, teacherId, classId, deadline);
        if (!year.Ok) return year;

        if (lessonId is null) return Result.Fail("اختر الدرس الذي أُعطي فيه الواجب.");
        var lesson = await _db.Lessons
            .Where(l => l.Id == lessonId && l.ClassGroupId == classId && l.ClassGroup.TeacherId == teacherId)
            .Select(l => new { l.LessonDate }).FirstOrDefaultAsync();
        if (lesson == null) return Result.Fail("اختر درساً صحيحاً من دروس هذه المجموعة.");

        if (deadline is DateOnly d && d < lesson.LessonDate)
            return Result.Fail("الموعد النهائي يجب أن يكون يوم الدرس أو بعده.");
        return Result.Success();
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
