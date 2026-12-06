using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Data;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Classes;

public class IndexModel : PageModel
{
    private readonly ClassService _classes;
    private readonly SetupService _setup;

    public IndexModel(ClassService classes, SetupService setup)
    {
        _classes = classes;
        _setup = setup;
    }

    [BindProperty(SupportsGet = true)] public int? YearId { get; set; }

    public List<AcademicYear> Years { get; private set; } = new();
    public AcademicYear? Year { get; private set; }
    public bool HasLevels { get; private set; }
    public List<ClassCard> Cards { get; private set; } = new();

    public async Task OnGetAsync()
    {
        Years = await _setup.GetYearsAsync();
        HasLevels = (await _setup.GetOrderedLevelsAsync()).Count > 0;

        Year = Years.FirstOrDefault(y => y.Id == YearId)
               ?? Years.FirstOrDefault(y => y.IsCurrent)
               ?? Years.LastOrDefault();

        if (Year != null)
            Cards = await _classes.ListAsync(User.GetTeacherId(), Year.Id);
    }
}
