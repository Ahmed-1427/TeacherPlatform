using Microsoft.AspNetCore.Mvc;
using TeacherPlatform.Data;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Students;

public class PromoteModel : PageModel
{
    private readonly StudentService _students;
    public PromoteModel(StudentService students) => _students = students;

    [BindProperty(SupportsGet = true)] public int ClassId { get; set; }

    public PromotionInfo Info { get; private set; } = null!;
    public List<StudentRow> Rows { get; private set; } = new();

    public async Task<IActionResult> OnGetAsync()
    {
        var teacherId = User.GetTeacherId();
        var info = await _students.GetPromotionInfoAsync(teacherId, ClassId);
        if (info == null) return NotFound();
        Info = info;
        Rows = (await _students.ListAsync(teacherId, ClassId, null))
            .Where(r => r.Status == EnrollmentStatus.Active).ToList();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int[] ids, int? toClassId)
    {
        var (result, moved, skipped) = await _students.PromoteAsync(User.GetTeacherId(), ClassId, ids, toClassId);
        if (!result.Ok)
        {
            TempData["Err"] = result.Error;
            return RedirectToPage(new { classId = ClassId });
        }

        TempData["Ok"] = $"تمت ترقية {moved} طالب. سجلاتهم السابقة محفوظة."
                         + (skipped > 0 ? $" وتخطّينا {skipped} لأنهم مسجّلون بالفعل في تلك السنة." : "");
        return RedirectToPage("Index", new { classId = toClassId ?? ClassId });
    }
}
