using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Data;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Academic;

public class PeriodsModel : PageModel
{
    private readonly PeriodService _periods;
    private readonly SetupService _setup;

    public PeriodsModel(PeriodService periods, SetupService setup)
    {
        _periods = periods;
        _setup = setup;
    }

    [BindProperty(SupportsGet = true)] public int? YearId { get; set; }

    public List<AcademicYear> Years { get; private set; } = new();
    public AcademicYear? Year { get; private set; }
    public List<PeriodOption> Periods { get; private set; } = new();

    public async Task OnGetAsync()
    {
        Years = (await _setup.GetYearsAsync()).OrderByDescending(y => y.StartDate).ToList();
        Year = Years.FirstOrDefault(y => y.Id == YearId)
               ?? Years.FirstOrDefault(y => y.IsCurrent)
               ?? Years.FirstOrDefault();
        if (Year != null) Periods = await _periods.GetAsync(Year.Id);
    }

    public async Task<IActionResult> OnPostCreateTermsAsync(int yearId) =>
        Done(await _periods.CreateTermsAsync(yearId), "تم إنشاء الترمين.", yearId);

    public async Task<IActionResult> OnPostAddAsync(int yearId, string? name, DateOnly? start, DateOnly? end) =>
        Done(await _periods.AddAsync(yearId, name, start, end), "تمت إضافة الفترة.", yearId);

    public async Task<IActionResult> OnPostDeleteAsync(int id, int yearId) =>
        Done(await _periods.DeleteAsync(id), "تم حذف الفترة.", yearId);

    private IActionResult Done(Result r, string ok, int yearId)
    {
        if (r.Ok) TempData["Ok"] = ok; else TempData["Err"] = r.Error;
        return RedirectToPage(new { yearId });
    }
}
