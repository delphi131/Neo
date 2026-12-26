using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Neo.Web.Data;
using Neo.Web.Plan;
using Neo.Web.Services;

namespace Neo.Tests;

public class TrainingTests : IDisposable
{
    private class FixedClock(DateTime now) : Clock(new ConfigurationBuilder().Build())
    {
        public override DateTime Now => now;
    }

    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly NeoDbContext _db;
    private readonly PlanService _plan;
    private readonly TrainingService _t;
    private static readonly DateOnly Race = new(2027, 3, 14);
    private static readonly DateOnly Sunday = new(2026, 12, 27);

    public TrainingTests()
    {
        _conn.Open();
        _db = new NeoDbContext(new DbContextOptionsBuilder<NeoDbContext>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();
        var clock = new FixedClock(new DateTime(2026, 12, 26, 11, 0, 0));
        _plan = new PlanService(_db, clock, new ConfigurationBuilder().Build());
        var s = _plan.GetSettingsAsync().Result;
        s.PlanStart = new DateOnly(2026, 12, 14); s.RaceDate = Race; s.StartWeightKg = 76; s.TargetWeightKg = 72;
        _db.PlanDays.AddRange(PlanGenerator.Generate(new DateOnly(2026, 12, 14), new DateOnly(2027, 1, 10), Race));
        _db.SaveChanges();
        _t = new TrainingService(_db, _plan, clock);
    }

    public void Dispose() { _db.Dispose(); _conn.Dispose(); }

    private Task<PlanDay?> Day(DateOnly d) { _db.ChangeTracker.Clear(); return _plan.GetDayAsync(d); }

    [Fact]
    public async Task Run_can_become_elliptical_and_back()
    {
        var run = await _db.PlanItems.Include(i => i.Steps).FirstAsync(i => i.WorkoutKind == WorkoutKind.Run && i.Title.StartsWith("Corsa facile") && i.PlanDay!.Date > Sunday);
        var minutes = run.DurationMin;
        Assert.True(await _t.ToEllipticalAsync(run.Id));
        _db.ChangeTracker.Clear();
        var e = await _db.PlanItems.Include(i => i.Steps).SingleAsync(i => i.Id == run.Id);
        Assert.Equal(WorkoutKind.Elliptical, e.WorkoutKind);
        Assert.StartsWith("Ellittica facile", e.Title);
        Assert.Equal(minutes, e.DurationMin);
        Assert.All(e.Steps, s => { Assert.Equal("elliptical", s.ExerciseKey); Assert.NotNull(s.Level); });
        Assert.Contains(e.Steps, s => s.Level == "3–4");

        Assert.True(await _t.BackToRunAsync(run.Id));
        _db.ChangeTracker.Clear();
        var back = await _db.PlanItems.Include(i => i.Steps).SingleAsync(i => i.Id == run.Id);
        Assert.Equal(WorkoutKind.Run, back.WorkoutKind);
        Assert.Null(back.Tag);
        Assert.Contains(back.Steps, s => s.ExerciseKey == "run");
    }

    [Fact]
    public async Task Long_run_on_elliptical_is_timed_and_capped()
    {
        var lr = await _db.PlanItems.Include(i => i.Steps).FirstAsync(i => i.Title.StartsWith("Lungo") && i.PlanDay!.Date > new DateOnly(2027, 1, 1));
        TrainingService.ApplyElliptical(lr);
        Assert.All(lr.Steps, s => Assert.NotNull(s.DurationSec));
        Assert.True(lr.Steps.Max(s => s.DurationSec) <= 90 * 60);
        Assert.Contains("al posto di", lr.Title);
    }

    [Fact]
    public async Task Footgolf_day_replaces_long_run_moves_it_to_monday_and_can_be_undone()
    {
        var before = (await Day(Sunday))!;
        Assert.Contains(before.Items, i => i.Title.StartsWith("Lungo"));
        var mondayBefore = (await Day(Sunday.AddDays(1)))!;
        var mondayMorning = mondayBefore.Items.Where(i => i.Type == ItemType.Workout).OrderBy(i => i.Time).First();
        string Meals(PlanDay d) => string.Join(";", d.Items.Where(i => i.Type == ItemType.Meal).OrderBy(i => i.Time).Select(i => $"{i.Time} {i.Title} {i.Kcal}"));
        var mondayMeals = Meals(mondayBefore);
        var sundayMeals = Meals(before);
        _db.ChangeTracker.Clear();

        var msg = await _t.ApplySportDayAsync(new SportDayInput(Sunday, "footgolf", new TimeOnly(10, 0), 180, MoveLongRun: true));
        Assert.Contains("Footgolf", msg);

        var sun = (await Day(Sunday))!;
        Assert.DoesNotContain(sun.Items, i => i.Title.StartsWith("Lungo"));
        var fg = Assert.Single(sun.Items, i => i.WorkoutKind == WorkoutKind.Sport);
        Assert.Equal(180, fg.DurationMin);
        Assert.Contains(sun.Items, i => i.Type == ItemType.Meal && i.Title == "Spuntino in campo");
        Assert.Equal(before.WaterTargetMl + 1000, sun.WaterTargetMl);
        Assert.DoesNotContain(sun.Items, i => i.Title == "Prima del lungo");

        var mon = (await Day(Sunday.AddDays(1)))!;
        Assert.Contains(mon.Items, i => i.Title.StartsWith("Lungo") && i.Tag == "spostato");
        Assert.DoesNotContain(mon.Items, i => i.Title == mondayMorning.Title && i.Time == mondayMorning.Time);
        var lr = mon.Items.Single(i => i.Title.StartsWith("Lungo"));
        Assert.All(mon.Items.Where(i => i.Type == ItemType.Meal), m => Assert.False(m.Time > lr.Time && m.Time < lr.Time.AddMinutes(lr.DurationMin!.Value), m.Title));

        await _t.UndoSportDayAsync(Sunday);
        sun = (await Day(Sunday))!;
        Assert.Contains(sun.Items, i => i.Title.StartsWith("Lungo"));
        Assert.DoesNotContain(sun.Items, i => i.Tag == "sport");
        Assert.Equal(sundayMeals, Meals(sun));
        mon = (await Day(Sunday.AddDays(1)))!;
        Assert.Contains(mon.Items, i => i.Title == mondayMorning.Title);
        Assert.DoesNotContain(mon.Items, i => i.Tag == "spostato");
        Assert.Equal(mondayMeals, Meals(mon));
    }

    [Fact]
    public async Task Recalc_with_fast_weight_loss_adds_carbs_only_in_future_and_never_touches_recorded_items()
    {
        // Peso in calo rapido: 77 → 75,4 in 10 giorni.
        var days = await _db.PlanDays.Include(d => d.Items).Where(d => d.Date >= new DateOnly(2026, 12, 14) && d.Date <= new DateOnly(2026, 12, 24)).ToListAsync();
        decimal kg = 77m;
        foreach (var d in days.OrderBy(d => d.Date))
        {
            var w = d.Items.FirstOrDefault(i => i.CheckKind == CheckKind.Weight);
            if (w == null) continue;
            w.Status = ItemStatus.Done;
            w.Report = new ItemReport { CreatedAtUtc = DateTime.UtcNow, Status = ItemStatus.Done, WeightKg = kg };
            kg -= 0.4m;
        }
        // Un pasto futuro già segnato: non va toccato.
        var tomorrow = await _db.PlanDays.Include(d => d.Items).ThenInclude(i => i.Foods).SingleAsync(d => d.Date == new DateOnly(2026, 12, 28));
        var recorded = tomorrow.Items.First(i => i.Type == ItemType.Meal && i.Foods.Any(f => FoodTable.GroupOf(f.Food) == FoodTable.Group.Carboidrati));
        recorded.Status = ItemStatus.Done;
        var recordedKcal = recorded.Kcal;
        await _db.SaveChangesAsync();
        var pastKcal = await _db.PlanItems.Where(i => i.PlanDay!.Date <= new DateOnly(2026, 12, 26)).SumAsync(i => i.Kcal);

        var r = await _t.RecalculateAsync();
        Assert.True(r.KgPerWeek < -0.8m);
        Assert.Equal(1.15m, r.CarbFactor);
        Assert.True(r.MealsChanged > 0);

        _db.ChangeTracker.Clear();
        Assert.Equal(pastKcal, await _db.PlanItems.Where(i => i.PlanDay!.Date <= new DateOnly(2026, 12, 26)).SumAsync(i => i.Kcal));
        Assert.Equal(recordedKcal, (await _db.PlanItems.SingleAsync(i => i.Id == recorded.Id)).Kcal);

        // Ricalcolare di nuovo non somma le modifiche.
        var kcalAfter1 = await _db.PlanItems.Where(i => i.PlanDay!.Date > new DateOnly(2026, 12, 26)).SumAsync(i => i.Kcal);
        await _t.RecalculateAsync();
        _db.ChangeTracker.Clear();
        Assert.Equal(kcalAfter1, await _db.PlanItems.Where(i => i.PlanDay!.Date > new DateOnly(2026, 12, 26)).SumAsync(i => i.Kcal));
    }

    [Fact]
    public async Task Recalc_with_many_skipped_workouts_lightens_next_week_only()
    {
        var past = await _db.PlanItems.Where(i => i.Type == ItemType.Workout && i.PlanDay!.Date >= new DateOnly(2026, 12, 14) && i.PlanDay.Date < new DateOnly(2026, 12, 26)).ToListAsync();
        foreach (var p in past.Take(past.Count / 4)) p.Status = ItemStatus.Done;
        foreach (var p in past.Skip(past.Count / 4)) p.Status = ItemStatus.Skipped;
        await _db.SaveChangesAsync();
        var r = await _t.RecalculateAsync();
        Assert.Equal(0.8m, r.TrainingFactor);
        _db.ChangeTracker.Clear();
        var nextWeek = await _db.PlanItems.Where(i => i.Type == ItemType.Workout && i.Tag == "ricalcolo").Include(i => i.PlanDay).ToListAsync();
        Assert.NotEmpty(nextWeek);
        Assert.All(nextWeek, i => Assert.True(i.PlanDay!.Date <= new DateOnly(2027, 1, 2)));
    }
}
