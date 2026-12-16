using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Neo.Web.Data;
using Neo.Web.Services;

namespace Neo.Web.Pages;

public class DayModel(PlanService plan, Clock clock) : PageModel
{
    public PlanDay? Day { get; set; }
    public DaySummary? Summary { get; set; }
    public DateOnly Date { get; set; }
    public bool IsToday { get; set; }
    public int? NowItemId { get; set; }
    public AppSettings Settings { get; set; } = null!;

    public async Task<IActionResult> OnGetAsync(string? date)
    {
        Settings = await plan.GetSettingsAsync();
        Date = DateOnly.TryParse(date, out var d) ? d : clock.Today;
        IsToday = Date == clock.Today;
        Day = await plan.GetDayAsync(Date);
        if (Day != null)
        {
            Summary = ReportService.Summarize(Day);
            if (IsToday)
            {
                var now = TimeOnly.FromDateTime(clock.Now);
                NowItemId = Day.Items.Where(i => i.Status == ItemStatus.Pending && i.Time >= now.AddMinutes(-60))
                    .OrderBy(i => i.Time).FirstOrDefault()?.Id;
            }
        }
        return Page();
    }
}
