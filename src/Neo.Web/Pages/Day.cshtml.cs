using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Neo.Web.Data;
using Neo.Web.Services;

namespace Neo.Web.Pages;

public class DayModel(PlanService plan, Clock clock, TrainingService training) : PageModel
{
    public PlanDay? Day { get; set; }
    public DaySummary? Summary { get; set; }
    public DateOnly Date { get; set; }
    public bool IsToday { get; set; }
    public int? NowItemId { get; set; }
    public AppSettings Settings { get; set; } = null!;
    public PlanItem? Next { get; set; }
    public string Greeting { get; set; } = "Ciao";
    public DateOnly Today => clock.Today;

    public async Task<IActionResult> OnPostSportAsync(string? date, string sport, TimeOnly start, decimal hours, bool moveLong)
    {
        var d = DateOnly.TryParse(date, out var x) ? x : clock.Today;
        TempData["Msg"] = await training.ApplySportDayAsync(new SportDayInput(d, sport, start, (int)Math.Round(hours * 60), moveLong));
        return Redirect($"/giorno/{Ui.Url(d)}");
    }

    public async Task<IActionResult> OnPostUndoSportAsync(string? date)
    {
        var d = DateOnly.TryParse(date, out var x) ? x : clock.Today;
        await training.UndoSportDayAsync(d);
        TempData["Msg"] = "Giornata di sport tolta: è tornato l'allenamento del piano.";
        return Redirect($"/giorno/{Ui.Url(d)}");
    }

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
