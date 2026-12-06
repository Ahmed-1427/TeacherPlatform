using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Assignments;

public class SheetModel : PageModel
{
    private readonly HomeworkService _homework;
    public SheetModel(HomeworkService homework) => _homework = homework;

    public HwSheet Sheet { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var sheet = await _homework.GetSheetAsync(User.GetTeacherId(), id);
        if (sheet == null) return NotFound();
        Sheet = sheet;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, int[]? submitted)
    {
        var result = await _homework.SaveSheetAsync(User.GetTeacherId(), id, submitted);
        if (result.Ok) TempData["Ok"] = "تم حفظ حالة التسليم.";
        else TempData["Err"] = result.Error;
        return RedirectToPage(new { id });
    }
}
