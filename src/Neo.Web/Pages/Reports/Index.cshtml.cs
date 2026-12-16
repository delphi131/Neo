using Microsoft.AspNetCore.Mvc.RazorPages;
using Neo.Web.Data;
using Neo.Web.Services;

namespace Neo.Web.Pages.Reports;

public class IndexModel(ReportService reports, PlanService plan, Clock clock) : PageModel
{
    public List<WeekSummary> Weeks { get; set; } = new();
    public List<(DateOnly Date, decimal Kg)> Weights { get; set; } = new();
    public AppSettings Settings { get; set; } = null!;

    public async Task OnGetAsync()
    {
        Settings = await plan.GetSettingsAsync();
        Weeks = await reports.WeeksAsync(clock.Today);
        Weights = await reports.WeightTrendAsync(clock);
    }
}
