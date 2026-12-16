using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Neo.Web.Data;
using Neo.Web.Services;

namespace Neo.Web.Pages;

public class WatchModel(PlanService plan, NeoDbContext db) : PageModel
{
    public AppSettings S { get; set; } = null!;
    public string BaseUrl { get; set; } = "";
    public List<WatchWorkout> Workouts { get; set; } = new();
    public List<HealthSample> Samples { get; set; } = new();
    public Dictionary<int, string> Linked { get; set; } = new();

    public async Task OnGetAsync()
    {
        S = await plan.GetSettingsAsync();
        BaseUrl = $"{Request.Scheme}://{Request.Host}{Request.PathBase}";
        Workouts = await db.WatchWorkouts.OrderByDescending(w => w.StartUtc).Take(10).ToListAsync();
        Samples = await db.HealthSamples.OrderByDescending(w => w.StartUtc).Take(10).ToListAsync();
        var ids = Workouts.Where(w => w.PlanItemId != null).Select(w => w.PlanItemId!.Value).ToList();
        Linked = await db.PlanItems.Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Title);
    }

    public async Task<IActionResult> OnPostNewKeyAsync()
    {
        var s = await plan.GetSettingsAsync();
        s.ApiKey = PlanService.NewApiKey();
        await db.SaveChangesAsync();
        return Redirect("/apple-watch");
    }
}
