using Microsoft.EntityFrameworkCore;
using TeacherPlatform.Data;

namespace TeacherPlatform.Services;

public record PeriodOption(int Id, string Name, DateOnly Start, DateOnly End);

/// <summary>Assessment periods (terms) of an academic year. Statistics are computed per period
/// from the dates of lessons and exams.</summary>
public class PeriodService
{
    private readonly AppDbContext _db;
    public PeriodService(AppDbContext db) => _db = db;

    public Task<List<PeriodOption>> GetAsync(int yearId) =>
        _db.AssessmentPeriods.AsNoTracking()
            .Where(p => p.AcademicYearId == yearId)
            .OrderBy(p => p.StartDate)
            .Select(p => new PeriodOption(p.Id, p.Name, p.StartDate, p.EndDate))
            .ToListAsync();

    public async Task<Result> AddAsync(int yearId, string? name, DateOnly? start, DateOnly? end)
    {
        if (string.IsNullOrWhiteSpace(name)) return Result.Fail("اسم الفترة مطلوب.");
        if (name.Trim().Length > 60) return Result.Fail("اسم الفترة طويل جداً.");
        if (start is null || end is null) return Result.Fail("تاريخ البداية والنهاية مطلوبان.");
        if (end < start) return Result.Fail("تاريخ النهاية يجب أن يكون بعد البداية.");

        var year = await _db.AcademicYears.FirstOrDefaultAsync(y => y.Id == yearId);
        if (year == null) return Result.Fail("السنة الدراسية غير موجودة.");
        if (start < year.StartDate || end > year.EndDate)
            return Result.Fail("الفترة يجب أن تقع داخل السنة الدراسية ("
                               + year.StartDate.ToString("yyyy-MM-dd") + " إلى " + year.EndDate.ToString("yyyy-MM-dd") + ").");

        var overlaps = await _db.AssessmentPeriods.AnyAsync(p =>
            p.AcademicYearId == yearId && p.StartDate <= end && p.EndDate >= start);
        if (overlaps) return Result.Fail("هذه الفترة تتداخل مع فترة أخرى.");

        _db.AssessmentPeriods.Add(new AssessmentPeriod
        {
            AcademicYearId = yearId, Name = name.Trim(), StartDate = start.Value, EndDate = end.Value
        });
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteAsync(int id)
    {
        var p = await _db.AssessmentPeriods.FirstOrDefaultAsync(x => x.Id == id);
        if (p == null) return Result.Fail("الفترة غير موجودة.");
        _db.AssessmentPeriods.Remove(p);
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    /// <summary>Creates the two terms: first = start of the year to 31 January, second = 1 February to the end.</summary>
    public async Task<Result> CreateTermsAsync(int yearId)
    {
        var year = await _db.AcademicYears.FirstOrDefaultAsync(y => y.Id == yearId);
        if (year == null) return Result.Fail("السنة الدراسية غير موجودة.");
        if (await _db.AssessmentPeriods.AnyAsync(p => p.AcademicYearId == yearId))
            return Result.Fail("توجد فترات بالفعل لهذه السنة.");

        var nextYear = year.StartDate.Year + 1;
        _db.AssessmentPeriods.AddRange(
            new AssessmentPeriod { AcademicYearId = yearId, Name = "الترم الأول", StartDate = year.StartDate, EndDate = new DateOnly(nextYear, 1, 31) },
            new AssessmentPeriod { AcademicYearId = yearId, Name = "الترم الثاني", StartDate = new DateOnly(nextYear, 2, 1), EndDate = year.EndDate });
        await _db.SaveChangesAsync();
        return Result.Success();
    }
}
