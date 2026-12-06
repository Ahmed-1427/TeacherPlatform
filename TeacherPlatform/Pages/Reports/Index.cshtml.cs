using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Reports;

public class IndexModel : PageModel
{
    private readonly ReportService _reports;
    private readonly StudentService _students;
    private readonly PeriodService _periods;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<IndexModel> _log;

    public IndexModel(ReportService reports, StudentService students, PeriodService periods,
                      IWebHostEnvironment env, ILogger<IndexModel> log)
    {
        _reports = reports;
        _students = students;
        _periods = periods;
        _env = env;
        _log = log;
    }

    [BindProperty(SupportsGet = true)] public int? YearId { get; set; }
    [BindProperty(SupportsGet = true)] public int? ClassId { get; set; }
    [BindProperty(SupportsGet = true)] public string? Type { get; set; }
    [BindProperty(SupportsGet = true)] public int? PeriodId { get; set; }
    [BindProperty(SupportsGet = true)] public int? Month { get; set; }

    public Picker Picker { get; private set; } = null!;
    public ClassOption? Selected => Picker.Selected;
    public List<PeriodOption> Periods { get; private set; } = new();
    public ReportType Kind { get; private set; } = ReportType.Attendance;
    public ReportTable? Report { get; private set; }

    public async Task OnGetAsync()
    {
        var teacherId = User.GetTeacherId();
        var options = await _students.GetClassOptionsAsync(teacherId);
        Picker = ClassPicker.Resolve(options, YearId, ClassId);
        if (Selected == null) return;

        Periods = await _periods.GetAsync(Selected.YearId);
        if (Enum.TryParse<ReportType>(Type, true, out var kind))
        {
            Kind = kind;
            Report = await _reports.BuildAsync(teacherId, kind, Selected.Id, PeriodId, Month);
        }
    }

    /// <summary>Downloads the report as Excel or PDF (FR-53).</summary>
    public async Task<IActionResult> OnGetExportAsync(string? format)
    {
        if (ClassId is not int classId || !Enum.TryParse<ReportType>(Type, true, out var kind)) return NotFound();

        var table = await _reports.BuildAsync(User.GetTeacherId(), kind, classId, PeriodId, Month);
        if (table == null) return NotFound();

        if (string.Equals(format, "excel", StringComparison.OrdinalIgnoreCase))
            return File(ReportExport.ToExcel(table),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", table.FileStem + ".xlsx");

        try
        {
            var fontsFolder = Path.Combine(_env.WebRootPath, "fonts");
            return File(ReportExport.ToPdf(table, fontsFolder), "application/pdf", table.FileStem + ".pdf");
        }
        catch (Exception ex)
        {
            // Most likely there is no Arabic font on this machine. Excel still works.
            _log.LogError(ex, "PDF export failed");
            var details = ex.GetType().Name + ": " + ex.Message;
            if (details.Length > 300) details = details[..300] + "...";
            TempData["Err"] = "تعذّر إنشاء ملف PDF. التفاصيل: " + details
                              + " — يمكنك استخدام تصدير Excel، أو ضع Cairo-Regular.ttf وCairo-Bold.ttf في wwwroot/fonts.";
            return RedirectToPage(new { yearId = YearId, classId, type = Type, periodId = PeriodId, month = Month });
        }
    }
}
