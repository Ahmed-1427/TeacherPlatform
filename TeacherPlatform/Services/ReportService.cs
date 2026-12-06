using Microsoft.EntityFrameworkCore;
using TeacherPlatform.Data;

namespace TeacherPlatform.Services;

public enum ReportType { Attendance, Performance, Homework, Exams, Ranking, Unpaid }

/// <summary>A report is just a table: the same table is shown on screen and exported to Excel and PDF.</summary>
public record ReportTable(string Title, string Subtitle, List<string> Headers, List<List<string>> Rows, string FileStem);

public static class ReportTypes
{
    public static string Label(ReportType t) => t switch
    {
        ReportType.Attendance => "تقرير الحضور",
        ReportType.Performance => "تقرير أداء الطلبة",
        ReportType.Homework => "تقرير تسليم الواجبات",
        ReportType.Exams => "تقرير درجات الامتحانات",
        ReportType.Ranking => "تقرير ترتيب المجموعة",
        _ => "تقرير غير المسددين"
    };
}

/// <summary>Builds the report tables from the same numbers the other pages use.</summary>
public class ReportService
{
    private readonly AppDbContext _db;
    private readonly StudentService _students;
    private readonly PerformanceService _perf;
    private readonly PeriodService _periods;
    private readonly FeesService _fees;

    public ReportService(AppDbContext db, StudentService students, PerformanceService perf, PeriodService periods, FeesService fees)
    {
        _db = db;
        _students = students;
        _perf = perf;
        _periods = periods;
        _fees = fees;
    }

    public async Task<ReportTable?> BuildAsync(int teacherId, ReportType type, int classId, int? periodId, int? month)
    {
        var group = (await _students.GetClassOptionsAsync(teacherId)).FirstOrDefault(o => o.Id == classId);
        if (group == null) return null;

        var today = DateOnly.FromDateTime(DateTime.Today);
        var title = ReportTypes.Label(type);
        var stem = "report-" + type.ToString().ToLowerInvariant() + "-" + today.ToString("yyyy-MM-dd");

        if (type == ReportType.Unpaid)
            return await UnpaidAsync(teacherId, group, month ?? Months.Default(today), title, stem);

        var period = periodId is int pid ? (await _periods.GetAsync(group.YearId)).FirstOrDefault(p => p.Id == pid) : null;
        var subtitle = group.Name + " · " + group.Year + " · " + (period?.Name ?? "كل السنة");

        // Current year: active students; past year: everyone who was in the group that year.
        var all = await _perf.ComputeAsync(teacherId, classId, period?.Start, period?.End);
        var rows = group.IsCurrentYear ? all.Where(r => r.Status == EnrollmentStatus.Active).ToList() : all;

        switch (type)
        {
            case ReportType.Attendance: return Attendance(rows, title, subtitle, stem);
            case ReportType.Performance: return Performance(rows, title, subtitle, stem);
            case ReportType.Homework: return Homework(rows, title, subtitle, stem);
            case ReportType.Ranking: return Ranking(rows, title, subtitle, stem);
            default: return await ExamsAsync(teacherId, classId, period, rows, title, subtitle, stem);
        }
    }

    // ---------- Attendance (FR-48) ----------
    private static ReportTable Attendance(List<PerfRow> rows, string title, string subtitle, string stem)
    {
        var body = new List<List<string>>();
        var n = 0;
        foreach (var r in rows)
            body.Add(new() { (++n).ToString(), r.Name, r.Present.ToString(), (r.AttTotal - r.Present).ToString(), r.AttTotal.ToString(), P(r.Attendance) });

        var present = rows.Sum(r => r.Present);
        var total = rows.Sum(r => r.AttTotal);
        if (rows.Count > 0)
            body.Add(new() { "", "الإجمالي", present.ToString(), (total - present).ToString(), total.ToString(),
                             total > 0 ? P(Math.Round(present * 100m / total, 1)) : "—" });

        return new ReportTable(title, subtitle,
            new() { "#", "الاسم", "حضر", "غاب", "الدروس المسجلة", "نسبة الحضور" }, body, stem);
    }

    // ---------- Student performance (FR-49) ----------
    private static ReportTable Performance(List<PerfRow> rows, string title, string subtitle, string stem)
    {
        var body = new List<List<string>>();
        var n = 0;
        foreach (var r in rows)
            body.Add(new() { (++n).ToString(), r.Name, P(r.Attendance), P(r.Homework), P(r.Exam), P(r.Overall) });
        return new ReportTable(title, subtitle,
            new() { "#", "الاسم", "الحضور", "تسليم الواجبات", "الامتحانات", "الدرجة الكلية" }, body, stem);
    }

    // ---------- Homework submission (FR-50; homework has no grades) ----------
    private static ReportTable Homework(List<PerfRow> rows, string title, string subtitle, string stem)
    {
        var body = new List<List<string>>();
        var n = 0;
        foreach (var r in rows)
            body.Add(new() { (++n).ToString(), r.Name, r.Submitted.ToString(), (r.HwTotal - r.Submitted).ToString(), r.HwTotal.ToString(), P(r.Homework) });

        var submitted = rows.Sum(r => r.Submitted);
        var total = rows.Sum(r => r.HwTotal);
        if (rows.Count > 0)
            body.Add(new() { "", "الإجمالي", submitted.ToString(), (total - submitted).ToString(), total.ToString(),
                             total > 0 ? P(Math.Round(submitted * 100m / total, 1)) : "—" });

        return new ReportTable(title, subtitle,
            new() { "#", "الاسم", "سلّم", "لم يسلّم", "الواجبات المسجلة", "نسبة التسليم" }, body, stem);
    }

    // ---------- Ranking (FR-52) ----------
    private static ReportTable Ranking(List<PerfRow> rows, string title, string subtitle, string stem)
    {
        var body = PerformanceService.Rank(rows)
            .Select(r => new List<string> { r.Rank?.ToString() ?? "—", r.Row.Name, P(r.Row.Attendance), P(r.Row.Homework), P(r.Row.Exam), P(r.Row.Overall) })
            .ToList();
        return new ReportTable(title, subtitle,
            new() { "الترتيب", "الاسم", "الحضور", "تسليم الواجبات", "الامتحانات", "الدرجة الكلية" }, body, stem);
    }

    // ---------- Exam grades (FR-51): one column per exam ----------
    private async Task<ReportTable> ExamsAsync(int teacherId, int classId, PeriodOption? period, List<PerfRow> rows,
                                               string title, string subtitle, string stem)
    {
        var f = period?.Start ?? DateOnly.MinValue;
        var t = period?.End ?? DateOnly.MaxValue;

        var examQuery = _db.Exams.AsNoTracking().Where(e => e.ClassGroupId == classId && e.ClassGroup.TeacherId == teacherId);
        if (period != null) examQuery = examQuery.Where(e => e.ExamDate != null && e.ExamDate >= f && e.ExamDate <= t);
        var exams = await examQuery.OrderBy(e => e.ExamDate).ThenBy(e => e.Id)
            .Select(e => new { e.Id, e.Name, e.MaxGrade }).ToListAsync();

        var examIds = exams.Select(e => e.Id).ToList();
        var grades = await _db.ExamGrades.AsNoTracking()
            .Where(g => examIds.Contains(g.ExamId) && g.Grade != null)
            .Select(g => new { g.ExamId, g.EnrollmentId, g.Grade }).ToListAsync();
        var byKey = grades.ToDictionary(g => (g.ExamId, g.EnrollmentId), g => g.Grade!.Value);

        var headers = new List<string> { "#", "الاسم" };
        headers.AddRange(exams.Select(e => e.Name + " (من " + e.MaxGrade.ToString("0.##") + ")"));
        headers.Add("متوسط الامتحانات");

        var body = new List<List<string>>();
        var n = 0;
        foreach (var r in rows)
        {
            var line = new List<string> { (++n).ToString(), r.Name };
            foreach (var e in exams)
                line.Add(byKey.TryGetValue((e.Id, r.EnrollmentId), out var g) ? g.ToString("0.##") : "—");
            line.Add(P(r.Exam));
            body.Add(line);
        }
        return new ReportTable(title, subtitle, headers, body, stem);
    }

    // ---------- Unpaid students (FR-59) ----------
    private async Task<ReportTable?> UnpaidAsync(int teacherId, ClassOption group, int month, string title, string stem)
    {
        var sheet = await _fees.GetSheetAsync(teacherId, group.Id, month);
        if (sheet == null) return null;

        var unpaid = sheet.Rows.Where(r => !r.Paid).ToList();
        var ids = unpaid.Select(r => r.StudentId).ToList();
        var phones = await _db.Students.AsNoTracking().Where(s => ids.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => s.GuardianContact);

        var body = new List<List<string>>();
        var n = 0;
        foreach (var r in unpaid)
            body.Add(new() { (++n).ToString(), r.Name, phones.TryGetValue(r.StudentId, out var p) && !string.IsNullOrWhiteSpace(p) ? p! : "—" });

        var subtitle = group.Name + " · " + group.Year + " · شهر " + Months.Name(month)
                       + " · غير مسدد " + sheet.Unpaid + " · مسدد " + sheet.Paid;
        return new ReportTable(title, subtitle, new() { "#", "الاسم", "هاتف ولي الأمر" }, body, stem + "-" + month);
    }

    private static string P(decimal? v) => v == null ? "—" : v.Value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%";
}
