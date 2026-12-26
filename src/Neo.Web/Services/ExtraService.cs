using Microsoft.EntityFrameworkCore;
using Neo.Web.Data;

namespace Neo.Web.Services;

/// <summary>Un tipo di attività libera: nome, tipo di allenamento e MET per stimare le calorie.</summary>
public record FreeActivity(string Key, string Name, WorkoutKind Kind, decimal Met, string Icon);

public record FreeWorkoutInput(string Activity, DateTime? StartLocal, int DurationMin, decimal? DistanceKm, int? Rpe, int? Feeling, string? Notes);

/// <summary>Allenamenti fuori programma: li aggiunge alla giornata così contano nei resoconti.</summary>
public class ExtraService(NeoDbContext db, PlanService plan, Clock clock)
{
    public static readonly FreeActivity[] Activities =
    [
        new("corsa", "Corsa", WorkoutKind.Run, 9.8m, "run"),
        new("vogatore", "Vogatore", WorkoutKind.Rower, 7m, "row"),
        new("ellittica", "Ellittica", WorkoutKind.Elliptical, 5m, "elliptical"),
        new("footgolf", "Footgolf", WorkoutKind.Sport, 4.5m, "footgolf"),
        new("corpo-libero", "Corpo libero", WorkoutKind.Calisthenics, 5m, "body"),
        new("camminata", "Camminata veloce", WorkoutKind.Stretching, 4.3m, "walk"),
        new("bici", "Bici", WorkoutKind.Rest, 7.5m, "bike"),
        new("nuoto", "Nuoto", WorkoutKind.Rest, 7m, "swim"),
        new("stretching", "Stretching / mobilità", WorkoutKind.Stretching, 2.5m, "stretch"),
        new("altro", "Altro sport", WorkoutKind.Rest, 5.5m, "other"),
    ];

    public static FreeActivity Find(string? key) => Activities.FirstOrDefault(a => a.Key == key) ?? Activities[^1];

    /// <summary>Calorie stimate: MET × peso × ore, corrette con la fatica percepita (RPE 5 = come da tabella).</summary>
    public static int EstimateKcal(FreeActivity a, decimal weightKg, int minutes, decimal? km, int? rpe)
    {
        if (a.Key == "corsa" && km is > 0) return (int)Math.Round(weightKg * km.Value * 1.0m);
        if (a.Key == "camminata" && km is > 0) return (int)Math.Round(weightKg * km.Value * 0.55m);
        var factor = rpe is int r ? Math.Clamp(0.75m + 0.05m * r, 0.8m, 1.25m) : 1m;
        return (int)Math.Round(a.Met * weightKg * minutes / 60m * factor);
    }

    public async Task<decimal> CurrentWeightAsync()
    {
        var w = await db.ItemReports.Where(r => r.WeightKg != null).OrderByDescending(r => r.CreatedAtUtc).Select(r => r.WeightKg).FirstOrDefaultAsync();
        return w ?? (await plan.GetSettingsAsync()).StartWeightKg;
    }

    private async Task<PlanDay> DayAsync(DateOnly date)
    {
        var day = await db.PlanDays.FirstOrDefaultAsync(d => d.Date == date);
        if (day != null) return day;
        // Giorno fuori dal piano (prima dell'inizio o dopo la gara): lo creo vuoto.
        day = new PlanDay { Date = date, Phase = "Fuori piano", Title = "Giornata libera" };
        db.PlanDays.Add(day);
        await db.SaveChangesAsync();
        return day;
    }

    /// <summary>Registra un'attività libera già conclusa (dal cronometro o inserita a mano).</summary>
    public async Task<PlanItem> AddFreeAsync(FreeWorkoutInput input)
    {
        var a = Find(input.Activity);
        var minutes = Math.Clamp(input.DurationMin, 1, 600);
        var start = input.StartLocal ?? clock.Now.AddMinutes(-minutes);
        var day = await DayAsync(DateOnly.FromDateTime(start));
        var kcal = EstimateKcal(a, await CurrentWeightAsync(), minutes, input.DistanceKm, input.Rpe);
        var item = new PlanItem
        {
            PlanDayId = day.Id, Type = ItemType.Workout, WorkoutKind = a.Kind, IsExtra = true,
            Time = TimeOnly.FromDateTime(start), Order = 900,
            Title = $"{a.Name} (libera)",
            Subtitle = input.DistanceKm is > 0 ? $"{minutes} min · {input.DistanceKm:0.##} km" : $"{minutes} min",
            DurationMin = minutes, Status = ItemStatus.Done,
            CompletedAtUtc = clock.ToUtc(DateOnly.FromDateTime(start), TimeOnly.FromDateTime(start)).AddMinutes(minutes),
            NotifiedAtUtc = DateTime.UtcNow,
            Report = new ItemReport
            {
                CreatedAtUtc = DateTime.UtcNow, Status = ItemStatus.Done, ActualDurationSec = minutes * 60,
                ActiveKcal = kcal, DistanceKm = input.DistanceKm is > 0 ? Math.Round(input.DistanceKm.Value, 2) : null,
                Rpe = input.Rpe is >= 1 and <= 10 ? input.Rpe : null, Feeling = input.Feeling is >= 1 and <= 5 ? input.Feeling : null,
                Notes = string.IsNullOrWhiteSpace(input.Notes) ? null : input.Notes.Trim(),
            },
        };
        db.PlanItems.Add(item);
        await db.SaveChangesAsync();
        return item;
    }

    /// <summary>Copia un allenamento del piano nella giornata di oggi, da fare subito con la guida.</summary>
    public async Task<PlanItem?> CopyToNowAsync(int sourceId)
    {
        var src = await db.PlanItems.Include(i => i.Steps).FirstOrDefaultAsync(i => i.Id == sourceId && i.Type == ItemType.Workout);
        if (src == null) return null;
        var now = clock.Now;
        var day = await DayAsync(DateOnly.FromDateTime(now));
        var item = new PlanItem
        {
            PlanDayId = day.Id, Type = ItemType.Workout, WorkoutKind = src.WorkoutKind, IsExtra = true,
            Time = TimeOnly.FromDateTime(now), Order = 900,
            Title = src.Title.EndsWith("(extra)") ? src.Title : $"{src.Title} (extra)", Subtitle = src.Subtitle, Instructions = src.Instructions,
            DurationMin = src.DurationMin, NotifiedAtUtc = DateTime.UtcNow,
            Steps = src.Steps.OrderBy(s => s.Order).Select(s => new WorkoutStep
            {
                Order = s.Order, Name = s.Name, ExerciseKey = s.ExerciseKey, DurationSec = s.DurationSec, Reps = s.Reps,
                Round = s.Round, Rounds = s.Rounds, Level = s.Level, Spm = s.Spm, Zone = s.Zone, IsRest = s.IsRest,
                Instructions = s.Instructions, Hydration = s.Hydration,
            }).ToList(),
        };
        db.PlanItems.Add(item);
        await db.SaveChangesAsync();
        return item;
    }

    /// <summary>Allenamenti del piano da poter fare quando vuoi: uno per titolo, dalla settimana corrente in poi.</summary>
    public async Task<List<PlanItem>> TemplatesAsync()
    {
        var today = clock.Today;
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var items = await db.PlanItems.Include(i => i.PlanDay)
            .Where(i => i.Type == ItemType.Workout && !i.IsExtra && i.PlanDay!.Date >= monday && i.PlanDay.Date < monday.AddDays(14)
                        && i.WorkoutKind != WorkoutKind.Rest && i.WorkoutKind != WorkoutKind.Race)
            .OrderBy(i => i.PlanDay!.Date).ThenBy(i => i.Time)
            .ToListAsync();
        return items.GroupBy(i => i.Title).Select(g => g.First()).ToList();
    }

    public async Task DeleteExtraAsync(int id)
    {
        var item = await db.PlanItems.FirstOrDefaultAsync(i => i.Id == id && i.IsExtra);
        if (item == null) return;
        await db.WatchWorkouts.Where(w => w.PlanItemId == id).ExecuteUpdateAsync(s => s.SetProperty(w => w.PlanItemId, (int?)null));
        db.PlanItems.Remove(item);
        await db.SaveChangesAsync();
    }
}
