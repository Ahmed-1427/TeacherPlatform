using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Exams;

public class EditModel : PageModel
{
    private readonly ExamService _exams;
    private readonly StudentService _students;

    public EditModel(ExamService exams, StudentService students)
    {
        _exams = exams;
        _students = students;
    }

    [BindProperty] public InputModel Input { get; set; } = new();
    [BindProperty(SupportsGet = true)] public int? ClassId { get; set; }

    public bool IsEdit { get; private set; }
    public string ClassName { get; private set; } = "";

    public class InputModel
    {
        [Required(ErrorMessage = "اسم الامتحان مطلوب")]
        [StringLength(120, ErrorMessage = "الاسم طويل جداً")]
        [Display(Name = "اسم الامتحان")]
        public string Name { get; set; } = "";

        [Required(ErrorMessage = "الدرجة العظمى مطلوبة")]
        [Range(0.01, 10000, ErrorMessage = "الدرجة العظمى يجب أن تكون أكبر من صفر")]
        [Display(Name = "الدرجة العظمى")]
        public decimal? MaxGrade { get; set; }

        [Required(ErrorMessage = "تاريخ الامتحان مطلوب")]
        [DataType(DataType.Date)]
        [Display(Name = "تاريخ الامتحان")]
        public DateOnly? Date { get; set; }
    }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        if (id.HasValue)
        {
            var e = await _exams.GetOwnedAsync(User.GetTeacherId(), id.Value);
            if (e == null) return NotFound();
            ClassId = e.ClassGroupId;
            Input = new InputModel { Name = e.Name, MaxGrade = e.MaxGrade, Date = e.ExamDate };
        }
        else
        {
            Input.Date = DateOnly.FromDateTime(DateTime.Today);
        }
        return await PrepareAsync(id);
    }

    public async Task<IActionResult> OnPostAsync(int? id)
    {
        var teacherId = User.GetTeacherId();
        if (id.HasValue)
        {
            var e = await _exams.GetOwnedAsync(teacherId, id.Value);
            if (e == null) return NotFound();
            ClassId = e.ClassGroupId;
        }
        if (!ModelState.IsValid) return await PrepareAsync(id);

        if (id.HasValue)
        {
            var r = await _exams.UpdateAsync(teacherId, id.Value, Input.Name, Input.MaxGrade, Input.Date);
            if (!r.Ok) { ModelState.AddModelError("", r.Error!); return await PrepareAsync(id); }
            TempData["Ok"] = "تم حفظ الامتحان.";
            return RedirectToPage("Index", new { classId = ClassId });
        }

        if (ClassId is not int classId) return NotFound();
        var add = await _exams.AddAsync(teacherId, classId, Input.Name, Input.MaxGrade, Input.Date);
        if (!add.Ok) { ModelState.AddModelError("", add.Error!); return await PrepareAsync(id); }
        TempData["Ok"] = "تمت إضافة الامتحان.";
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
