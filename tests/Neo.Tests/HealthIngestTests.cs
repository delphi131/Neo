using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Neo.Web.Data;
using Neo.Web.Plan;
using Neo.Web.Services;

namespace Neo.Tests;

public class HealthIngestTests : IDisposable
{
    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly NeoDbContext _db;
    private readonly HealthIngestService _svc;
    private static readonly DateOnly Race = new(2027, 3, 14);

    public HealthIngestTests()
    {
        _conn.Open();
        _db = new NeoDbContext(new DbContextOptionsBuilder<NeoDbContext>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();
        _db.PlanDays.AddRange(PlanGenerator.Generate(new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 20), Race));
        _db.SaveChanges();
        var clock = new Clock(new ConfigurationBuilder().Build());
        var plan = new PlanService(_db, clock, new ConfigurationBuilder().Build());
        _svc = new HealthIngestService(_db, clock, new ExtraService(_db, plan, clock), NullLogger<HealthIngestService>.Instance);
    }

    public void Dispose() { _db.Dispose(); _conn.Dispose(); }

    [Fact]
    public async Task Shortcut_workout_is_matched_to_planned_rower_and_creates_report()
    {
        var json = JsonDocument.Parse("""{"type":"Vogatore","start":"2026-12-17T07:05:00+01:00","durationMin":"44,5","activeKcal":"380","avgHr":131,"maxHr":158}""").RootElement;
        var res = await _svc.IngestNeoAsync(json);
        Assert.Equal(1, res.Workouts);
        Assert.Single(res.Matched);
        var item = await _db.PlanItems.Include(i => i.Report).Include(i => i.PlanDay)
            .SingleAsync(i => i.PlanDay!.Date == new DateOnly(2026, 12, 17) && i.WorkoutKind == WorkoutKind.Rower);
        Assert.Equal(ItemStatus.Done, item.Status);
        Assert.NotNull(item.Report?.WatchWorkoutId);
        Assert.Equal(2670, item.Report!.ActualDurationSec);

        // lo stesso allenamento mandato due volte non viene duplicato
        res = await _svc.IngestNeoAsync(json);
        Assert.Equal(0, res.Workouts);
    }

    [Fact]
    public async Task Health_auto_export_payload_is_parsed()
    {
        var json = JsonDocument.Parse("""
        {"data":{
          "workouts":[{"id":"ABC","name":"Outdoor Run","start":"2026-12-16 18:02:00 +0100","end":"2026-12-16 18:46:00 +0100","duration":2640,
             "activeEnergyBurned":{"qty":410,"units":"kcal"},"distance":{"qty":7.1,"units":"km"},"avgHeartRate":{"qty":142},"maxHeartRate":{"qty":163}}],
          "metrics":[{"name":"weight_body_mass","units":"kg","data":[{"date":"2026-12-17 06:20:00 +0100","qty":75.9}]},
                     {"name":"step_count","units":"count","data":[{"date":"2026-12-16 00:00:00 +0100","qty":10234}]}]
        }}
        """).RootElement;
        var res = await _svc.IngestHealthAutoExportAsync(json);
        Assert.Equal(1, res.Workouts);
        Assert.Equal(2, res.Samples);
        var w = await _db.WatchWorkouts.SingleAsync();
        Assert.Equal(7.1m, w.DistanceKm);
        Assert.Equal(142, w.AvgHeartRate);
        Assert.NotNull(w.PlanItemId);
        var weigh = await _db.PlanItems.Include(i => i.Report).Include(i => i.PlanDay)
            .SingleAsync(i => i.PlanDay!.Date == new DateOnly(2026, 12, 17) && i.CheckKind == CheckKind.Weight);
        Assert.Equal(75.9m, weigh.Report!.WeightKg);
    }

    [Theory]
    [InlineData("Rowing", WorkoutKind.Rower)]
    [InlineData("Corsa all'aperto", WorkoutKind.Run)]
    [InlineData("Functional Strength Training", WorkoutKind.Calisthenics)]
    public void Activity_types_map_to_plan_kinds(string type, WorkoutKind expected) =>
        Assert.Contains(expected, HealthIngestService.KindsFor(type));
}
