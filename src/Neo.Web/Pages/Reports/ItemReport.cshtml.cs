using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Neo.Web.Data;
using Neo.Web.Services;

namespace Neo.Web.Pages.Reports;

public class ItemReportModel(PlanService plan, NeoDbContext db, Clock clock) : PageModel
{
    public record StepLogEntry(int I, string Name, int? Planned, int Actual, bool Done);
    public PlanItem Item { get; set; } = null!;
    public DaySummary Day { get; set; } = null!;
    public List<StepLogEntry> Steps { get; set; } = new();
    public decimal? PrevWeight { get; set; }
    public AppSettings Settings { get; set; } = null!;
    public PlanItem? NextItem { get; set; }
    public Clock Clock => clock;

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var item = await plan.GetItemAsync(id);
        if (item == null) return NotFound();
        Item = item;
        Settings = await plan.GetSettingsAsync();
        var day = await plan.GetDayAsync(item.PlanDay!.Date);
        Day = ReportService.Summarize(day!);
        NextItem = day!.Items.Where(i => i.Status == ItemStatus.Pending && i.Order > item.Order).OrderBy(i => i.Order).FirstOrDefault();
        if (item.Report?.StepLog is string log)
        {
            try { Steps = JsonSerializer.Deserialize<List<StepLogEntry>>(log, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new(); }
            catch (JsonException) { }
        }
        if (item.Report?.WeightKg != null)
            PrevWeight = await db.ItemReports.Where(r => r.WeightKg != null && r.PlanItem!.PlanDay!.Date < item.PlanDay.Date)
                .OrderByDescending(r => r.PlanItem!.PlanDay!.Date).Select(r => r.WeightKg).FirstOrDefaultAsync();
        return Page();
    }
}
