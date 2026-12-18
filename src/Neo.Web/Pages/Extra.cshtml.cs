using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Neo.Web.Data;
using Neo.Web.Services;

namespace Neo.Web.Pages;

public class ExtraModel(ExtraService extras, Clock clock) : PageModel
{
    public List<PlanItem> Templates { get; set; } = new();
    public DateTime Now => clock.Now;

    public async Task OnGetAsync() => Templates = await extras.TemplatesAsync();

    /// <summary>Copia un allenamento del piano in questo momento e apre la guida.</summary>
    public async Task<IActionResult> OnPostCopyAsync(int sourceId)
    {
        var item = await extras.CopyToNowAsync(sourceId);
        return item == null ? NotFound() : Redirect($"/allenamento/{item.Id}");
    }

    /// <summary>Attività già fatta, inserita a mano.</summary>
    public async Task<IActionResult> OnPostManualAsync(string activity, DateOnly date, TimeOnly time, int minutes, string? km, int? rpe, int? feeling, string? notes)
    {
        var item = await extras.AddFreeAsync(new FreeWorkoutInput(activity, date.ToDateTime(time), minutes, Ui.ParseDecimal(km), rpe, feeling, notes));
        return Redirect($"/resoconto/voce/{item.Id}");
    }
}
