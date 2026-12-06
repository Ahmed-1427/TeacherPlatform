using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Performance;

public class RankingModel : PageModel
{
    private readonly StudentService _students;
    private readonly PerformanceService _perf;
    private readonly PeriodService _periods;

    public RankingModel(StudentService students, PerformanceService perf, PeriodService periods)
    {
        _students = students;
        _perf = perf;
        _periods = periods;
    }

    [BindProperty(SupportsGet = true)] public int? YearId { get; set; }
    [BindProperty(SupportsGet = true)] public int? ClassId { get; set; }
    [BindProperty(SupportsGet = true)] public int? PeriodId { get; set; }

    public Picker Picker { get; private set; } = null!;
    public ClassOption? Selected => Picker.Selected;
    public List<PeriodOption> Periods { get; private set; } = new();
    public PeriodOption? Period { get; private set; }
    public List<RankedRow> Rows { get; private set; } = new();

    public async Task OnGetAsync()
    {
        var teacherId = User.GetTeacherId();
        var options = await _students.GetClassOptionsAsync(teacherId);
        Picker = ClassPicker.Resolve(options, YearId, ClassId);
        if (Selected == null) return;

        Periods = await _periods.GetAsync(Selected.YearId);
        Period = Periods.FirstOrDefault(p => p.Id == PeriodId);

        var rows = await _perf.ComputeAsync(teacherId, Selected.Id, Period?.Start, Period?.End);
        Rows = PerformanceService.Rank(rows);
    }
}
