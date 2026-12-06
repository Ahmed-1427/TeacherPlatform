using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Students;

public class GroupModel : PageModel
{
    private readonly StudentService _students;
    public GroupModel(StudentService students) => _students = students;

    [BindProperty(SupportsGet = true)] public int ClassId { get; set; }
    [BindProperty] public string? Names { get; set; }

    public string ClassName { get; private set; } = "";
    public string? Error { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var name = await _students.GetClassNameAsync(User.GetTeacherId(), ClassId);
        if (name == null) return NotFound();
        ClassName = name;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var teacherId = User.GetTeacherId();
        var name = await _students.GetClassNameAsync(teacherId, ClassId);
        if (name == null) return NotFound();
        ClassName = name;

        var (result, count) = await _students.AddGroupAsync(teacherId, ClassId, Names);
        if (!result.Ok) { Error = result.Error; return Page(); }

        TempData["Ok"] = $"تمت إضافة {count} طالب.";
        return RedirectToPage("Index", new { classId = ClassId });
    }
}
