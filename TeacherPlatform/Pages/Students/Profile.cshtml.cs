using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Students;

public record PeriodLine(string Name, PerfRow Row, decimal? GrowthVsPrevious, int? PeriodId);

public class ProfileModel : PageModel
{
    private readonly StudentService _students;
    private readonly PerformanceService _perf;
    private readonly PeriodService _periods;
    private readonly FeesService _fees;

    public ProfileModel(StudentService students, PerformanceService perf, PeriodService periods, FeesService fees)
    {
        _students = students;
        _perf = perf;
        _periods = periods;
        _fees = fees;
    }

    [BindProperty(SupportsGet = true)] public int? ClassId { get; set; }     // which of his groups to show
    [BindProperty(SupportsGet = true)] public int? PeriodId { get; set; }    // period for the cards (0 = whole year)
    [BindProperty(SupportsGet = true)] public int? FromId { get; set; }      // growth comparison
    [BindProperty(SupportsGet = true)] public int? ToId { get; set; }

    public StudentHeader Header { get; private set; } = null!;
    public EnrollmentInfo Current { get; private set; } = null!;
    public List<PeriodOption> Periods { get; private set; } = new();
    public PeriodOption? Period { get; private set; }
    public PerfRow Row { get; private set; } = null!;
    public int? Rank { get; private set; }
    public int RankedCount { get; private set; }
    public List<AbsentLesson> Absent { get; private set; } = new();
    public List<PeriodLine> Lines { get; private set; } = new();
    public PeriodLine? From { get; private set; }
    public PeriodLine? To { get; private set; }
    public decimal? Growth { get; private set; }
    public List<FeeMonth> Fees { get; private set; } = new();

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var teacherId = User.GetTeacherId();
        var header = await _students.GetHeaderAsync(teacherId, id);
        if (header == null || header.Enrollments.Count == 0) return NotFound();
        Header = header;
        Current = header.Enrollments.FirstOrDefault(e => e.ClassId == ClassId) ?? header.Enrollments[0];

        Periods = await _periods.GetAsync(Current.YearId);
        Period = Periods.FirstOrDefault(p => p.Id == PeriodId);

        // Cards: this student against his group, for the chosen period.
        var groupRows = await _perf.ComputeAsync(teacherId, Current.ClassId, Period?.Start, Period?.End);
        var ranked = PerformanceService.Rank(groupRows);
        var mine = ranked.FirstOrDefault(r => r.Row.EnrollmentId == Current.Id);
        if (mine == null) return NotFound();
        Row = mine.Row;
        Rank = mine.Rank;
        RankedCount = ranked.Count(r => r.Rank != null);
        Absent = await _perf.AbsentLessonsAsync(teacherId, Current.Id, Period?.Start, Period?.End);
        Fees = await _fees.GetHistoryAsync(teacherId, Current.Id);

        // Table by period (+ whole year) and growth.
        PerfRow? prev = null;
        foreach (var p in Periods)
        {
            var row = (await _perf.ComputeAsync(teacherId, Current.ClassId, p.Start, p.End, Current.Id)).FirstOrDefault();
            if (row == null) continue;
            Lines.Add(new PeriodLine(p.Name, row, Diff(prev, row), p.Id));
            prev = row;
        }

        From = Lines.FirstOrDefault(l => l.PeriodId == FromId) ?? Lines.FirstOrDefault();
        To = Lines.FirstOrDefault(l => l.PeriodId == ToId) ?? Lines.LastOrDefault();
        if (From != null && To != null && From != To)
            Growth = Diff(From.Row, To.Row);
        return Page();
    }

    private static decimal? Diff(PerfRow? before, PerfRow after) =>
        before?.Overall != null && after.Overall != null ? Math.Round(after.Overall.Value - before.Overall.Value, 1) : null;
}
