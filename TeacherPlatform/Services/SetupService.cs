using Microsoft.EntityFrameworkCore;
using TeacherPlatform.Data;

namespace TeacherPlatform.Services;

/// <summary>Academic years and the chain of levels (each level points to the next one).</summary>
public class SetupService
{
    private readonly AppDbContext _db;
    public SetupService(AppDbContext db) => _db = db;

    private static readonly string[] DefaultLevels =
    {
        "ثانية ابتدائي", "ثالثة ابتدائي", "رابعة ابتدائي", "خامسة ابتدائي", "سادسة ابتدائي",
        "أولى إعدادي", "ثانية إعدادي", "ثالثة إعدادي"
    };

    // ---------- Levels ----------
    public async Task<List<Level>> GetOrderedLevelsAsync()
    {
        var all = await _db.Levels.AsNoTracking().ToListAsync();
        var byId = all.ToDictionary(l => l.Id);
        var pointedTo = all.Where(l => l.NextLevelId != null).Select(l => l.NextLevelId!.Value).ToHashSet();

        var result = new List<Level>();
        var current = all.FirstOrDefault(l => !pointedTo.Contains(l.Id));   // the first level
        while (current != null && result.Count <= all.Count)
        {
            result.Add(current);
            current = current.NextLevelId is int next ? byId[next] : null;
        }
        return result;
    }

    public async Task<Result> AddLevelAsync(string? name)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name)) return Result.Fail("اسم المستوى مطلوب.");
        if (name.Length > 60) return Result.Fail("اسم المستوى طويل جداً.");
        if (await _db.Levels.AnyAsync(l => l.Name == name)) return Result.Fail("هذا المستوى موجود بالفعل.");

        var last = await _db.Levels.FirstOrDefaultAsync(l => l.NextLevelId == null);
        var level = new Level { Name = name };
        _db.Levels.Add(level);
        if (last != null) last.NextLevel = level;       // the old last level now points to the new one
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> SeedDefaultLevelsAsync()
    {
        if (await _db.Levels.AnyAsync()) return Result.Fail("المستويات موجودة بالفعل.");

        Level? next = null;
        foreach (var name in DefaultLevels.Reverse())
        {
            var level = new Level { Name = name, NextLevel = next };
            _db.Levels.Add(level);
            next = level;
        }
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    // ---------- Academic years (August to May) ----------
    public Task<List<AcademicYear>> GetYearsAsync() =>
        _db.AcademicYears.AsNoTracking().OrderBy(y => y.StartDate).ToListAsync();

    public Task<AcademicYear?> GetCurrentYearAsync() =>
        _db.AcademicYears.AsNoTracking().FirstOrDefaultAsync(y => y.IsCurrent);

    public async Task<Result> AddYearAsync(int startYear)
    {
        if (startYear < 2000 || startYear > 2100) return Result.Fail("سنة البداية غير صحيحة.");

        var label = $"{startYear}/{startYear + 1}";
        if (await _db.AcademicYears.AnyAsync(y => y.Label == label)) return Result.Fail("هذه السنة موجودة بالفعل.");

        _db.AcademicYears.Add(new AcademicYear
        {
            Label = label,
            StartDate = new DateOnly(startYear, 8, 1),
            EndDate = new DateOnly(startYear + 1, 5, 31),
            IsCurrent = !await _db.AcademicYears.AnyAsync()   // the first year becomes current
        });
        await _db.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> SetCurrentYearAsync(int id)
    {
        var years = await _db.AcademicYears.ToListAsync();
        if (!years.Any(y => y.Id == id)) return Result.Fail("السنة غير موجودة.");
        foreach (var y in years) y.IsCurrent = y.Id == id;
        await _db.SaveChangesAsync();
        return Result.Success();
    }
}
