using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Data;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Classes;

public class DetailsModel : PageModel
{
    private readonly ClassService _classes;
    public DetailsModel(ClassService classes) => _classes = classes;

    public ClassGroup Class { get; private set; } = null!;
    public ClassCounts Counts { get; private set; } = new(0, 0, 0);

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var c = await _classes.GetOwnedAsync(User.GetTeacherId(), id);
        if (c == null) return NotFound();
        Class = c;
        Counts = await _classes.CountsAsync(id);
        return Page();
    }

    public async Task<IActionResult> OnPostAddSlotAsync(int id, string? day, string? start, string? end)
    {
        if (!Enum.TryParse<DayOfWeek>(day, out var d) ||
            !TimeOnly.TryParse(start, out var s) ||
            !TimeOnly.TryParse(end, out var e))
        {
            TempData["Err"] = "اختر اليوم واكتب وقتاً صحيحاً.";
            return RedirectToPage(new { id });
        }

        var r = await _classes.AddSlotAsync(User.GetTeacherId(), id, d, s, e);
        if (r.Ok) TempData["Ok"] = "تمت إضافة الموعد."; else TempData["Err"] = r.Error;
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostDeleteSlotAsync(int id, int slotId)
    {
        var r = await _classes.DeleteSlotAsync(User.GetTeacherId(), id, slotId);
        if (r.Ok) TempData["Ok"] = "تم حذف الموعد."; else TempData["Err"] = r.Error;
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        var r = await _classes.DeleteAsync(User.GetTeacherId(), id);
        if (!r.Ok)
        {
            TempData["Err"] = r.Error;
            return RedirectToPage(new { id });
        }
        TempData["Ok"] = "تم حذف المجموعة.";
        return RedirectToPage("Index");
    }
}
