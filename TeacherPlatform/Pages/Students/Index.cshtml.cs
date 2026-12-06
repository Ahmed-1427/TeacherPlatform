using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Students;

public class IndexModel : PageModel
{
    private readonly StudentService _students;
    public IndexModel(StudentService students) => _students = students;

    [BindProperty(SupportsGet = true)] public int? YearId { get; set; }
    [BindProperty(SupportsGet = true)] public int? ClassId { get; set; }
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }

    public Picker Picker { get; private set; } = null!;
    public ClassOption? Selected => Picker.Selected;
    public List<StudentRow> Rows { get; private set; } = new();
    public bool IsSearch => !string.IsNullOrWhiteSpace(Q);

    public async Task OnGetAsync()
    {
        var teacherId = User.GetTeacherId();
        var options = await _students.GetClassOptionsAsync(teacherId);
        Picker = ClassPicker.Resolve(options, YearId, ClassId);

        if (Selected != null)
            Rows = await _students.ListAsync(teacherId, Selected.Id, Q);
    }

    public async Task<IActionResult> OnPostDeleteSelectedAsync(int classId, int[] ids)
    {
        if (ids.Length == 0)
        {
            TempData["Err"] = "حدّد طالباً واحداً على الأقل.";
            return RedirectToPage(new { classId });
        }
        var n = await _students.DeleteAsync(User.GetTeacherId(), ids);
        TempData["Ok"] = $"تم حذف {n} طالب.";
        return RedirectToPage(new { classId });
    }

    public async Task<IActionResult> OnPostDeleteAllAsync(int classId)
    {
        var n = await _students.DeleteAllInClassAsync(User.GetTeacherId(), classId);
        TempData["Ok"] = $"تم حذف {n} طالب من المجموعة.";
        return RedirectToPage(new { classId });
    }
}
