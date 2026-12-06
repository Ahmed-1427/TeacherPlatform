using Microsoft.EntityFrameworkCore;
using TeacherPlatform.Data;

namespace TeacherPlatform.Services;

public record ClassCard(int Id, string Name, string Level, int Students, int Promoted, int Graduated, int Lessons);
public record ClassCounts(int Total, int Promoted, int Graduated);

/// <summary>Classes and their weekly schedule. Every method takes the teacher id so a
/// teacher can only ever touch their own classes.</summary>
public class ClassService
{
    private readonly AppDbContext _db;
    public ClassService(AppDbContext db) => _db = db;

    public Task<List<ClassCard>> ListAsync(int teacherId, int yearId) =>
        _db.Classes.AsNoTracking()
            .Where(c => c.TeacherId == teacherId && c.AcademicYearId == yearId)
            .OrderBy(c => c.Name)
            .Select(c => new ClassCard(
                c.Id, c.Name, c.Level.Name,
                c.Enrollments.Count(e => e.Status != EnrollmentStatus.Withdrawn && e.Student.DeletedAt == null),
                c.Enrollments.Count(e => e.Status == EnrollmentStatus.Promoted && e.Student.DeletedAt == null),
                c.Enrollments.Count(e => e.Status == EnrollmentStatus.Graduated && e.Student.DeletedAt == null),
                c.Lessons.Count()))
            .ToListAsync();

    public Task<ClassGroup?> GetOwnedAsync(int teacherId, int id) =>
        _db.Classes
            .Include(c => c.Level)
            .Include(c => c.AcademicYear)
            .Include(c => c.ScheduleSlots)
            .FirstOrDefaultAsync(c => c.Id == id && c.TeacherId == teacherId);

    public Task<int> ActiveStudentCountAsync(int classId) =>
        _db.Enrollments.CountAsync(e => e.ClassGroupId == classId
            && e.Status == EnrollmentStatus.Active && e.Student.DeletedAt == null);

    /// <summary>Everyone who was in the group (deleted students are not counted), and how many moved on.</summary>
    public async Task<ClassCounts> CountsAsync(int classId)
    {
        var statuses = await _db.Enrollments
            .Where(e => e.ClassGroupId == classId && e.Status != EnrollmentStatus.Withdrawn && e.Student.DeletedAt == null)
            .Select(e => e.Status).ToListAsync();
        return new ClassCounts(statuses.Count,
            statuses.Count(x => x == EnrollmentStatus.Promoted),
            statuses.Count(x => x == EnrollmentStatus.Graduated));
    }

    // Students you deleted do not count: they are gone from your point of view.
    public Task<bool> HasEnrollmentsAsync(int classId) =>
        _db.Enrollments.AnyAsync(e => e.ClassGroupId == classId && e.Student.DeletedAt == null);

    public async Task<(Result Result, int Id)> CreateAsync(int teacherId, string name, int levelId, int yearId)
    {
        var check = await ValidateAsync(name, levelId, yearId, excludeId: null);
        if (!check.Ok) return (check, 0);

        var c = new ClassGroup { TeacherId = teacherId, Name = name.Trim(), LevelId = levelId, AcademicYearId = yearId };
        _db.Classes.Add(c);
        await _db.SaveChangesAsync();
        return (Result.Success(), c.Id);
    }

    public async Task<Result> UpdateAsync(int teacherId, int id, string name, int levelId)
    {
        var c = await _db.Classes.FirstOrDefaultAsync(x => x.Id == id && x.TeacherId == teacherId);
        if (c == null) return Result.Fail("المجموعة غير موجودة.");

        // Changing the level of a class that already has students would break promotion history.
        if (c.LevelId != levelId && await HasEnrollmentsAsync(id))
            return Result.Fail("لا يمكن تغيير المستوى لمجموعة بها طلبة.");

        var check = await ValidateAsync(name, levelId, c.AcademicYearId, excludeId: id);
        if (!check.Ok) return check;

        c.Name = name.Trim();
        c.LevelId = levelId;
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteAsync(int teacherId, int id)
    {
        var c = await _db.Classes.FirstOrDefaultAsync(x => x.Id == id && x.TeacherId == teacherId);
        if (c == null) return Result.Fail("المجموعة غير موجودة.");
        if (await HasEnrollmentsAsync(id))
            return Result.Fail("لا يمكن حذف مجموعة بها طلبة. انقل الطلبة أو احذفهم أولاً.");

        // Only records of students you already deleted can remain: remove them, then the group.
        var leftover = await _db.Enrollments.Where(e => e.ClassGroupId == id).Select(e => e.Id).ToListAsync();
        await using var tx = await _db.Database.BeginTransactionAsync();
        if (leftover.Count > 0)
        {
            await _db.Attendances.Where(a => leftover.Contains(a.EnrollmentId)).ExecuteDeleteAsync();
            await _db.HomeworkSubmissions.Where(h => leftover.Contains(h.EnrollmentId)).ExecuteDeleteAsync();
            await _db.ExamGrades.Where(g => leftover.Contains(g.EnrollmentId)).ExecuteDeleteAsync();
            await _db.MonthlyFees.Where(f => leftover.Contains(f.EnrollmentId)).ExecuteDeleteAsync();
            await _db.PerformanceSnapshots.Where(p => leftover.Contains(p.EnrollmentId)).ExecuteDeleteAsync();
            await _db.Enrollments.Where(e => leftover.Contains(e.Id)).ExecuteDeleteAsync();
        }
        _db.Classes.Remove(c);      // schedule slots and lessons are removed with it
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return Result.Success();
    }

    // ---------- Weekly schedule ----------
    public async Task<Result> AddSlotAsync(int teacherId, int classId, DayOfWeek day, TimeOnly start, TimeOnly end)
    {
        if (!await _db.Classes.AnyAsync(c => c.Id == classId && c.TeacherId == teacherId))
            return Result.Fail("المجموعة غير موجودة.");
        if (end <= start) return Result.Fail("وقت النهاية يجب أن يكون بعد وقت البداية.");

        var overlaps = await _db.ScheduleSlots.AnyAsync(s =>
            s.ClassGroupId == classId && s.Day == day && start < s.EndTime && end > s.StartTime);
        if (overlaps) return Result.Fail("هذا الموعد يتعارض مع موعد آخر في نفس اليوم.");

        _db.ScheduleSlots.Add(new ScheduleSlot { ClassGroupId = classId, Day = day, StartTime = start, EndTime = end });
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteSlotAsync(int teacherId, int classId, int slotId)
    {
        var slot = await _db.ScheduleSlots.FirstOrDefaultAsync(s =>
            s.Id == slotId && s.ClassGroupId == classId && s.ClassGroup.TeacherId == teacherId);
        if (slot == null) return Result.Fail("الموعد غير موجود.");

        _db.ScheduleSlots.Remove(slot);
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    // ---------- Helpers ----------
    private async Task<Result> ValidateAsync(string? name, int levelId, int yearId, int? excludeId)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name)) return Result.Fail("اسم المجموعة مطلوب.");
        if (name.Length > 80) return Result.Fail("اسم المجموعة طويل جداً.");
        if (!await _db.Levels.AnyAsync(l => l.Id == levelId)) return Result.Fail("اختر المستوى.");
        if (!await _db.AcademicYears.AnyAsync(y => y.Id == yearId)) return Result.Fail("اختر السنة الدراسية.");

        var duplicate = await _db.Classes.AnyAsync(c =>
            c.LevelId == levelId && c.AcademicYearId == yearId && c.Name == name && c.Id != excludeId);
        return duplicate ? Result.Fail("توجد مجموعة بنفس الاسم في هذا المستوى والسنة.") : Result.Success();
    }
}
