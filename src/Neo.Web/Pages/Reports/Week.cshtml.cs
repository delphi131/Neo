using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Neo.Web.Services;

namespace Neo.Web.Pages.Reports;

public class WeekModel(ReportService reports, Clock clock) : PageModel
{
    public WeekSummary W { get; set; } = null!;
    public WeekSummary? Prev { get; set; }

    public async Task<IActionResult> OnGetAsync(int n)
    {
        var weeks = await reports.WeeksAsync(clock.Today);
        var w = weeks.FirstOrDefault(x => x.Week == n);
        if (w == null) return NotFound();
        W = w;
        Prev = weeks.FirstOrDefault(x => x.Week == n - 1);
        return Page();
    }
}
