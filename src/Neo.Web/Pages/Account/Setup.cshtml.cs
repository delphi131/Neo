using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Neo.Web.Data;
using Neo.Web.Services;

namespace Neo.Web.Pages.Account;

public class SetupModel(PlanService plan, AuthService auth, NeoDbContext db) : PageModel
{
    public string? Error { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await plan.GetSettingsAsync();
        return s.PasswordHash != null ? Redirect("/accesso") : Page();
    }

    public async Task<IActionResult> OnPostAsync(string name, string password, string confirm)
    {
        var s = await plan.GetSettingsAsync();
        if (s.PasswordHash != null) return Redirect("/accesso");
        if (string.IsNullOrWhiteSpace(password) || password.Length < 8) { Error = "La password deve avere almeno 8 caratteri."; return Page(); }
        if (password != confirm) { Error = "Le due password non coincidono."; return Page(); }
        s.DisplayName = string.IsNullOrWhiteSpace(name) ? "Atleta" : name.Trim();
        s.PasswordHash = auth.Hash(s, password);
        await db.SaveChangesAsync();
        await LoginModel.SignInAsync(HttpContext, s.DisplayName);
        return Redirect("/impostazioni?benvenuto=1");
    }
}
