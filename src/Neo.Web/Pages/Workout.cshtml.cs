using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Neo.Web.Data;
using Neo.Web.Plan;
using Neo.Web.Services;

namespace Neo.Web.Pages;

public class WorkoutModel(PlanService plan) : PageModel
{
    public PlanItem Item { get; set; } = null!;
    public string Json { get; set; } = "{}";

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var item = await plan.GetItemAsync(id);
        if (item == null || item.Type != ItemType.Workout) return NotFound();
        Item = item;
        var steps = item.Steps.OrderBy(s => s.Order).Select(s => new
        {
            s.Name, key = s.ExerciseKey, fig = ExerciseLibrary.Get(s.ExerciseKey).Figure, sec = s.DurationSec, s.Reps,
            s.Round, s.Rounds, s.Level, s.Spm, s.Zone, zoneName = Ui.Zone(s.Zone), rest = s.IsRest, s.Instructions, s.Hydration,
        });
        var lib = item.Steps.Select(s => s.ExerciseKey).Distinct().Select(ExerciseLibrary.Get)
            .ToDictionary(e => e.Key, e => new { e.Name, e.HowTo, e.Mistakes, e.Breathing });
        Json = JsonSerializer.Serialize(new
        {
            id = item.Id, title = item.Title, kind = item.WorkoutKind.ToString(), steps, lib,
            drinkEvery = item.WorkoutKind switch { WorkoutKind.Rower => 15, WorkoutKind.Run or WorkoutKind.Race => 20, _ => 0 },
            back = $"/giorno/{Ui.Url(item.PlanDay!.Date)}",
        }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
        return Page();
    }
}
