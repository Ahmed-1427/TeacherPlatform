using System.Security.Claims;

namespace TeacherPlatform.Services;

public record Result(bool Ok, string? Error = null)
{
    public static Result Success() => new(true);
    public static Result Fail(string error) => new(false, error);
}

public static class UserExtensions
{
    /// <summary>The logged-in teacher's id (stored in the auth cookie at login).</summary>
    public static int GetTeacherId(this ClaimsPrincipal user) =>
        int.Parse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value
                  ?? throw new InvalidOperationException("Not signed in"));
}

public static class ArabicText
{
    public static readonly DayOfWeek[] SchoolDays =
    {
        DayOfWeek.Saturday, DayOfWeek.Sunday, DayOfWeek.Monday,
        DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday
    };

    public static string Day(DayOfWeek d) => d switch
    {
        DayOfWeek.Saturday => "السبت",
        DayOfWeek.Sunday => "الأحد",
        DayOfWeek.Monday => "الاثنين",
        DayOfWeek.Tuesday => "الثلاثاء",
        DayOfWeek.Wednesday => "الأربعاء",
        DayOfWeek.Thursday => "الخميس",
        _ => "الجمعة"
    };
}
