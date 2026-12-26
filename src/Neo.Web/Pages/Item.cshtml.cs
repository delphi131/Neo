using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Neo.Web.Api;
using Neo.Web.Data;
using Neo.Web.Services;

namespace Neo.Web.Pages;

public class ItemModel(PlanService plan, NeoDbContext db, ExtraService extras, TrainingService training) : PageModel
{
    public PlanItem Item { get; set; } = null!;

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var item = await plan.GetItemAsync(id);
        if (item == null) return NotFound();
        Item = item;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, ItemStatus status, int? rpe, int? feeling, int? minutes,
        string? weight, int? energy, int? sleep, int? hunger, int? pain, string? notes)
    {
        var item = await plan.GetItemAsync(id);
        if (item == null) return NotFound();
        NeoApi.SaveReport(item, new ReportInput(status, rpe, feeling, minutes.HasValue ? minutes * 60 : null, null, null, null,
            notes, Ui.ParseDecimal(weight), energy, sleep, hunger, pain));
        await db.SaveChangesAsync();
        return Redirect($"/resoconto/voce/{id}");
    }

    public async Task<IActionResult> OnPostSwapAsync(int id, int portionId, string food, int grams, bool future)
    {
        var n = await plan.SwapFoodAsync(portionId, food, grams, future);
        TempData["Msg"] = n > 1 ? $"Fatto: cambiato qui e in altri {n - 1} pasti dei prossimi giorni." : n == 1 ? "Alimento cambiato." : "Alimento non trovato.";
        return Redirect($"/voce/{id}");
    }

    public async Task<IActionResult> OnPostRestoreAsync(int id, int portionId)
    {
        await plan.RestoreFoodAsync(portionId);
        TempData["Msg"] = "Rimesso l'alimento del piano.";
        return Redirect($"/voce/{id}");
    }

    public async Task<IActionResult> OnPostEllipticalAsync(int id)
    {
        TempData["Msg"] = await training.ToEllipticalAsync(id) ? "Fatto: questa seduta ora è sull'ellittica." : "Non posso cambiarla (forse è già registrata).";
        return Redirect($"/voce/{id}");
    }

    public async Task<IActionResult> OnPostBackToRunAsync(int id)
    {
        TempData["Msg"] = await training.BackToRunAsync(id) ? "Rimessa la corsa del piano." : "Non posso cambiarla.";
        return Redirect($"/voce/{id}");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id)
    {
        var item = await plan.GetItemAsync(id);
        if (item == null) return NotFound();
        var date = item.PlanDay!.Date;
        await extras.DeleteExtraAsync(id);
        return Redirect($"/giorno/{Ui.Url(date)}");
    }
}
