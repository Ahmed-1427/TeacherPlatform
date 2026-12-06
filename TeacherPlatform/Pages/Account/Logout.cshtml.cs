using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace TeacherPlatform.Pages.Account;

public class LogoutModel : PageModel
{
    // GET does nothing, so a link or image on another site cannot log the teacher out.
    public IActionResult OnGet() => RedirectToPage("/Index");

    // POST forms include the anti-forgery token automatically in Razor Pages.
    public async Task<IActionResult> OnPostAsync()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToPage("Login");
    }
}
