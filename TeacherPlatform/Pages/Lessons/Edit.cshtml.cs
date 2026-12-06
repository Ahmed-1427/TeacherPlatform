using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Lessons;

public class EditModel : PageModel
{
    private readonly LessonService _lessons;
    private readonly StudentService _students;

    public EditModel(LessonService lessons, StudentService students)
    {
        _lessons = lessons;
        _students = students;
    }

    [BindProperty] public InputModel Input { get; set; } = new();
    [BindProperty(SupportsGet = true)] public int? ClassId { get; set; }

    public bool IsEdit { get; private set; }
    public string ClassName { get; private set; } = "";

    public class InputModel
    {
        [Required(ErrorMessage = "اسم الدرس مطلوب")]
        [StringLength(120, ErrorMessage = "الاسم طويل جداً")]
        [Display(Name = "اسم الدرس")]
        public string Title { get; set; } = "";

        [Required(ErrorMessage = "تاريخ الدرس مطلوب")]
        [DataType(DataType.Date)]
        [Display(Name = "تاريخ الدرس")]
        public DateOnly? Date { get; set; }
    }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        if (id.HasValue)
        {
            var lesson = await _lessons.GetOwnedAsync(User.GetTeacherId(), id.Value);
            if (lesson == null) return NotFound();
            ClassId = lesson.ClassGroupId;
            Input = new InputModel { Title = lesson.Title ?? "", Date = lesson.LessonDate };
        }
        else
        {
            Input.Date = DateOnly.FromDateTime(DateTime.Today);
        }
        return await PrepareAsync(id);
    }

    public async Task<IActionResult> OnPostAsync(int? id)
    {
        if (!ModelState.IsValid) return await PrepareAsync(id);
        var teacherId = User.GetTeacherId();

        if (id.HasValue)
        {
            var lesson = await _lessons.GetOwnedAsync(teacherId, id.Value);
            if (lesson == null) return NotFound();
            ClassId = lesson.ClassGroupId;

            var r = await _lessons.UpdateAsync(teacherId, id.Value, Input.Title, Input.Date);
            if (!r.Ok) { ModelState.AddModelError("", r.Error!); return await PrepareAsync(id); }
            TempData["Ok"] = "تم حفظ الدرس.";
            return RedirectToPage("Index", new { classId = ClassId });
        }

        if (ClassId is not int classId) return NotFound();
        var add = await _lessons.AddAsync(teacherId, classId, Input.Title, Input.Date);
        if (!add.Ok) { ModelState.AddModelError("", add.Error!); return await PrepareAsync(id); }
        TempData["Ok"] = "تمت إضافة الدرس.";
        return RedirectToPage("Index", new { classId });
    }

    private async Task<IActionResult> PrepareAsync(int? id)
    {
        IsEdit = id.HasValue;
        if (ClassId is int c)
            ClassName = await _students.GetClassNameAsync(User.GetTeacherId(), c) ?? "";
        if (string.IsNullOrEmpty(ClassName)) return NotFound();
        return Page();
    }
}
