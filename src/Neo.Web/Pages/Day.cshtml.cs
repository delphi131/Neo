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
    public PlanItem? Next { get; set; }
    public string Greeting { get; set; } = "Ciao";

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
        if (Day != null)
            Next = Day.Items.FirstOrDefault(i => i.Id == NowItemId && i.Type == ItemType.Workout)
                   ?? Day.Items.Where(i => i.Type == ItemType.Workout && i.Status == ItemStatus.Pending && (!IsToday || i.Time >= TimeOnly.FromDateTime(clock.Now).AddMinutes(-60)))
                       .OrderBy(i => i.Time).FirstOrDefault()
                   ?? Day.Items.FirstOrDefault(i => i.Id == NowItemId);
        var h = clock.Now.Hour;
        Greeting = h < 12 ? "Buongiorno" : h < 18 ? "Buon pomeriggio" : "Buonasera";
        return Page();
    }
}
