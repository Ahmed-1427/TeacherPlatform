using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages;

public class IndexModel : PageModel
{
    private readonly DashboardService _dashboard;
    public IndexModel(DashboardService dashboard) => _dashboard = dashboard;

    [BindProperty(SupportsGet = true)] public int? YearId { get; set; }

    public DashboardData? Data { get; private set; }

    public async Task OnGetAsync()
    {
        Data = await _dashboard.GetAsync(User.GetTeacherId(), YearId);
    }
}
