using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Classes;

public class EditModel : PageModel
{
    private readonly ClassService _classes;
    private readonly SetupService _setup;

    public EditModel(ClassService classes, SetupService setup)
    {
        _classes = classes;
        _setup = setup;
    }

    [BindProperty] public InputModel Input { get; set; } = new();
    [BindProperty(SupportsGet = true)] public int? YearId { get; set; }

    public bool IsEdit { get; private set; }
    public bool LevelLocked { get; private set; }
    public string YearLabel { get; private set; } = "";
    public List<SelectListItem> LevelItems { get; private set; } = new();
    public List<SelectListItem> YearItems { get; private set; } = new();

    public class InputModel
    {
        [Required(ErrorMessage = "اسم المجموعة مطلوب")]
        [StringLength(80)]
        [Display(Name = "اسم المجموعة")]
        public string Name { get; set; } = "";

        [Range(1, int.MaxValue, ErrorMessage = "اختر المستوى")]
        [Display(Name = "المستوى")]
        public int LevelId { get; set; }

        [Display(Name = "السنة الدراسية")]
        public int YearId { get; set; }
    }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        if (id.HasValue)
        {
            var c = await _classes.GetOwnedAsync(User.GetTeacherId(), id.Value);
            if (c == null) return NotFound();
            Input = new InputModel { Name = c.Name, LevelId = c.LevelId, YearId = c.AcademicYearId };
        }
        else
        {
            var current = await _setup.GetCurrentYearAsync();
            Input.YearId = YearId ?? current?.Id ?? 0;
        }
        await LoadListsAsync(id);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id)
    {
        await LoadListsAsync(id);
        if (!ModelState.IsValid) return Page();

        var teacherId = User.GetTeacherId();
        if (id.HasValue)
        {
            var r = await _classes.UpdateAsync(teacherId, id.Value, Input.Name, Input.LevelId);
            if (!r.Ok) { ModelState.AddModelError("", r.Error!); return Page(); }
            TempData["Ok"] = "تم حفظ التعديلات.";
            return RedirectToPage("Details", new { id });
        }

        var (result, newId) = await _classes.CreateAsync(teacherId, Input.Name, Input.LevelId, Input.YearId);
        if (!result.Ok) { ModelState.AddModelError("", result.Error!); return Page(); }
        TempData["Ok"] = "تمت إضافة المجموعة. يمكنك الآن إضافة جدولها.";
        return RedirectToPage("Details", new { id = newId });
    }

    private async Task LoadListsAsync(int? id)
    {
        IsEdit = id.HasValue;
        LevelLocked = id.HasValue && await _classes.HasEnrollmentsAsync(id.Value);

        LevelItems = (await _setup.GetOrderedLevelsAsync())
            .Select(l => new SelectListItem(l.Name, l.Id.ToString())).ToList();

        var years = await _setup.GetYearsAsync();
        YearItems = years.Select(y => new SelectListItem(y.Label, y.Id.ToString())).ToList();
        YearLabel = years.FirstOrDefault(y => y.Id == Input.YearId)?.Label ?? "";
    }
}
