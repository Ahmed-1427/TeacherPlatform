using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Assignments;

public class IndexModel : PageModel
{
    private readonly HomeworkService _homework;
    private readonly StudentService _students;

    public IndexModel(HomeworkService homework, StudentService students)
    {
        _homework = homework;
        _students = students;
    }

    [BindProperty(SupportsGet = true)] public int? YearId { get; set; }
    [BindProperty(SupportsGet = true)] public int? ClassId { get; set; }

    public Picker Picker { get; private set; } = null!;
    public ClassOption? Selected => Picker.Selected;
    public List<HomeworkRow> Rows { get; private set; } = new();

    public async Task OnGetAsync()
    {
        var teacherId = User.GetTeacherId();
        var options = await _students.GetClassOptionsAsync(teacherId);
        Picker = ClassPicker.Resolve(options, YearId, ClassId);
        if (Selected != null)
            Rows = await _homework.ListAsync(teacherId, Selected.Id);
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, int classId)
    {
        var (result, removed) = await _homework.DeleteAsync(User.GetTeacherId(), id);
        if (result.Ok) TempData["Ok"] = removed > 0 ? $"تم حذف الواجب وسجلات تسليمه ({removed})." : "تم حذف الواجب.";
        else TempData["Err"] = result.Error;
        return RedirectToPage(new { classId });
    }
}
