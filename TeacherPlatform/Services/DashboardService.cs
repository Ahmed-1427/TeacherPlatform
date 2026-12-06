using TeacherPlatform.Data;

namespace TeacherPlatform.Services;

public record GroupStat(int ClassId, string Name, int Students, decimal? Attendance, decimal? Overall, int Unpaid);
public record LowAttendance(int StudentId, int ClassId, string Name, string ClassName, decimal Attendance);
public record DashboardData(int YearId, string YearLabel, bool IsCurrent, List<YearOption> Years,
                            int Month, int Groups, int Students, decimal? Attendance, int Unpaid,
                            List<GroupStat> Rows, List<LowAttendance> Low);

/// <summary>
/// Numbers for the dashboard for one academic year (the current one by default).
/// Current year: active students only. Past year: everyone who was in the group that year.
/// </summary>
public class DashboardService
{
    private const decimal LowAttendanceLimit = 75;
    private const int MinLessonsForAlert = 3;      // do not warn about a student who has only 1 or 2 records

    private readonly SetupService _setup;
    private readonly StudentService _students;
    private readonly PerformanceService _perf;
    private readonly FeesService _fees;

    public DashboardService(SetupService setup, StudentService students, PerformanceService perf, FeesService fees)
    {
        _setup = setup;
        _students = students;
        _perf = perf;
        _fees = fees;
    }

    public async Task<DashboardData?> GetAsync(int teacherId, int? yearId)
    {
        var allYears = (await _setup.GetYearsAsync()).OrderByDescending(y => y.StartDate).ToList();
        if (allYears.Count == 0) return null;
        var year = allYears.FirstOrDefault(y => y.Id == yearId)
                   ?? allYears.FirstOrDefault(y => y.IsCurrent)
                   ?? allYears[0];
        var years = allYears.Select(y => new YearOption(y.Id, y.Label, y.IsCurrent)).ToList();

        var groups = (await _students.GetClassOptionsAsync(teacherId)).Where(o => o.YearId == year.Id).ToList();

        var today = DateOnly.FromDateTime(DateTime.Today);
        var month = year.IsCurrent ? Months.Default(today)         // the current month
                  : year.EndDate < today ? 5                        // a finished year: its last month
                  : 8;                                              // a future year: its first month

        var rows = new List<GroupStat>();
        var low = new List<LowAttendance>();
        int students = 0, present = 0, recorded = 0, unpaid = 0;

        foreach (var g in groups)
        {
            var perf = await _perf.ComputeAsync(teacherId, g.Id, null, null);
            var counted = year.IsCurrent ? perf.Where(r => r.Status == EnrollmentStatus.Active).ToList() : perf;

            var gPresent = counted.Sum(r => r.Present);
            var gRecorded = counted.Sum(r => r.AttTotal);
            decimal? attendance = gRecorded > 0 ? Math.Round(gPresent * 100m / gRecorded, 1) : null;

            var overalls = counted.Where(r => r.Overall != null).Select(r => r.Overall!.Value).ToList();
            decimal? overall = overalls.Count > 0 ? Math.Round(overalls.Average(), 1) : null;

            var sheet = await _fees.GetSheetAsync(teacherId, g.Id, month);
            var groupUnpaid = sheet?.Unpaid ?? 0;

            rows.Add(new GroupStat(g.Id, g.Name, counted.Count, attendance, overall, groupUnpaid));
            low.AddRange(counted
                .Where(r => r.AttTotal >= MinLessonsForAlert && r.Attendance != null && r.Attendance < LowAttendanceLimit)
                .Select(r => new LowAttendance(r.StudentId, g.Id, r.Name, g.Name, r.Attendance!.Value)));

            students += counted.Count;
            present += gPresent;
            recorded += gRecorded;
            unpaid += groupUnpaid;
        }

        decimal? total = recorded > 0 ? Math.Round(present * 100m / recorded, 1) : null;
        return new DashboardData(year.Id, year.Label, year.IsCurrent, years, month, groups.Count, students, total, unpaid,
            rows, low.OrderBy(l => l.Attendance).Take(8).ToList());
    }
}
