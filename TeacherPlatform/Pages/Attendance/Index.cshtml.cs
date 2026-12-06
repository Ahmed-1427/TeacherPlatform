using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Attendance;

public class IndexModel : PageModel
{
    private readonly LessonService _lessons;
    private readonly StudentService _students;
    private readonly AttendanceService _attendance;

    public IndexModel(LessonService lessons, StudentService students, AttendanceService attendance)
    {
        _lessons = lessons;
        _students = students;
        _attendance = attendance;
    }

    [BindProperty(SupportsGet = true)] public int? YearId { get; set; }
    [BindProperty(SupportsGet = true)] public int? ClassId { get; set; }
    [BindProperty(SupportsGet = true)] public int? LessonId { get; set; }

    public Picker Picker { get; private set; } = null!;
    public ClassOption? Selected => Picker.Selected;
    public List<LessonRow> Lessons { get; private set; } = new();
    public Sheet? Sheet { get; private set; }

    public async Task OnGetAsync()
    {
        var teacherId = User.GetTeacherId();
        var options = await _students.GetClassOptionsAsync(teacherId);
        Picker = ClassPicker.Resolve(options, YearId, ClassId);
        if (Selected == null) return;

        Lessons = await _lessons.ListAsync(teacherId, Selected.Id);   // newest first
        var lesson = Lessons.FirstOrDefault(l => l.Id == LessonId) ?? Lessons.FirstOrDefault();
        if (lesson != null)
            Sheet = await _attendance.GetSheetAsync(teacherId, lesson.Id);
    }

    public async Task<IActionResult> OnPostAsync(int classId, int lessonId, Dictionary<int, string>? status)
    {
        var result = await _attendance.SaveAsync(User.GetTeacherId(), lessonId, status);
        if (result.Ok) TempData["Ok"] = "تم حفظ الحضور.";
        else TempData["Err"] = result.Error;
        return RedirectToPage(new { classId, lessonId });
    }
}
