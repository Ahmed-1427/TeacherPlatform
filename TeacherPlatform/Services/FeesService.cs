using Microsoft.EntityFrameworkCore;
using TeacherPlatform.Data;

namespace TeacherPlatform.Services;

/// <summary>The academic months (August to May) and their Arabic names.</summary>
public static class Months
{
    public static readonly int[] Order = { 8, 9, 10, 11, 12, 1, 2, 3, 4, 5 };

    private static readonly string[] Names =
    {
        "يناير", "فبراير", "مارس", "أبريل", "مايو", "يونيو",
        "يوليو", "أغسطس", "سبتمبر", "أكتوبر", "نوفمبر", "ديسمبر"
    };

    public static string Name(int month) => Names[month - 1];

    /// <summary>The current month, or May during the summer break.</summary>
    public static int Default(DateOnly today) => Order.Contains(today.Month) ? today.Month : 5;
}

public record FeeRow(int EnrollmentId, int StudentId, string Name, bool Paid);
public record FeeSheet(List<FeeRow> Rows, int Paid, int Unpaid);
public record FeeMonth(int Month, bool Paid, bool BeforeJoin);

/// <summary>
/// Monthly fees: only Paid / Unpaid is recorded (no online payment). The default is UNPAID:
/// a student with no record for a month is unpaid. The sheet lists unpaid students first.
/// </summary>
public class FeesService
{
    private readonly AppDbContext _db;
    public FeesService(AppDbContext db) => _db = db;

    public async Task<FeeSheet?> GetSheetAsync(int teacherId, int classId, int month)
    {
        if (!Months.Order.Contains(month)) return null;
        var yearStart = await _db.Classes.Where(c => c.Id == classId && c.TeacherId == teacherId)
            .Select(c => (DateOnly?)c.AcademicYear.StartDate).FirstOrDefaultAsync();
        if (yearStart == null) return null;
        var monthEnd = MonthEnd(yearStart.Value, month);

        var recorded = await _db.MonthlyFees.AsNoTracking()
            .Where(f => f.Enrollment.ClassGroupId == classId && f.Month == month)
            .Select(f => new { f.EnrollmentId, f.Status }).ToListAsync();
        var recordedIds = recorded.Select(r => r.EnrollmentId).ToList();
        var paidIds = recorded.Where(r => r.Status == FeeStatus.Paid).Select(r => r.EnrollmentId).ToHashSet();

        // Alphabetical: active students, plus anyone who already has a record for this month.
        var students = await _db.Enrollments.AsNoTracking()
            .Where(e => e.ClassGroupId == classId && e.Student.DeletedAt == null
                        && (recordedIds.Contains(e.Id)
                            || (e.Status == EnrollmentStatus.Active && e.JoinDate <= monthEnd)))
            .OrderBy(e => e.Student.FullName)
            .Select(e => new { e.Id, e.StudentId, e.Student.FullName })
            .ToListAsync();

        var rows = students.Select(s => new FeeRow(s.Id, s.StudentId, s.FullName, paidIds.Contains(s.Id)))
            .OrderBy(r => r.Paid)          // false first = unpaid at the top; the sort is stable, so names stay alphabetical
            .ToList();
        return new FeeSheet(rows, rows.Count(r => r.Paid), rows.Count(r => !r.Paid));
    }

    /// <summary>Saves the rows that were on screen: ticked = paid, not ticked = unpaid. Hidden rows are untouched.</summary>
    public async Task<Result> SaveAsync(int teacherId, int classId, int month, int[]? shown, int[]? paid)
    {
        var sheet = await GetSheetAsync(teacherId, classId, month);
        if (sheet == null) return Result.Fail("المجموعة أو الشهر غير صحيح.");

        var allowed = sheet.Rows.Select(r => r.EnrollmentId).ToHashSet();
        var shownIds = (shown ?? Array.Empty<int>()).Where(allowed.Contains).Distinct().ToList();
        if (shownIds.Count == 0) return Result.Fail("لا يوجد طلبة لحفظ حالتهم.");
        var paidSet = (paid ?? Array.Empty<int>()).ToHashSet();

        var existing = await _db.MonthlyFees
            .Where(f => f.Month == month && shownIds.Contains(f.EnrollmentId)).ToListAsync();

        foreach (var id in shownIds)
        {
            var status = paidSet.Contains(id) ? FeeStatus.Paid : FeeStatus.Unpaid;
            var current = existing.FirstOrDefault(f => f.EnrollmentId == id);
            if (current == null)
                _db.MonthlyFees.Add(new MonthlyFee { EnrollmentId = id, Month = month, Status = status });
            else
                current.Status = status;
        }
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    /// <summary>One student's fee history for his year (FR-61). Months before he joined are marked as such.</summary>
    public async Task<List<FeeMonth>> GetHistoryAsync(int teacherId, int enrollmentId)
    {
        var info = await _db.Enrollments.AsNoTracking()
            .Where(e => e.Id == enrollmentId && e.ClassGroup.TeacherId == teacherId)
            .Select(e => new { e.JoinDate, YearStart = e.AcademicYear.StartDate }).FirstOrDefaultAsync();
        if (info == null) return new List<FeeMonth>();

        var paid = await _db.MonthlyFees.AsNoTracking()
            .Where(f => f.EnrollmentId == enrollmentId && f.Status == FeeStatus.Paid)
            .Select(f => f.Month).ToListAsync();
        return Months.Order.Select(m => new FeeMonth(m, paid.Contains(m), MonthEnd(info.YearStart, m) < info.JoinDate)).ToList();
    }

    // The last day of an academic month (August to December belong to the start year, January to May to the next).
    private static DateOnly MonthEnd(DateOnly yearStart, int month)
    {
        var year = month >= 8 ? yearStart.Year : yearStart.Year + 1;
        return new DateOnly(year, month, DateTime.DaysInMonth(year, month));
    }
}
