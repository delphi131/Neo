using Microsoft.EntityFrameworkCore;
using Neo.Web.Data;

namespace Neo.Web.Services;

public record DaySummary(
    DateOnly Date, PlanDay Day,
    int ItemsDone, int ItemsTotal,
    int WorkoutsDone, int WorkoutsTotal, int WorkoutMinutes,
    int MealsDone, int MealsTotal, int KcalPlanned, int KcalEaten, decimal ProteinEaten,
    int WaterMl, int WaterTarget,
    decimal? WeightKg, int? ActiveKcal, decimal? DistanceKm, int? AvgHr,
    ItemReport? EveningCheck)
{
    public int Score => ItemsTotal == 0 ? 0 : (int)Math.Round(100.0 * ItemsDone / ItemsTotal);
}

public record WeekSummary(int Week, DateOnly Monday, List<DaySummary> Days)
{
    public int Score => Days.Count == 0 ? 0 : (int)Math.Round(Days.Average(d => d.Score));
    public int WorkoutsDone => Days.Sum(d => d.WorkoutsDone);
    public int WorkoutsTotal => Days.Sum(d => d.WorkoutsTotal);
    public int Minutes => Days.Sum(d => d.WorkoutMinutes);
    public decimal? AvgWeight => Days.Where(d => d.WeightKg.HasValue).Select(d => d.WeightKg!.Value).DefaultIfEmpty().Average() is var a && a > 0 ? Math.Round(a, 1) : null;
    public int AvgKcal => Days.Where(d => d.MealsDone > 0).Select(d => d.KcalEaten).DefaultIfEmpty().Average() is var k ? (int)k : 0;
    public decimal Km => Days.Sum(d => d.DistanceKm ?? 0);
}

public class ReportService(NeoDbContext db, PlanService plan)
{
    public static DaySummary Summarize(PlanDay day, IEnumerable<HealthSample>? weightSamples = null)
    {
        var items = day.Items;
        var meals = items.Where(i => i.Type == ItemType.Meal).ToList();
        var workouts = items.Where(i => i.Type == ItemType.Workout).ToList();
        bool Done(PlanItem i) => i.Status is ItemStatus.Done or ItemStatus.Partial;

        int kcalEaten = meals.Where(m => m.Status == ItemStatus.Done).Sum(m => m.Kcal)
                        + meals.Where(m => m.Status == ItemStatus.Partial).Sum(m => m.Kcal / 2);
        decimal protEaten = meals.Where(m => m.Status == ItemStatus.Done).Sum(m => m.Protein);
        int water = day.WaterLogs.Sum(w => w.Ml) + items.Where(i => i.Type == ItemType.Hydration && Done(i)).Sum(i => i.WaterMl ?? 0);
        int workoutMin = workouts.Where(Done).Sum(w => w.Report?.ActualDurationSec is int s ? s / 60 : w.DurationMin ?? 0);
        var watch = workouts.Select(w => w.Report?.WatchWorkout).Where(w => w != null).ToList();
        decimal? weight = items.Where(i => i.CheckKind == CheckKind.Weight).Select(i => i.Report?.WeightKg).FirstOrDefault(w => w.HasValue)
                          ?? weightSamples?.Select(s => (decimal?)s.Value).LastOrDefault();
        var hrs = watch.Where(w => w!.AvgHeartRate.HasValue).Select(w => w!.AvgHeartRate!.Value).ToList();

        return new DaySummary(day.Date, day,
            items.Count(Done), items.Count,
            workouts.Count(Done), workouts.Count, workoutMin,
            meals.Count(Done), meals.Count, meals.Sum(m => m.Kcal), kcalEaten, protEaten,
            water, day.WaterTargetMl,
            weight,
            ActiveKcal(workouts.Where(Done)),
            Distance(workouts.Where(Done)),
            hrs.Count > 0 ? (int)hrs.Average() : null,
            items.FirstOrDefault(i => i.CheckKind == CheckKind.DailyCheck)?.Report);
    }

    // Calorie e km: dal Watch se c'è, altrimenti dal resoconto (stima di Neo o inseriti a mano).
    private static int? ActiveKcal(IEnumerable<PlanItem> done)
    {
        var v = done.Select(w => w.Report?.WatchWorkout?.ActiveKcal is decimal k ? (int)k : w.Report?.ActiveKcal).Where(x => x.HasValue).ToList();
        return v.Count > 0 ? v.Sum() : null;
    }

    private static decimal? Distance(IEnumerable<PlanItem> done)
    {
        var v = done.Select(w => w.Report?.WatchWorkout?.DistanceKm ?? w.Report?.DistanceKm).Where(x => x.HasValue).ToList();
        return v.Count > 0 ? v.Sum() : null;
    }

    public async Task<DaySummary?> DayAsync(DateOnly date)
    {
        var day = await plan.GetDayAsync(date);
        return day == null ? null : Summarize(day);
    }

    public async Task<List<WeekSummary>> WeeksAsync(DateOnly upTo)
    {
        var days = await db.PlanDays.Where(d => d.Date <= upTo)
            .Include(d => d.Items).ThenInclude(i => i.Report).ThenInclude(r => r!.WatchWorkout)
            .Include(d => d.WaterLogs)
            .AsSplitQuery().OrderBy(d => d.Date).ToListAsync();
        return days.GroupBy(d => d.WeekNumber)
            .Select(g => new WeekSummary(g.Key, g.Min(d => d.Date), g.Select(d => Summarize(d)).ToList()))
            .OrderByDescending(w => w.Week).ToList();
    }

    /// <summary>Andamento del peso: pesate registrate nell'app + peso arrivato da Apple Salute.</summary>
    public async Task<List<(DateOnly Date, decimal Kg)>> WeightTrendAsync(Clock clock)
    {
        var fromChecks = await db.ItemReports.Where(r => r.WeightKg != null)
            .Select(r => new { r.PlanItem!.PlanDay!.Date, Kg = r.WeightKg!.Value }).ToListAsync();
        var fromWatch = await db.HealthSamples.Where(s => s.Metric == "weight").ToListAsync();
        return fromChecks.Select(x => (x.Date, x.Kg))
            .Concat(fromWatch.Select(s => (DateOnly.FromDateTime(clock.ToLocal(s.StartUtc)), Math.Round(s.Unit != null && s.Unit.StartsWith("lb") ? s.Value * 0.4536m : s.Value, 1))))
            .GroupBy(x => x.Item1).Select(g => (g.Key, g.First().Item2)).OrderBy(x => x.Key).ToList();
    }
}
