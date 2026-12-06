namespace TeacherPlatform.Services;

public record YearOption(int Id, string Label, bool IsCurrent);
public record Picker(List<YearOption> Years, int? YearId, List<ClassOption> Groups, ClassOption? Selected);

/// <summary>
/// Decides which academic year and group a page shows: first the school year (the current one by
/// default), then only the groups of that year. This avoids same-named groups from different years.
/// </summary>
public static class ClassPicker
{
    public static Picker Resolve(List<ClassOption> options, int? yearId, int? classId)
    {
        var years = options.GroupBy(o => o.YearId)
            .Select(g => new YearOption(g.Key, g.First().Year, g.First().IsCurrentYear))
            .OrderByDescending(y => y.Label).ToList();

        var wanted = yearId
                     ?? options.FirstOrDefault(o => o.Id == classId)?.YearId
                     ?? years.FirstOrDefault(y => y.IsCurrent)?.Id
                     ?? years.FirstOrDefault()?.Id;
        if (wanted != null && !years.Any(y => y.Id == wanted)) wanted = years.FirstOrDefault()?.Id;

        var groups = options.Where(o => o.YearId == wanted).ToList();
        var selected = groups.FirstOrDefault(o => o.Id == classId) ?? groups.FirstOrDefault();
        return new Picker(years, wanted, groups, selected);
    }
}
