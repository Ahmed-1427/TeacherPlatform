using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Fees;

public class IndexModel : PageModel
{
    private readonly StudentService _students;
    private readonly FeesService _fees;

    public IndexModel(StudentService students, FeesService fees)
    {
        _students = students;
        _fees = fees;
    }

    [BindProperty(SupportsGet = true)] public int? YearId { get; set; }
    [BindProperty(SupportsGet = true)] public int? ClassId { get; set; }
    [BindProperty(SupportsGet = true)] public int? Month { get; set; }
    [BindProperty(SupportsGet = true)] public bool OnlyUnpaid { get; set; }

    public Picker Picker { get; private set; } = null!;
    public ClassOption? Selected => Picker.Selected;
    public int MonthNumber { get; private set; }
    public FeeSheet? Sheet { get; private set; }

    public async Task OnGetAsync()
    {
        var teacherId = User.GetTeacherId();
        var options = await _students.GetClassOptionsAsync(teacherId);
        Picker = ClassPicker.Resolve(options, YearId, ClassId);

        MonthNumber = Month is int m && Months.Order.Contains(m) ? m : Months.Default(DateOnly.FromDateTime(DateTime.Today));
        if (Selected != null)
            Sheet = await _fees.GetSheetAsync(teacherId, Selected.Id, MonthNumber);
    }

    public async Task<IActionResult> OnPostSaveAsync(int classId, int month, bool onlyUnpaid, int[]? shown, int[]? paid)
    {
        var r = await _fees.SaveAsync(User.GetTeacherId(), classId, month, shown, paid);
        if (r.Ok) TempData["Ok"] = "تم حفظ حالة المصروفات.";
        else TempData["Err"] = r.Error;
        return RedirectToPage(new { classId, month, onlyUnpaid });   // reload: unpaid students are back on top
    }
}
