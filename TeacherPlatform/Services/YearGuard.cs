using Microsoft.EntityFrameworkCore;
using TeacherPlatform.Data;

namespace TeacherPlatform.Services;

public static class YearGuard
{
    /// <summary>Checks the group belongs to the teacher and (when a date is given) that the date
    /// falls inside the group's academic year.</summary>
    public static async Task<Result> CheckDateAsync(AppDbContext db, int teacherId, int classId, DateOnly? date)
    {
        var year = await db.Classes
            .Where(c => c.Id == classId && c.TeacherId == teacherId)
            .Select(c => c.AcademicYear).FirstOrDefaultAsync();
        if (year == null) return Result.Fail("المجموعة غير موجودة.");

        if (date is DateOnly d && (d < year.StartDate || d > year.EndDate))
            return Result.Fail("التاريخ يجب أن يقع داخل السنة الدراسية ("
                               + year.StartDate.ToString("yyyy-MM-dd") + " إلى " + year.EndDate.ToString("yyyy-MM-dd") + ").");
        return Result.Success();
    }
}
