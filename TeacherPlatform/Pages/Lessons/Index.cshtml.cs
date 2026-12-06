using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Lessons;

public class IndexModel : PageModel
{
    private readonly LessonService _lessons;
    private readonly StudentService _students;

    public IndexModel(LessonService lessons, StudentService students)
    {
        _lessons = lessons;
        _students = students;
    }

    [BindProperty(SupportsGet = true)] public int? YearId { get; set; }
    [BindProperty(SupportsGet = true)] public int? ClassId { get; set; }

    public Picker Picker { get; private set; } = null!;
    public ClassOption? Selected => Picker.Selected;
    public List<LessonRow> Rows { get; private set; } = new();

    public async Task OnGetAsync()
    {
        var teacherId = User.GetTeacherId();
        var options = await _students.GetClassOptionsAsync(teacherId);
        Picker = ClassPicker.Resolve(options, YearId, ClassId);
        if (Selected != null)
            Rows = await _lessons.ListAsync(teacherId, Selected.Id);
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, int classId)
    {
        var (result, removed) = await _lessons.DeleteAsync(User.GetTeacherId(), id);
        if (result.Ok)
            TempData["Ok"] = removed > 0
                ? $"تم حذف الدرس و{removed} سجل حضور مرتبط به، وتم تحديث إحصائيات الحضور."
                : "تم حذف الدرس.";
        else
            TempData["Err"] = result.Error;
        return RedirectToPage(new { classId });
    }
}
