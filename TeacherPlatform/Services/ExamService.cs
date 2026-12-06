using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TeacherPlatform.Data;

namespace TeacherPlatform.Services;

public record ExamRow(int Id, string Name, decimal MaxGrade, DateOnly? Date, int Graded, decimal? AveragePct);
public record ExamSheetRow(int EnrollmentId, string Name, decimal? Grade);
public record ExamSheet(int ExamId, int ClassId, string ClassName, string Name, decimal MaxGrade, DateOnly? Date, List<ExamSheetRow> Rows);

/// <summary>Exams with a maximum grade; each student gets a grade between 0 and the maximum.</summary>
public class ExamService
{
    private const decimal MaxAllowed = 10000;
    private readonly AppDbContext _db;
    public ExamService(AppDbContext db) => _db = db;

    public async Task<List<ExamRow>> ListAsync(int teacherId, int classId)
    {
        var rows = await _db.Exams.AsNoTracking()
            .Where(e => e.ClassGroupId == classId && e.ClassGroup.TeacherId == teacherId)
            .OrderByDescending(e => e.ExamDate).ThenByDescending(e => e.Id)
            .Select(e => new
            {
                e.Id, e.Name, e.MaxGrade, e.ExamDate,
                Graded = e.Grades.Count(g => g.Grade != null),
                Avg = e.Grades.Where(g => g.Grade != null).Average(g => (decimal?)g.Grade)
            }).ToListAsync();

        return rows.Select(r => new ExamRow(r.Id, r.Name, r.MaxGrade, r.ExamDate, r.Graded,
            r.Avg == null ? null : Math.Round(r.Avg.Value / r.MaxGrade * 100, 1))).ToList();
    }

    public Task<Exam?> GetOwnedAsync(int teacherId, int id) =>
        _db.Exams.FirstOrDefaultAsync(e => e.Id == id && e.ClassGroup.TeacherId == teacherId);

    public async Task<Result> AddAsync(int teacherId, int classId, string? name, decimal? maxGrade, DateOnly? date)
    {
        var check = await ValidateAsync(teacherId, classId, name, maxGrade, date);
        if (!check.Ok) return check;

        _db.Exams.Add(new Exam { ClassGroupId = classId, Name = name!.Trim(), MaxGrade = maxGrade!.Value, ExamDate = date });
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> UpdateAsync(int teacherId, int id, string? name, decimal? maxGrade, DateOnly? date)
    {
        var exam = await GetOwnedAsync(teacherId, id);
        if (exam == null) return Result.Fail("الامتحان غير موجود.");
        var check = await ValidateAsync(teacherId, exam.ClassGroupId, name, maxGrade, date);
        if (!check.Ok) return check;

        // Lowering the maximum below an existing grade would make that grade invalid.
        if (await _db.ExamGrades.AnyAsync(g => g.ExamId == id && g.Grade > maxGrade))
            return Result.Fail("توجد درجات أعلى من الدرجة العظمى الجديدة. عدّل الدرجات أولاً.");

        exam.Name = name!.Trim();
        exam.MaxGrade = maxGrade!.Value;
        exam.ExamDate = date;
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<(Result Result, int Removed)> DeleteAsync(int teacherId, int id)
    {
        var exam = await GetOwnedAsync(teacherId, id);
        if (exam == null) return (Result.Fail("الامتحان غير موجود."), 0);
        var removed = await _db.ExamGrades.CountAsync(g => g.ExamId == id);
        _db.Exams.Remove(exam);           // its grades go with it
        await _db.SaveChangesAsync();
        return (Result.Success(), removed);
    }

    // ---------- Grade sheet ----------
    public async Task<ExamSheet?> GetSheetAsync(int teacherId, int examId)
    {
        var exam = await _db.Exams.AsNoTracking()
            .Where(e => e.Id == examId && e.ClassGroup.TeacherId == teacherId)
            .Select(e => new { e.Id, e.ClassGroupId, ClassName = e.ClassGroup.Name, e.Name, e.MaxGrade, e.ExamDate })
            .FirstOrDefaultAsync();
        if (exam == null) return null;

        var grades = await _db.ExamGrades.AsNoTracking()
            .Where(g => g.ExamId == examId).ToDictionaryAsync(g => g.EnrollmentId, g => g.Grade);
        var recordedIds = grades.Keys.ToList();

        var onDate = exam.ExamDate ?? DateOnly.MaxValue;
        var students = await _db.Enrollments.AsNoTracking()
            .Where(e => e.ClassGroupId == exam.ClassGroupId
                        && e.Student.DeletedAt == null
                        && (recordedIds.Contains(e.Id)
                            || (e.Status == EnrollmentStatus.Active && e.JoinDate <= onDate)))
            .OrderBy(e => e.Student.FullName)
            .Select(e => new { e.Id, e.Student.FullName })
            .ToListAsync();

        var rows = students.Select(s => new ExamSheetRow(s.Id, s.FullName,
            grades.TryGetValue(s.Id, out var g) ? g : null)).ToList();
        return new ExamSheet(exam.Id, exam.ClassGroupId, exam.ClassName, exam.Name, exam.MaxGrade, exam.ExamDate, rows);
    }

    /// <summary>Saves the grades. A blank box means "no grade yet". Every grade must be 0..max (UC-14).</summary>
    public async Task<Result> SaveGradesAsync(int teacherId, int examId, IDictionary<int, string>? posted)
    {
        var sheet = await GetSheetAsync(teacherId, examId);
        if (sheet == null) return Result.Fail("الامتحان غير موجود.");
        if (sheet.Rows.Count == 0) return Result.Fail("لا يوجد طلبة في هذه المجموعة.");

        var parsed = new Dictionary<int, decimal?>();
        var bad = new List<string>();
        foreach (var row in sheet.Rows)
        {
            string? text = null;
            posted?.TryGetValue(row.EnrollmentId, out text);
            text = text?.Trim();
            if (string.IsNullOrEmpty(text)) { parsed[row.EnrollmentId] = null; continue; }

            if (!decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var g)
                || g < 0 || g > sheet.MaxGrade)
                bad.Add(row.Name);
            else
                parsed[row.EnrollmentId] = Math.Round(g, 2);
        }
        if (bad.Count > 0)
            return Result.Fail("الدرجة يجب أن تكون بين 0 و " + sheet.MaxGrade.ToString("0.##", CultureInfo.InvariantCulture)
                               + ". راجع: " + string.Join("، ", bad));

        var existing = await _db.ExamGrades.Where(g => g.ExamId == examId).ToListAsync();
        foreach (var (enrollmentId, grade) in parsed)
        {
            var current = existing.FirstOrDefault(x => x.EnrollmentId == enrollmentId);
            if (current == null)
            {
                if (grade != null)
                    _db.ExamGrades.Add(new ExamGrade { ExamId = examId, EnrollmentId = enrollmentId, Grade = grade });
            }
            else current.Grade = grade;
        }
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    // ---------- Helpers ----------
    private async Task<Result> ValidateAsync(int teacherId, int classId, string? name, decimal? maxGrade, DateOnly? date)
    {
        if (string.IsNullOrWhiteSpace(name)) return Result.Fail("اسم الامتحان مطلوب.");
        if (name.Trim().Length > 120) return Result.Fail("اسم الامتحان طويل جداً.");
        if (date is null) return Result.Fail("تاريخ الامتحان مطلوب.");
        if (maxGrade is null || maxGrade <= 0 || maxGrade > MaxAllowed)
            return Result.Fail("الدرجة العظمى يجب أن تكون أكبر من صفر.");
        return await YearGuard.CheckDateAsync(_db, teacherId, classId, date);
    }
}
