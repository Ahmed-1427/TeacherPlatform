using Microsoft.EntityFrameworkCore;
using TeacherPlatform.Data;

namespace TeacherPlatform.Services;

public record StudentRow(int Id, string Code, string Name, int ClassId, string ClassName, string Year,
                         EnrollmentStatus Status, string? Previous, string? Next);
public record ClassOption(int Id, string Name, string Year, bool IsCurrentYear, int YearId);
public record PromotionOption(int Id, string Name, string Year);
public record PromotionInfo(List<PromotionOption> Options, bool IsLastLevel, string ClassName);
public record EnrollmentInfo(int Id, int ClassId, string ClassName, string Year, int YearId, DateOnly YearStart, EnrollmentStatus Status, DateOnly JoinDate);
public record StudentHeader(int Id, string Code, string Name, string? Guardian, List<EnrollmentInfo> Enrollments);

/// <summary>
/// Students live in a group through an Enrollment (one per academic year).
/// Deleting a student is a soft delete. Promotion creates a new Enrollment and keeps the old one,
/// so a promoted student is listed in BOTH the old group (as promoted) and the new group.
/// </summary>
public class StudentService
{
    private readonly AppDbContext _db;
    public StudentService(AppDbContext db) => _db = db;

    private IQueryable<Enrollment> ActiveEnrollments(int teacherId) =>
        _db.Enrollments.Where(e => e.Status == EnrollmentStatus.Active
                                   && e.ClassGroup.TeacherId == teacherId
                                   && e.Student.DeletedAt == null);

    public Task<List<ClassOption>> GetClassOptionsAsync(int teacherId) =>
        _db.Classes.AsNoTracking()
            .Where(c => c.TeacherId == teacherId)
            .OrderByDescending(c => c.AcademicYear.StartDate).ThenBy(c => c.Name)
            .Select(c => new ClassOption(c.Id, c.Name, c.AcademicYear.Label, c.AcademicYear.IsCurrent, c.AcademicYearId))
            .ToListAsync();

    // ---------- Listing and search (alphabetical, Arabic collation) ----------
    /// <summary>
    /// Without a search: everyone who was in the group that year (active, promoted, graduated).
    /// With a search: active students of all groups, by name or code (FR-12).
    /// </summary>
    public async Task<List<StudentRow>> ListAsync(int teacherId, int classId, string? search)
    {
        IQueryable<Enrollment> q;
        if (string.IsNullOrWhiteSpace(search))
        {
            q = _db.Enrollments.Where(e => e.ClassGroupId == classId
                                           && e.ClassGroup.TeacherId == teacherId
                                           && e.Status != EnrollmentStatus.Withdrawn
                                           && e.Student.DeletedAt == null);
        }
        else
        {
            var s = search.Trim();
            q = ActiveEnrollments(teacherId)
                .Where(e => e.Student.FullName.Contains(s) || e.Student.Code.Contains(s));
        }

        var rows = await q.OrderBy(e => e.Student.FullName)
            .Select(e => new
            {
                e.StudentId, e.Student.Code, e.Student.FullName,
                e.ClassGroupId, ClassName = e.ClassGroup.Name,
                Year = e.AcademicYear.Label, YearStart = e.AcademicYear.StartDate, e.Status
            })
            .AsNoTracking().ToListAsync();

        // Each student's other years: where he came from and where he went.
        var ids = rows.Select(r => r.StudentId).Distinct().ToList();
        var all = await _db.Enrollments
            .Where(e => ids.Contains(e.StudentId) && e.Status != EnrollmentStatus.Withdrawn)
            .Select(e => new { e.StudentId, ClassName = e.ClassGroup.Name, Year = e.AcademicYear.Label, Start = e.AcademicYear.StartDate })
            .AsNoTracking().ToListAsync();

        return rows.Select(r =>
        {
            var mine = all.Where(a => a.StudentId == r.StudentId).ToList();
            var prev = mine.Where(a => a.Start < r.YearStart).OrderByDescending(a => a.Start).FirstOrDefault();
            var next = mine.Where(a => a.Start > r.YearStart).OrderBy(a => a.Start).FirstOrDefault();
            return new StudentRow(r.StudentId, r.Code, r.FullName, r.ClassGroupId, r.ClassName, r.Year, r.Status,
                prev == null ? null : prev.ClassName + " (" + prev.Year + ")",     // joined in C# (collation-safe)
                next == null ? null : next.ClassName + " (" + next.Year + ")");
        }).ToList();
    }

    public Task<Student?> GetOwnedStudentAsync(int teacherId, int id) =>
        _db.Students.FirstOrDefaultAsync(s => s.Id == id
            && s.Enrollments.Any(e => e.ClassGroup.TeacherId == teacherId));

    public Task<int?> GetActiveClassIdAsync(int studentId) =>
        _db.Enrollments.Where(e => e.StudentId == studentId && e.Status == EnrollmentStatus.Active)
            .Select(e => (int?)e.ClassGroupId).FirstOrDefaultAsync();

    public async Task<string?> GetClassNameAsync(int teacherId, int classId)
    {
        var c = await _db.Classes.AsNoTracking()
            .Where(x => x.Id == classId && x.TeacherId == teacherId)
            .Select(x => new { x.Name, Year = x.AcademicYear.Label })
            .FirstOrDefaultAsync();
        return c == null ? null : c.Name + " (" + c.Year + ")";   // joined in C# (collation-safe)
    }

    public async Task<(DateOnly Start, DateOnly End)?> GetYearRangeAsync(int teacherId, int classId)
    {
        var y = await _db.Classes.AsNoTracking()
            .Where(c => c.Id == classId && c.TeacherId == teacherId)
            .Select(c => new { c.AcademicYear.StartDate, c.AcademicYear.EndDate }).FirstOrDefaultAsync();
        return y == null ? null : (y.StartDate, y.EndDate);
    }

    public Task<DateOnly?> GetActiveJoinDateAsync(int studentId) =>
        _db.Enrollments.Where(e => e.StudentId == studentId && e.Status == EnrollmentStatus.Active)
            .Select(e => (DateOnly?)e.JoinDate).FirstOrDefaultAsync();

    // ---------- Add / edit ----------
    public async Task<Result> AddAsync(int teacherId, int classId, string? name, string? guardian, DateOnly? joinDate)
    {
        var cls = await _db.Classes.Include(c => c.AcademicYear)
            .FirstOrDefaultAsync(c => c.Id == classId && c.TeacherId == teacherId);
        if (cls == null) return Result.Fail("المجموعة غير موجودة.");
        var check = CheckName(name);
        if (!check.Ok) return check;
        var join = CheckJoin(joinDate, cls.AcademicYear, out var joinError);
        if (joinError != null) return Result.Fail(joinError);

        var number = await NextCodeNumberAsync();
        _db.Students.Add(NewStudent(number, name!, guardian, cls, join));
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> UpdateAsync(int teacherId, int id, string? name, string? guardian, DateOnly? joinDate)
    {
        var s = await GetOwnedStudentAsync(teacherId, id);
        if (s == null) return Result.Fail("الطالب غير موجود.");
        var check = CheckName(name);
        if (!check.Ok) return check;

        // The join date belongs to his ACTIVE enrollment (the group he is in now).
        var active = await _db.Enrollments.Include(e => e.AcademicYear)
            .FirstOrDefaultAsync(e => e.StudentId == id && e.Status == EnrollmentStatus.Active
                                      && e.ClassGroup.TeacherId == teacherId);
        if (active != null)
        {
            var join = CheckJoin(joinDate, active.AcademicYear, out var joinError);
            if (joinError != null) return Result.Fail(joinError);
            active.JoinDate = join;
        }

        s.FullName = name!.Trim();
        s.GuardianContact = string.IsNullOrWhiteSpace(guardian) ? null : guardian.Trim();
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    /// <summary>Adds many students at once: one name per line (FR-67).</summary>
    public async Task<(Result Result, int Count)> AddGroupAsync(int teacherId, int classId, string? raw)
    {
        var cls = await _db.Classes.Include(c => c.AcademicYear)
            .FirstOrDefaultAsync(c => c.Id == classId && c.TeacherId == teacherId);
        if (cls == null) return (Result.Fail("المجموعة غير موجودة."), 0);

        var names = (raw ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        if (names.Count == 0) return (Result.Fail("أدخل اسماً واحداً على الأقل."), 0);
        if (names.Count > 300) return (Result.Fail("الحد الأقصى 300 طالب في المرة الواحدة."), 0);
        var tooLong = names.FirstOrDefault(n => n.Length > 120);
        if (tooLong != null) return (Result.Fail("اسم أطول من 120 حرفاً: " + tooLong[..20] + "..."), 0);

        var number = await NextCodeNumberAsync();
        foreach (var n in names)
            _db.Students.Add(NewStudent(number++, n, null, cls, cls.AcademicYear.StartDate));
        await _db.SaveChangesAsync();
        return (Result.Success(), names.Count);
    }

    // ---------- Delete (soft) ----------
    public async Task<int> DeleteAsync(int teacherId, IEnumerable<int> ids)
    {
        var list = ids.ToList();
        var students = await _db.Students
            .Where(s => list.Contains(s.Id) && s.Enrollments.Any(e => e.ClassGroup.TeacherId == teacherId))
            .ToListAsync();
        foreach (var s in students) s.DeletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return students.Count;
    }

    public async Task<int> DeleteAllInClassAsync(int teacherId, int classId)
    {
        var ids = await ActiveEnrollments(teacherId).Where(e => e.ClassGroupId == classId)
            .Select(e => e.StudentId).ToListAsync();
        return await DeleteAsync(teacherId, ids);
    }

    // ---------- Promotion (FR-63 to FR-65) ----------
    public async Task<PromotionInfo?> GetPromotionInfoAsync(int teacherId, int classId)
    {
        var cls = await _db.Classes.Include(c => c.Level).Include(c => c.AcademicYear)
            .FirstOrDefaultAsync(c => c.Id == classId && c.TeacherId == teacherId);
        if (cls == null) return null;
        if (cls.Level.NextLevelId == null) return new PromotionInfo(new(), true, cls.Name);

        var next = cls.Level.NextLevelId;
        var options = await _db.Classes
            .Where(c => c.TeacherId == teacherId && c.LevelId == next
                        && c.AcademicYear.StartDate > cls.AcademicYear.StartDate)   // a NEW academic year
            .OrderBy(c => c.AcademicYear.StartDate).ThenBy(c => c.Name)
            .Select(c => new PromotionOption(c.Id, c.Name, c.AcademicYear.Label))
            .ToListAsync();
        return new PromotionInfo(options, false, cls.Name);
    }

    public async Task<(Result Result, int Moved, int Skipped)> PromoteAsync(
        int teacherId, int fromClassId, int[] ids, int? toClassId)
    {
        var info = await GetPromotionInfoAsync(teacherId, fromClassId);
        if (info == null) return (Result.Fail("المجموعة غير موجودة."), 0, 0);
        if (ids.Length == 0) return (Result.Fail("حدّد طالباً واحداً على الأقل."), 0, 0);

        ClassGroup? dest = null;
        if (!info.IsLastLevel)
        {
            if (toClassId == null || !info.Options.Any(o => o.Id == toClassId))
                return (Result.Fail("اختر مجموعة من المستوى التالي."), 0, 0);
            dest = await _db.Classes.Include(c => c.AcademicYear).FirstAsync(c => c.Id == toClassId);
        }

        var enrollments = await ActiveEnrollments(teacherId)
            .Where(e => e.ClassGroupId == fromClassId && ids.Contains(e.StudentId)).ToListAsync();

        int moved = 0, skipped = 0;
        foreach (var e in enrollments)
        {
            if (dest == null) { e.Status = EnrollmentStatus.Graduated; moved++; continue; }

            var already = await _db.Enrollments.AnyAsync(x =>
                x.StudentId == e.StudentId && x.AcademicYearId == dest.AcademicYearId);
            if (already) { skipped++; continue; }

            e.Status = EnrollmentStatus.Promoted;      // the old record stays (previous-level history)
            _db.Enrollments.Add(new Enrollment
            {
                StudentId = e.StudentId, ClassGroupId = dest.Id,
                AcademicYearId = dest.AcademicYearId, JoinDate = dest.AcademicYear.StartDate, Status = EnrollmentStatus.Active
            });
            moved++;
        }
        await _db.SaveChangesAsync();
        return (Result.Success(), moved, skipped);
    }

    // ---------- Profile header: the student and every group he was in ----------
    public async Task<StudentHeader?> GetHeaderAsync(int teacherId, int studentId)
    {
        var s = await _db.Students.AsNoTracking()
            .Where(x => x.Id == studentId && x.Enrollments.Any(e => e.ClassGroup.TeacherId == teacherId))
            .Select(x => new { x.Id, x.Code, x.FullName, x.GuardianContact })
            .FirstOrDefaultAsync();
        if (s == null) return null;

        var enrollments = await _db.Enrollments.AsNoTracking()
            .Where(e => e.StudentId == studentId && e.ClassGroup.TeacherId == teacherId
                        && e.Status != EnrollmentStatus.Withdrawn)
            .OrderByDescending(e => e.AcademicYear.StartDate)
            .Select(e => new EnrollmentInfo(e.Id, e.ClassGroupId, e.ClassGroup.Name,
                e.AcademicYear.Label, e.AcademicYearId, e.AcademicYear.StartDate, e.Status, e.JoinDate))
            .ToListAsync();
        return new StudentHeader(s.Id, s.Code, s.FullName, s.GuardianContact, enrollments);
    }

    // ---------- Helpers ----------
    /// <summary>The join date defaults to the start of the academic year and must fall inside the year.</summary>
    private static DateOnly CheckJoin(DateOnly? date, AcademicYear year, out string? error)
    {
        error = null;
        if (date is null) return year.StartDate;
        if (date < year.StartDate || date > year.EndDate)
            error = "تاريخ الانضمام يجب أن يقع داخل السنة الدراسية ("
                    + year.StartDate.ToString("yyyy-MM-dd") + " إلى " + year.EndDate.ToString("yyyy-MM-dd") + ").";
        return date.Value;
    }

    private static Result CheckName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return Result.Fail("اسم الطالب مطلوب.");
        if (name.Trim().Length > 120) return Result.Fail("اسم الطالب طويل جداً.");
        return Result.Success();
    }

    private static Student NewStudent(int number, string name, string? guardian, ClassGroup cls, DateOnly join)
    {
        var s = new Student
        {
            Code = "S-" + number,
            FullName = name.Trim(),
            GuardianContact = string.IsNullOrWhiteSpace(guardian) ? null : guardian.Trim()
        };
        s.Enrollments.Add(new Enrollment
        {
            ClassGroupId = cls.Id, AcademicYearId = cls.AcademicYearId, JoinDate = join, Status = EnrollmentStatus.Active
        });
        return s;
    }

    private async Task<int> NextCodeNumberAsync()
    {
        // IgnoreQueryFilters: deleted students still own their codes.
        var last = await _db.Students.IgnoreQueryFilters()
            .OrderByDescending(s => s.Id).Select(s => s.Code).Take(1).ToListAsync();
        return last.Count > 0 && int.TryParse(last[0].Replace("S-", ""), out var n) ? n + 1 : 1001;
    }
}
