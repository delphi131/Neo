using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Neo.Web.Services;

namespace Neo.Web.Pages.Account;

public class LoginModel(PlanService plan, AuthService auth) : PageModel
{
    public string? Error { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await plan.GetSettingsAsync();
        if (s.PasswordHash == null) return Redirect("/primo-accesso");
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string password, string? returnUrl)
    {
        var s = await plan.GetSettingsAsync();
        if (!auth.Verify(s, password ?? ""))
        {
            await Task.Delay(800);
            Error = "Password errata.";
            return Page();
        }
        await SignInAsync(HttpContext, s.DisplayName);
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/giorno");
    }

    public async Task<IActionResult> OnPostLogoutAsync()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Redirect("/accesso");
    }

    public static Task SignInAsync(HttpContext ctx, string name) =>
        ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, name)], CookieAuthenticationDefaults.AuthenticationScheme)),
            new AuthenticationProperties { IsPersistent = true });
}
