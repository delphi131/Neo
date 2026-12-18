using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Neo.Web.Data;
using Neo.Web.Plan;
using Neo.Web.Services;

namespace Neo.Tests;

public class PushTests : IDisposable
{
    private class FixedClock(DateTime now) : Clock(new ConfigurationBuilder().Build())
    {
        public DateTime Value { get; set; } = now;
        public override DateTime Now => Value;
    }

    private readonly SqliteConnection _conn = new("Data Source=:memory:");
    private readonly ServiceProvider _sp;
    private readonly FixedClock _clock = new(new DateTime(2026, 12, 17, 12, 0, 0));

    public PushTests()
    {
        _conn.Open();
        var config = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(config);
        services.AddSingleton<Clock>(_clock);
        services.AddDbContext<NeoDbContext>(o => o.UseSqlite(_conn));
        services.AddScoped<PlanService>();
        services.AddScoped<PushService>();
        services.AddSingleton<PushScheduler>();
        _sp = services.BuildServiceProvider();
        using var scope = _sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NeoDbContext>();
        db.Database.EnsureCreated();
        db.PlanDays.AddRange(PlanGenerator.Generate(new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 20), new DateOnly(2027, 3, 14)));
        db.SaveChanges();
    }

    public void Dispose() { _sp.Dispose(); _conn.Dispose(); }

    private NeoDbContext Db(IServiceScope s) => s.ServiceProvider.GetRequiredService<NeoDbContext>();

    [Fact]
    public async Task Vapid_keys_are_created_once_and_reused()
    {
        using var s = _sp.CreateScope();
        var push = s.ServiceProvider.GetRequiredService<PushService>();
        var a = await push.GetKeysAsync();
        var b = await push.GetKeysAsync();
        Assert.False(string.IsNullOrEmpty(a.Public));
        Assert.Equal(a, b);
    }

    [Fact]
    public async Task Scheduler_marks_only_activities_that_just_started_and_only_once()
    {
        using (var s = _sp.CreateScope())
        {
            // Dispositivo finto: l'invio fallisce, ma la voce va comunque segnata come notificata.
            await s.ServiceProvider.GetRequiredService<PushService>()
                .SubscribeAsync("https://127.0.0.1:1/push/test", "BNcRdreALRFXTkOOUHK1EtK2wtaz5Ry4YfYCA_0QTpQtUbVlUls0VJXg7A8u-Ts1XbjhazAkj7I99e8QcYP7DkM", "tBHItJI5svbpez7KI4CCXg", "https://neo.test", null);
        }
        var day = new DateOnly(2026, 12, 17);
        List<PlanItem> items;
        using (var s = _sp.CreateScope())
            items = await Db(s).PlanItems.Where(i => i.PlanDay!.Date == day).OrderBy(i => i.Time).ToListAsync();
        var target = items.First(i => i.Time > new TimeOnly(9, 0));
        _clock.Value = day.ToDateTime(target.Time).AddMinutes(1);

        var scheduler = _sp.GetRequiredService<PushScheduler>();
        await scheduler.TickAsync();
        await scheduler.TickAsync();

        using (var s = _sp.CreateScope())
        {
            var notified = await Db(s).PlanItems.Where(i => i.NotifiedAtUtc != null).ToListAsync();
            Assert.Contains(notified, i => i.Id == target.Id);
            // Le attività del mattino, iniziate da più di 10 minuti, non mandano notifiche in ritardo.
            Assert.DoesNotContain(notified, i => i.Time < target.Time.AddMinutes(-10));
            Assert.All(notified, i => Assert.True(i.PlanDayId == target.PlanDayId));
        }
    }

    [Fact]
    public void Meal_notification_lists_the_foods()
    {
        var item = new PlanItem { Id = 7, Type = ItemType.Meal, Title = "Colazione", Time = new TimeOnly(7, 30) };
        item.Foods.Add(new FoodPortion { Order = 1, Food = "Avena", Grams = 60 });
        item.Foods.Add(new FoodPortion { Order = 2, Food = "Yogurt greco", Grams = 150 });
        var m = PushService.ForItem(item);
        Assert.Equal("07:30 · Colazione", m.Title);
        Assert.Equal("Avena 60 g, Yogurt greco 150 g", m.Body);
        Assert.Equal("/voce/7", m.Url);
    }
}
