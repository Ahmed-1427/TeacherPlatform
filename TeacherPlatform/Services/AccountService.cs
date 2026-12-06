using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using TeacherPlatform.Data;

namespace TeacherPlatform.Services;

public enum AuthResult { Ok, Invalid, Locked }

public class AccountService
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan LockDuration = TimeSpan.FromMinutes(15);

    private readonly AppDbContext _db;
    public AccountService(AppDbContext db) => _db = db;

    public Task<bool> AnyTeacherAsync() => _db.Teachers.AnyAsync();

    /// <summary>
    /// First-run setup. Works only while the Teachers table is empty, so nobody can
    /// create a second account later. Returns the recovery code (shown once, stored hashed).
    /// </summary>
    public async Task<(Teacher Teacher, string RecoveryCode)?> CreateFirstTeacherAsync(
        string name, string email, string username, string password)
    {
        if (await _db.Teachers.AnyAsync()) return null;

        var code = PasswordService.NewRecoveryCode();
        var teacher = new Teacher
        {
            Name = name.Trim(),
            Email = email.Trim(),
            Username = username.Trim(),
            PasswordHash = PasswordService.Hash(password),
            RecoveryCodeHash = PasswordService.Hash(PasswordService.NormalizeRecoveryCode(code))
        };
        _db.Teachers.Add(teacher);
        await _db.SaveChangesAsync();
        return (teacher, code);
    }

    public async Task<(AuthResult Result, Teacher? Teacher)> LoginAsync(string userOrEmail, string password)
    {
        var key = userOrEmail.Trim();
        var teacher = await _db.Teachers.FirstOrDefaultAsync(t => t.Username == key || t.Email == key);

        if (teacher is null)
        {
            PasswordService.Verify(password, PasswordService.DummyHash); // same cost as a real check
            return (AuthResult.Invalid, null);
        }

        if (IsLocked(teacher)) return (AuthResult.Locked, null);

        if (!PasswordService.Verify(password, teacher.PasswordHash))
        {
            teacher.FailedLoginCount++;
            var locked = RegisterFailure(teacher, teacher.FailedLoginCount);
            await _db.SaveChangesAsync();
            return (locked ? AuthResult.Locked : AuthResult.Invalid, null);
        }

        teacher.FailedLoginCount = 0;
        teacher.LockedUntil = null;
        await _db.SaveChangesAsync();
        return (AuthResult.Ok, teacher);
    }

    /// <summary>Resets the password using the recovery code. The old code is burned and a new one is issued.</summary>
    public async Task<(AuthResult Result, string? NewRecoveryCode)> ResetPasswordAsync(
        string username, string recoveryCode, string newPassword)
    {
        var key = username.Trim();
        var teacher = await _db.Teachers.FirstOrDefaultAsync(t => t.Username == key);
        var normalized = PasswordService.NormalizeRecoveryCode(recoveryCode);

        if (teacher is null)
        {
            PasswordService.Verify(normalized, PasswordService.DummyHash);
            return (AuthResult.Invalid, null);
        }

        if (IsLocked(teacher)) return (AuthResult.Locked, null);

        if (!PasswordService.Verify(normalized, teacher.RecoveryCodeHash))
        {
            teacher.FailedRecoveryCount++;
            var locked = RegisterFailure(teacher, teacher.FailedRecoveryCount);
            await _db.SaveChangesAsync();
            return (locked ? AuthResult.Locked : AuthResult.Invalid, null);
        }

        var newCode = PasswordService.NewRecoveryCode();
        teacher.PasswordHash = PasswordService.Hash(newPassword);
        teacher.RecoveryCodeHash = PasswordService.Hash(PasswordService.NormalizeRecoveryCode(newCode));
        teacher.FailedLoginCount = 0;
        teacher.FailedRecoveryCount = 0;
        teacher.LockedUntil = null;
        await _db.SaveChangesAsync();
        return (AuthResult.Ok, newCode);
    }

    public static Task SignInAsync(HttpContext http, Teacher teacher, bool remember = false)
    {
        var identity = new ClaimsIdentity(new[]
        {
        new Claim(ClaimTypes.NameIdentifier, teacher.Id.ToString()),
        new Claim(ClaimTypes.Name, teacher.Name)
    }, CookieAuthenticationDefaults.AuthenticationScheme);

        var props = new AuthenticationProperties { IsPersistent = remember };
        if (remember) props.ExpiresUtc = DateTimeOffset.UtcNow.AddDays(14);

        return http.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity), props);
    }

    private static bool IsLocked(Teacher t) => t.LockedUntil.HasValue && t.LockedUntil > DateTime.UtcNow;

    // Returns true when this failure triggers the temporary lock.
    private static bool RegisterFailure(Teacher t, int failures)
    {
        if (failures < MaxAttempts) return false;
        t.LockedUntil = DateTime.UtcNow.Add(LockDuration);
        t.FailedLoginCount = 0;
        t.FailedRecoveryCount = 0;
        return true;
    }
}
