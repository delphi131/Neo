using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Neo.Web.Data;
using Neo.Web.Services;

namespace Neo.Web.Pages;

public class CalendarModel(NeoDbContext db, Clock clock, PlanService plan) : PageModel
{
    public record Cell(DateOnly Date, string Title, WorkoutKind Kind, int Pct, bool Race, bool Deload);
    public DateOnly Month { get; set; }
    public Dictionary<DateOnly, Cell> Cells { get; set; } = new();
    public DateOnly Today { get; set; }
    public AppSettings Settings { get; set; } = null!;

    public async Task OnGetAsync(int? y, int? m)
    {
        Today = clock.Today;
        Settings = await plan.GetSettingsAsync();
        Month = new DateOnly(y ?? Today.Year, Math.Clamp(m ?? Today.Month, 1, 12), 1);
        var end = Month.AddMonths(1);
        var days = await db.PlanDays.Where(d => d.Date >= Month && d.Date < end)
            .Select(d => new
            {
                d.Date, d.Title, d.IsDeload,
                Kind = d.Items.Where(i => i.Type == ItemType.Workout).OrderBy(i => i.WorkoutKind == WorkoutKind.Calisthenics).Select(i => i.WorkoutKind).FirstOrDefault(),
                Total = d.Items.Count(),
                Done = d.Items.Count(i => i.Status == ItemStatus.Done || i.Status == ItemStatus.Partial),
            }).ToListAsync();
        Cells = days.ToDictionary(d => d.Date, d => new Cell(d.Date, d.Title, d.Kind, d.Total == 0 ? 0 : 100 * d.Done / d.Total, d.Kind == WorkoutKind.Race, d.IsDeload));
    }
}
