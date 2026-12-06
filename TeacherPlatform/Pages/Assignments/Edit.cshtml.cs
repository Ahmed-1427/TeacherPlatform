using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Assignments;

public class EditModel : PageModel
{
    private readonly HomeworkService _homework;
    private readonly LessonService _lessons;
    private readonly StudentService _students;

    public EditModel(HomeworkService homework, LessonService lessons, StudentService students)
    {
        _homework = homework;
        _lessons = lessons;
        _students = students;
    }

    [BindProperty] public InputModel Input { get; set; } = new();
    [BindProperty(SupportsGet = true)] public int? ClassId { get; set; }
    /// <summary>Optional ?lessonId= from the lessons page ("add homework" next to a lesson).</summary>
    [BindProperty(SupportsGet = true, Name = "lessonId")] public int? PreLesson { get; set; }

    public bool IsEdit { get; private set; }
    public string ClassName { get; private set; } = "";
    public List<SelectListItem> LessonItems { get; private set; } = new();

    public class InputModel
    {
        [Range(1, int.MaxValue, ErrorMessage = "اختر الدرس")]
        [Display(Name = "الدرس")]
        public int LessonId { get; set; }

        [Required(ErrorMessage = "عنوان الواجب مطلوب")]
        [StringLength(120, ErrorMessage = "العنوان طويل جداً")]
        [Display(Name = "عنوان الواجب")]
        public string Title { get; set; } = "";

        [StringLength(500, ErrorMessage = "الوصف طويل جداً")]
        [Display(Name = "الوصف (اختياري)")]
        public string? Description { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "الموعد النهائي (اختياري)")]
        public DateOnly? Deadline { get; set; }
    }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        if (id.HasValue)
        {
            var h = await _homework.GetOwnedAsync(User.GetTeacherId(), id.Value);
            if (h == null) return NotFound();
            ClassId = h.ClassGroupId;
            Input = new InputModel
            {
                LessonId = h.LessonId ?? 0, Title = h.Title, Description = h.Description, Deadline = h.Deadline
            };
        }
        var page = await PrepareAsync(id);
        if (!id.HasValue && Input.LessonId == 0)
            Input.LessonId = LessonItems.Any(i => i.Value == PreLesson?.ToString())
                ? PreLesson!.Value
                : int.TryParse(LessonItems.FirstOrDefault()?.Value, out var first) ? first : 0;
        return page;
    }

    public async Task<IActionResult> OnPostAsync(int? id)
    {
        var teacherId = User.GetTeacherId();
        if (id.HasValue)
        {
            var h = await _homework.GetOwnedAsync(teacherId, id.Value);
            if (h == null) return NotFound();
            ClassId = h.ClassGroupId;
        }
        if (!ModelState.IsValid) return await PrepareAsync(id);

        if (id.HasValue)
        {
            var r = await _homework.UpdateAsync(teacherId, id.Value, Input.LessonId, Input.Title, Input.Description, Input.Deadline);
            if (!r.Ok) { ModelState.AddModelError("", r.Error!); return await PrepareAsync(id); }
            TempData["Ok"] = "تم حفظ الواجب.";
            return RedirectToPage("Index", new { classId = ClassId });
        }

        if (ClassId is not int classId) return NotFound();
        var add = await _homework.AddAsync(teacherId, classId, Input.LessonId, Input.Title, Input.Description, Input.Deadline);
        if (!add.Ok) { ModelState.AddModelError("", add.Error!); return await PrepareAsync(id); }
        TempData["Ok"] = "تمت إضافة الواجب.";
        return RedirectToPage("Index", new { classId });
    }

    private async Task<IActionResult> PrepareAsync(int? id)
    {
        IsEdit = id.HasValue;
        var teacherId = User.GetTeacherId();
        if (ClassId is int c)
        {
            ClassName = await _students.GetClassNameAsync(teacherId, c) ?? "";
            var lessons = await _lessons.ListAsync(teacherId, c);          // newest first
            LessonItems = lessons.Select(l => new SelectListItem(
                "الدرس " + l.Number + " - " + l.Title + " (" + l.Date.ToString("yyyy-MM-dd") + ")",
                l.Id.ToString())).ToList();
        }
        if (string.IsNullOrEmpty(ClassName)) return NotFound();
        return Page();
    }
}
