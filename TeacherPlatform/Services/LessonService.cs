using Microsoft.EntityFrameworkCore;
using TeacherPlatform.Data;

namespace TeacherPlatform.Services;

public record LessonRow(int Id, int Number, string? Title, DateOnly Date, int Recorded, int Present, int Homeworks);

/// <summary>Lessons of a group. Every lesson needs a name and a date (the date drives the statistics).</summary>
public class LessonService
{
    private readonly AppDbContext _db;
    public LessonService(AppDbContext db) => _db = db;

    public Task<List<LessonRow>> ListAsync(int teacherId, int classId) =>
        _db.Lessons.AsNoTracking()
            .Where(l => l.ClassGroupId == classId && l.ClassGroup.TeacherId == teacherId)
            .OrderByDescending(l => l.LessonDate).ThenByDescending(l => l.Number)
            .Select(l => new LessonRow(l.Id, l.Number, l.Title, l.LessonDate,
                l.Attendances.Count(),
                l.Attendances.Count(a => a.Status == AttendanceStatus.Present),
                l.Homeworks.Count()))
            .ToListAsync();

    public Task<Lesson?> GetOwnedAsync(int teacherId, int id) =>
        _db.Lessons.FirstOrDefaultAsync(l => l.Id == id && l.ClassGroup.TeacherId == teacherId);

    public async Task<Result> AddAsync(int teacherId, int classId, string? title, DateOnly? date)
    {
        var check = await ValidateAsync(teacherId, classId, title, date);
        if (!check.Ok) return check;

        var next = (await _db.Lessons.Where(l => l.ClassGroupId == classId)
                        .MaxAsync(l => (int?)l.Number) ?? 0) + 1;
        _db.Lessons.Add(new Lesson
        {
            ClassGroupId = classId, Number = next, Title = title!.Trim(), LessonDate = date!.Value
        });
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> UpdateAsync(int teacherId, int id, string? title, DateOnly? date)
    {
        var lesson = await GetOwnedAsync(teacherId, id);
        if (lesson == null) return Result.Fail("الدرس غير موجود.");

        var check = await ValidateAsync(teacherId, lesson.ClassGroupId, title, date);
        if (!check.Ok) return check;

        lesson.Title = title!.Trim();
        lesson.LessonDate = date!.Value;
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    /// <summary>Deletes the lesson and its attendance rows; the statistics are computed from the
    /// remaining lessons, so they update by themselves (FR-56).</summary>
    public async Task<(Result Result, int RemovedAttendance)> DeleteAsync(int teacherId, int id)
    {
        var lesson = await GetOwnedAsync(teacherId, id);
        if (lesson == null) return (Result.Fail("الدرس غير موجود."), 0);

        if (await _db.Homeworks.AnyAsync(h => h.LessonId == id))
            return (Result.Fail("لا يمكن حذف درس عليه واجبات. احذف الواجبات المرتبطة أو غيّر درسها أولاً."), 0);

        var removed = await _db.Attendances.CountAsync(a => a.LessonId == id);
        _db.Lessons.Remove(lesson);
        await _db.SaveChangesAsync();
        return (Result.Success(), removed);
    }

    private async Task<Result> ValidateAsync(int teacherId, int classId, string? title, DateOnly? date)
    {
        title = title?.Trim();
        if (string.IsNullOrEmpty(title)) return Result.Fail("اسم الدرس مطلوب.");
        if (title.Length > 120) return Result.Fail("اسم الدرس طويل جداً.");
        if (date is null) return Result.Fail("تاريخ الدرس مطلوب.");

        var year = await _db.Classes
            .Where(c => c.Id == classId && c.TeacherId == teacherId)
            .Select(c => c.AcademicYear).FirstOrDefaultAsync();
        if (year == null) return Result.Fail("المجموعة غير موجودة.");

        if (date < year.StartDate || date > year.EndDate)
            return Result.Fail("تاريخ الدرس يجب أن يقع داخل السنة الدراسية ("
                               + year.StartDate.ToString("yyyy-MM-dd") + " إلى " + year.EndDate.ToString("yyyy-MM-dd") + ").");
        return Result.Success();
    }
}
