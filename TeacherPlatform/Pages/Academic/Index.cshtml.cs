using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Data;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Academic;

public class AcademicIndexModel : PageModel
{
    private readonly SetupService _setup;
    public AcademicIndexModel(SetupService setup) => _setup = setup;

    public List<Level> Levels { get; private set; } = new();
    public List<AcademicYear> Years { get; private set; } = new();
    public int SuggestedStartYear { get; private set; }

    public async Task OnGetAsync()
    {
        Levels = await _setup.GetOrderedLevelsAsync();
        Years = await _setup.GetYearsAsync();

        // The academic year starts in August.
        var today = DateTime.Today;
        SuggestedStartYear = Years.Count > 0
            ? int.Parse(Years[^1].Label[..4]) + 1
            : (today.Month >= 8 ? today.Year : today.Year - 1);
    }

    public async Task<IActionResult> OnPostAddLevelAsync(string? name) =>
        Done(await _setup.AddLevelAsync(name), "تمت إضافة المستوى.");

    public async Task<IActionResult> OnPostSeedLevelsAsync() =>
        Done(await _setup.SeedDefaultLevelsAsync(), "تمت إضافة المستويات.");

    public async Task<IActionResult> OnPostAddYearAsync(int startYear) =>
        Done(await _setup.AddYearAsync(startYear), "تمت إضافة السنة الدراسية.");

    public async Task<IActionResult> OnPostSetCurrentAsync(int id) =>
        Done(await _setup.SetCurrentYearAsync(id), "تم تعيين السنة الحالية.");

    private IActionResult Done(Result r, string okMessage)
    {
        if (r.Ok) TempData["Ok"] = okMessage; else TempData["Err"] = r.Error;
        return RedirectToPage();
    }
}
