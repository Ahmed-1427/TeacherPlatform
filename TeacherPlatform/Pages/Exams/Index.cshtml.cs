using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Exams;

public class IndexModel : PageModel
{
    private readonly ExamService _exams;
    private readonly StudentService _students;

    public IndexModel(ExamService exams, StudentService students)
    {
        _exams = exams;
        _students = students;
    }

    [BindProperty(SupportsGet = true)] public int? YearId { get; set; }
    [BindProperty(SupportsGet = true)] public int? ClassId { get; set; }

    public Picker Picker { get; private set; } = null!;
    public ClassOption? Selected => Picker.Selected;
    public List<ExamRow> Rows { get; private set; } = new();

    public async Task OnGetAsync()
    {
        var teacherId = User.GetTeacherId();
        var options = await _students.GetClassOptionsAsync(teacherId);
        Picker = ClassPicker.Resolve(options, YearId, ClassId);
        if (Selected != null)
            Rows = await _exams.ListAsync(teacherId, Selected.Id);
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, int classId)
    {
        var (result, removed) = await _exams.DeleteAsync(User.GetTeacherId(), id);
        if (result.Ok) TempData["Ok"] = removed > 0 ? $"تم حذف الامتحان ودرجاته ({removed})." : "تم حذف الامتحان.";
        else TempData["Err"] = result.Error;
        return RedirectToPage(new { classId });
    }
}
