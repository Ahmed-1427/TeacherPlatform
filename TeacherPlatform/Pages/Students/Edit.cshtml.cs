using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Students;

public class EditModel : PageModel
{
    private readonly StudentService _students;
    public EditModel(StudentService students) => _students = students;

    [BindProperty] public InputModel Input { get; set; } = new();
    [BindProperty(SupportsGet = true)] public int? ClassId { get; set; }

    public bool IsEdit { get; private set; }
    public string ClassName { get; private set; } = "";
    public string Code { get; private set; } = "";
    public DateOnly? YearStart { get; private set; }
    public DateOnly? YearEnd { get; private set; }

    public class InputModel
    {
        [Required(ErrorMessage = "اسم الطالب مطلوب")]
        [StringLength(120, ErrorMessage = "الاسم طويل جداً")]
        [Display(Name = "اسم الطالب")]
        public string Name { get; set; } = "";

        [StringLength(40)]
        [Display(Name = "هاتف ولي الأمر (اختياري)")]
        public string? GuardianContact { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "تاريخ الانضمام للمجموعة")]
        public DateOnly? JoinDate { get; set; }
    }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        var teacherId = User.GetTeacherId();
        DateOnly? join = null;
        if (id.HasValue)
        {
            var s = await _students.GetOwnedStudentAsync(teacherId, id.Value);
            if (s == null) return NotFound();
            Input = new InputModel { Name = s.FullName, GuardianContact = s.GuardianContact };
            Code = s.Code;
            ClassId = await _students.GetActiveClassIdAsync(s.Id);
            join = await _students.GetActiveJoinDateAsync(s.Id);
        }

        var page = await PrepareAsync(id);
        // Default = start of the academic year (also for old records that have no date).
        Input.JoinDate = join is DateOnly d && d != DateOnly.MinValue ? d : YearStart;
        return page;
    }

    public async Task<IActionResult> OnPostAsync(int? id)
    {
        var teacherId = User.GetTeacherId();
        if (id.HasValue) ClassId = await _students.GetActiveClassIdAsync(id.Value);
        if (!ModelState.IsValid) return await PrepareAsync(id);

        if (id.HasValue)
        {
            var r = await _students.UpdateAsync(teacherId, id.Value, Input.Name, Input.GuardianContact, Input.JoinDate);
            if (!r.Ok) { ModelState.AddModelError("", r.Error!); return await PrepareAsync(id); }
            TempData["Ok"] = "تم تحديث بيانات الطالب.";
            return RedirectToPage("Index", new { classId = ClassId });
        }

        if (ClassId is not int classId) return NotFound();
        var add = await _students.AddAsync(teacherId, classId, Input.Name, Input.GuardianContact, Input.JoinDate);
        if (!add.Ok) { ModelState.AddModelError("", add.Error!); return await PrepareAsync(id); }
        TempData["Ok"] = "تمت إضافة الطالب.";
        return RedirectToPage("Index", new { classId });
    }

    private async Task<IActionResult> PrepareAsync(int? id)
    {
        IsEdit = id.HasValue;
        if (id.HasValue && Code == "")
        {
            var s = await _students.GetOwnedStudentAsync(User.GetTeacherId(), id.Value);
            if (s != null) Code = s.Code;
        }
        if (ClassId is int c)
        {
            ClassName = await _students.GetClassNameAsync(User.GetTeacherId(), c) ?? "";
            var range = await _students.GetYearRangeAsync(User.GetTeacherId(), c);
            YearStart = range?.Start;
            YearEnd = range?.End;
        }
        if (!IsEdit && string.IsNullOrEmpty(ClassName)) return NotFound();   // adding needs a valid group
        return Page();
    }
}
