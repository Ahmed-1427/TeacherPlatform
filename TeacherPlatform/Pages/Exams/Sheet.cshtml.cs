using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Exams;

public class SheetModel : PageModel
{
    private readonly ExamService _exams;
    public SheetModel(ExamService exams) => _exams = exams;

    public ExamSheet Sheet { get; private set; } = null!;
    public string? Error { get; private set; }
    /// <summary>What the teacher typed, kept when validation fails so nothing is lost.</summary>
    public Dictionary<int, string> Posted { get; private set; } = new();

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var sheet = await _exams.GetSheetAsync(User.GetTeacherId(), id);
        if (sheet == null) return NotFound();
        Sheet = sheet;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, Dictionary<int, string>? grade)
    {
        var teacherId = User.GetTeacherId();
        var result = await _exams.SaveGradesAsync(teacherId, id, grade);
        if (result.Ok)
        {
            TempData["Ok"] = "تم حفظ الدرجات.";
            return RedirectToPage(new { id });
        }

        var sheet = await _exams.GetSheetAsync(teacherId, id);
        if (sheet == null) return NotFound();
        Sheet = sheet;
        Posted = grade ?? new();
        Error = result.Error;
        return Page();
    }
}
