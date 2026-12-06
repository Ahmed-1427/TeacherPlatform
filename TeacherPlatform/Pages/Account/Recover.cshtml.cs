using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Account;

[AllowAnonymous]
public class RecoverModel : PageModel
{
    private readonly AccountService _accounts;
    public RecoverModel(AccountService accounts) => _accounts = accounts;

    [BindProperty] public InputModel Input { get; set; } = new();
    public string? Error { get; set; }
    public string? NewRecoveryCode { get; set; }

    public class InputModel
    {
        [Required(ErrorMessage = "اسم المستخدم مطلوب")]
        [Display(Name = "اسم المستخدم")]
        public string Username { get; set; } = "";

        [Required(ErrorMessage = "كود الاسترداد مطلوب")]
        [Display(Name = "كود الاسترداد")]
        public string RecoveryCode { get; set; } = "";

        [Required(ErrorMessage = "كلمة المرور الجديدة مطلوبة")]
        [StringLength(100, MinimumLength = 8, ErrorMessage = "كلمة المرور 8 أحرف على الأقل")]
        [DataType(DataType.Password)]
        [Display(Name = "كلمة المرور الجديدة")]
        public string NewPassword { get; set; } = "";

        [Required(ErrorMessage = "تأكيد كلمة المرور مطلوب")]
        [Compare(nameof(NewPassword), ErrorMessage = "كلمتا المرور غير متطابقتين")]
        [DataType(DataType.Password)]
        [Display(Name = "تأكيد كلمة المرور")]
        public string ConfirmPassword { get; set; } = "";
    }

    public async Task<IActionResult> OnGetAsync() =>
        await _accounts.AnyTeacherAsync() ? Page() : RedirectToPage("Setup");

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();

        var (result, newCode) = await _accounts.ResetPasswordAsync(
            Input.Username, Input.RecoveryCode, Input.NewPassword);

        if (result == AuthResult.Ok)
        {
            // The old code is burned; show the new one once.
            NewRecoveryCode = newCode;
            return Page();
        }

        // Same generic message for a wrong username and a wrong code.
        Error = result == AuthResult.Locked
            ? "تم إيقاف المحاولات مؤقتاً. حاول بعد 15 دقيقة."
            : "بيانات الاسترداد غير صحيحة.";
        Input.RecoveryCode = "";
        Input.NewPassword = "";
        Input.ConfirmPassword = "";
        return Page();
    }
}
