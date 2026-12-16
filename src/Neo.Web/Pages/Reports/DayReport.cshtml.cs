using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Neo.Web.Data;
using Neo.Web.Services;

namespace Neo.Web.Pages.Reports;

public class DayReportModel(ReportService reports, NeoDbContext db, Clock clock) : PageModel
{
    public DaySummary S { get; set; } = null!;
    public List<HealthSample> Samples { get; set; } = new();
    public List<string> Tips { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(string date)
    {
        if (!DateOnly.TryParse(date, out var d)) return NotFound();
        var s = await reports.DayAsync(d);
        if (s == null) return NotFound();
        S = s;
        var from = clock.ToUtc(d, TimeOnly.MinValue); var to = from.AddDays(1);
        Samples = await db.HealthSamples.Where(x => x.StartUtc >= from && x.StartUtc < to).ToListAsync();

        bool past = d < clock.Today || TimeOnly.FromDateTime(clock.Now) > new TimeOnly(21, 0);
        if (past && s.WaterMl < s.WaterTarget * 0.8) Tips.Add($"Hai bevuto {Ui.L(s.WaterMl)} L su {Ui.L(s.WaterTarget)} L: tieni la borraccia sempre a vista e bevi un bicchiere a ogni pasto.");
        if (s.MealsDone > 0 && s.KcalEaten < s.KcalPlanned * 0.75 && past) Tips.Add("Hai mangiato molto meno del previsto: un deficit troppo forte toglie energia alla corsa e fa perdere muscolo.");
        if (s.WorkoutsTotal > 0 && s.WorkoutsDone == 0 && past) Tips.Add("Allenamento saltato: non recuperarlo domani raddoppiando, riprendi semplicemente il piano.");
        if (s.Score >= 90) Tips.Add("Giornata quasi perfetta. Continua così!");
        return Page();
    }
}
