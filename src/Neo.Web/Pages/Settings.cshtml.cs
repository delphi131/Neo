using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Neo.Web.Data;
using Neo.Web.Services;

namespace Neo.Web.Pages;

public class SettingsModel(PlanService plan, NeoDbContext db, AuthService auth, Clock clock) : PageModel
{
    public AppSettings S { get; set; } = null!;
    public string? Message { get; set; }
    public DateOnly Today => clock.Today;
    public int Devices { get; set; }

    public override async Task OnPageHandlerExecutionAsync(Microsoft.AspNetCore.Mvc.Filters.PageHandlerExecutingContext context,
        Microsoft.AspNetCore.Mvc.Filters.PageHandlerExecutionDelegate next)
    {
        Devices = db.PushDevices.Count();
        await next();
    }

    public async Task OnGetAsync(bool benvenuto = false)
    {
        S = await plan.GetSettingsAsync();
        if (benvenuto) Message = "Tutto pronto! Controlla i tuoi dati e la data della gara: il piano è già nel calendario.";
    }

    public async Task<IActionResult> OnPostProfileAsync(string name, int birthYear, int heightCm, string startWeight, string targetWeight,
        string raceName, DateOnly raceDate, DateOnly planStart)
    {
        S = await plan.GetSettingsAsync();
        bool planChanged = raceDate != S.RaceDate || planStart != S.PlanStart;
        S.DisplayName = string.IsNullOrWhiteSpace(name) ? S.DisplayName : name.Trim();
        S.BirthYear = birthYear; S.HeightCm = heightCm;
        S.StartWeightKg = Ui.ParseDecimal(startWeight) ?? S.StartWeightKg;
        S.TargetWeightKg = Ui.ParseDecimal(targetWeight) ?? S.TargetWeightKg;
        S.RaceName = string.IsNullOrWhiteSpace(raceName) ? S.RaceName : raceName.Trim();
        S.RaceDate = raceDate; S.PlanStart = planStart;
        await db.SaveChangesAsync();
        if (planChanged)
        {
            await plan.RegenerateAsync(planStart);
            Message = "Dati salvati e piano ricalcolato sulle nuove date (le giornate già registrate restano come sono).";
        }
        else Message = "Dati salvati.";
        return Page();
    }

    public async Task<IActionResult> OnPostRegenerateAsync(DateOnly from)
    {
        S = await plan.GetSettingsAsync();
        var n = await plan.RegenerateAsync(from);
        Message = $"Piano rigenerato: {n} giornate dal {Ui.Short(from)}.";
        return Page();
    }

    public async Task<IActionResult> OnPostNotifyAsync(int lead)
    {
        S = await plan.GetSettingsAsync();
        S.NotifyLeadMin = Math.Clamp(lead, 0, 30);
        await db.SaveChangesAsync();
        Message = S.NotifyLeadMin == 0 ? "Notifiche all'orario esatto di ogni attività." : $"Notifiche {S.NotifyLeadMin} minuti prima di ogni attività.";
        return Page();
    }

    public async Task<IActionResult> OnPostPasswordAsync(string current, string password)
    {
        S = await plan.GetSettingsAsync();
        if (!auth.Verify(S, current)) Message = "Password attuale errata.";
        else if (password.Length < 8) Message = "La nuova password deve avere almeno 8 caratteri.";
        else { S.PasswordHash = auth.Hash(S, password); await db.SaveChangesAsync(); Message = "Password cambiata."; }
        return Page();
    }
}
