using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Neo.Web.Api;
using Neo.Web.Data;
using Neo.Web.Services;

namespace Neo.Web.Pages;

public class ItemModel(PlanService plan, NeoDbContext db) : PageModel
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
}
