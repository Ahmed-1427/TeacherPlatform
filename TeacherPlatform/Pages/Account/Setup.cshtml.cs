using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Account;

/// <summary>
/// First-run account creation. Open to anonymous visitors ONLY while no teacher exists;
/// once an account exists every request here is redirected to the login page.
/// </summary>
[AllowAnonymous]
public class SetupModel : PageModel
{
    private readonly AccountService _accounts;
    public SetupModel(AccountService accounts) => _accounts = accounts;

    [BindProperty] public InputModel Input { get; set; } = new();
    public string? RecoveryCode { get; set; }

    public class InputModel
    {
        [Required(ErrorMessage = "الاسم مطلوب")]
        [StringLength(100)]
        [Display(Name = "الاسم")]
        public string Name { get; set; } = "";

        [Required(ErrorMessage = "البريد الإلكتروني مطلوب")]
        [EmailAddress(ErrorMessage = "البريد الإلكتروني غير صحيح")]
        [StringLength(200)]
        [Display(Name = "البريد الإلكتروني")]
        public string Email { get; set; } = "";

        [Required(ErrorMessage = "اسم المستخدم مطلوب")]
        [StringLength(60, MinimumLength = 3, ErrorMessage = "اسم المستخدم من 3 إلى 60 حرفاً")]
        [RegularExpression(@"^[A-Za-z0-9._-]+$", ErrorMessage = "استخدم حروفاً إنجليزية وأرقاماً و . _ - فقط")]
        [Display(Name = "اسم المستخدم")]
        public string Username { get; set; } = "";

        [Required(ErrorMessage = "كلمة المرور مطلوبة")]
        [StringLength(100, MinimumLength = 8, ErrorMessage = "كلمة المرور 8 أحرف على الأقل")]
        [DataType(DataType.Password)]
        [Display(Name = "كلمة المرور")]
        public string Password { get; set; } = "";

        [Required(ErrorMessage = "تأكيد كلمة المرور مطلوب")]
        [Compare(nameof(Password), ErrorMessage = "كلمتا المرور غير متطابقتين")]
        [DataType(DataType.Password)]
        [Display(Name = "تأكيد كلمة المرور")]
        public string ConfirmPassword { get; set; } = "";
    }

    public async Task<IActionResult> OnGetAsync() =>
        await _accounts.AnyTeacherAsync() ? RedirectToPage("Login") : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();

        var created = await _accounts.CreateFirstTeacherAsync(
            Input.Name, Input.Email, Input.Username, Input.Password);

        // An account already exists: this page must not create another one.
        if (created is null) return RedirectToPage("Login");

        await AccountService.SignInAsync(HttpContext, created.Value.Teacher);

        // Show the recovery code once, in this response (it is never stored in plain text).
        RecoveryCode = created.Value.RecoveryCode;
        Input.Password = "";
        Input.ConfirmPassword = "";
        return Page();
    }
}
