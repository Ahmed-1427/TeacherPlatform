using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using TeacherPlatform.Services;

namespace TeacherPlatform.Pages.Account;

[AllowAnonymous]
public class LoginModel : PageModel
{
    private readonly AccountService _accounts;
    public LoginModel(AccountService accounts) => _accounts = accounts;

    [BindProperty] public InputModel Input { get; set; } = new();
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }
    public string? Error { get; set; }

    public class InputModel
    {
        [Required(ErrorMessage = "اسم المستخدم أو البريد مطلوب")]
        [Display(Name = "اسم المستخدم أو البريد الإلكتروني")]
        public string UserOrEmail { get; set; } = "";

        [Required(ErrorMessage = "كلمة المرور مطلوبة")]
        [DataType(DataType.Password)]
        [Display(Name = "كلمة المرور")]
        public string Password { get; set; } = "";
        [Display(Name = "تذكرني على هذا الجهاز")]
        public bool RememberMe { get; set; }
    }

    public async Task<IActionResult> OnGetAsync()
    {
        // No account yet: first-run setup comes first.
        if (!await _accounts.AnyTeacherAsync()) return RedirectToPage("Setup");
        if (User.Identity?.IsAuthenticated == true) return RedirectToPage("/Index");
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid) return Page();

        var (result, teacher) = await _accounts.LoginAsync(Input.UserOrEmail, Input.Password);

        if (result == AuthResult.Ok && teacher is not null)
        {
            await AccountService.SignInAsync(HttpContext, teacher, Input.RememberMe);
            // Only redirect to local URLs (prevents open-redirect attacks).
            return Url.IsLocalUrl(ReturnUrl) ? LocalRedirect(ReturnUrl!) : RedirectToPage("/Index");
        }

        Error = result == AuthResult.Locked
            ? "تم إيقاف الدخول مؤقتاً بسبب محاولات خاطئة كثيرة. حاول بعد 15 دقيقة."
            : "بيانات الدخول غير صحيحة.";
        Input.Password = "";
        return Page();
    }
}
