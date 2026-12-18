using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Neo.Web.Data;
using Neo.Web.Plan;
using Neo.Web.Services;

namespace Neo.Tests;

public class MealsAndExtrasTests : IDisposable
{
    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly NeoDbContext _db;
    private readonly Clock _clock = new(new ConfigurationBuilder().Build());
    private readonly PlanService _plan;
    private readonly ExtraService _extras;
    private static readonly DateOnly Race = new(2027, 3, 14);

    public MealsAndExtrasTests()
    {
        _conn.Open();
        _db = new NeoDbContext(new DbContextOptionsBuilder<NeoDbContext>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();
        _db.PlanDays.AddRange(PlanGenerator.Generate(new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 27), Race));
        _db.SaveChanges();
        _plan = new PlanService(_db, _clock, new ConfigurationBuilder().Build());
        _extras = new ExtraService(_db, _plan, _clock);
    }

    public void Dispose() { _db.Dispose(); _conn.Dispose(); }

    [Fact]
    public void Menu_has_no_fruit()
    {
        var fruit = new[] { "banana", "mela", "kiwi", "arancia", "pera", "frutti" };
        var foods = PlanGenerator.Generate(new DateOnly(2026, 12, 14), Race, Race)
            .SelectMany(d => d.Items).SelectMany(i => i.Foods).Select(f => f.Food).Distinct().ToList();
        Assert.DoesNotContain(foods, f => fruit.Any(x => f.Contains(x, StringComparison.OrdinalIgnoreCase)));
        Assert.All(foods, f => Assert.True(FoodTable.Has(f), f));
    }

    [Fact]
    public void Equivalent_keeps_the_same_carbs()
    {
        // 80 g di pasta integrale (≈53 g di carboidrati) = circa 70 g di riso basmati
        var g = FoodTable.Equivalent("pasta integrale", 80, "riso basmati");
        Assert.InRange(g, 65, 70);
        Assert.Contains(FoodTable.Alternatives("petto di pollo", 180), a => a.Food == "fesa di tacchino");
    }

    [Fact]
    public async Task Swap_changes_meal_totals_also_in_future_days_and_can_be_restored()
    {
        var lunches = await _db.PlanItems.Include(i => i.Foods).Include(i => i.PlanDay)
            .Where(i => i.Title == "Pranzo" && i.Foods.Any(f => f.Food == "pasta integrale")).OrderBy(i => i.PlanDay!.Date).ToListAsync();
        Assert.True(lunches.Count >= 2);
        var first = lunches[0];
        var portion = first.Foods.Single(f => f.Food == "pasta integrale");
        var n = await _plan.SwapFoodAsync(portion.Id, "riso basmati", 70, alsoFuture: true);
        Assert.True(n >= 2);

        _db.ChangeTracker.Clear();
        var after = await _db.PlanItems.Include(i => i.Foods).SingleAsync(i => i.Id == first.Id);
        var p = after.Foods.Single(f => f.Id == portion.Id);
        Assert.Equal("riso basmati", p.Food);
        Assert.Equal("pasta integrale", p.OriginalFood);
        Assert.Equal(after.Foods.Sum(f => f.Kcal), after.Kcal);
        var later = await _db.PlanItems.Include(i => i.Foods).SingleAsync(i => i.Id == lunches[1].Id);
        Assert.Contains(later.Foods, f => f.Food == "riso basmati");

        await _plan.RestoreFoodAsync(portion.Id);
        _db.ChangeTracker.Clear();
        p = await _db.FoodPortions.SingleAsync(f => f.Id == portion.Id);
        Assert.Equal("pasta integrale", p.Food);
        Assert.Null(p.OriginalFood);
    }

    [Fact]
    public async Task Free_workout_counts_in_the_day_summary()
    {
        var start = new DateTime(2026, 12, 17, 18, 0, 0);
        var before = ReportService.Summarize((await _plan.GetDayAsync(new DateOnly(2026, 12, 17)))!);
        await _extras.AddFreeAsync(new FreeWorkoutInput("corsa", start, 35, 6m, 6, 4, null));
        _db.ChangeTracker.Clear();
        var after = ReportService.Summarize((await _plan.GetDayAsync(new DateOnly(2026, 12, 17)))!);
        Assert.Equal(before.WorkoutsDone + 1, after.WorkoutsDone);
        Assert.Equal(before.WorkoutMinutes + 35, after.WorkoutMinutes);
        Assert.Equal(6m, after.DistanceKm);
        Assert.True(after.ActiveKcal > 400); // 76 kg × 6 km
    }

    [Fact]
    public async Task Copy_of_planned_workout_keeps_the_guided_steps()
    {
        var src = await _db.PlanItems.Include(i => i.Steps).FirstAsync(i => i.WorkoutKind == WorkoutKind.Calisthenics);
        var copy = await _extras.CopyToNowAsync(src.Id);
        Assert.NotNull(copy);
        Assert.True(copy!.IsExtra);
        Assert.Equal(src.Steps.Count, copy.Steps.Count);
        Assert.NotNull(copy.NotifiedAtUtc); // niente notifica per un allenamento che stai già facendo
    }

    [Fact]
    public async Task Watch_workout_without_a_planned_match_becomes_a_free_activity()
    {
        var ingest = new HealthIngestService(_db, _clock, _extras, NullLogger<HealthIngestService>.Instance);
        var json = JsonDocument.Parse("""{"type":"Nuoto","start":"2026-12-17T19:30:00+01:00","durationMin":"30","activeKcal":"250"}""").RootElement;
        var res = await ingest.IngestNeoAsync(json);
        Assert.Single(res.Matched);
        var extra = await _db.PlanItems.Include(i => i.Report).SingleAsync(i => i.IsExtra);
        Assert.Equal("Nuoto (libera)", extra.Title);
        Assert.Equal(250, extra.Report!.ActiveKcal);
        Assert.NotNull(extra.Report.WatchWorkoutId);
    }
}
