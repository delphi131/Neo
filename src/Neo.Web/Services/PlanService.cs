using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Neo.Web.Data;
using Neo.Web.Plan;

namespace Neo.Web.Services;

public class PlanService(NeoDbContext db, Clock clock, IConfiguration config)
{
    public async Task<AppSettings> GetSettingsAsync()
    {
        var s = await db.Settings.OrderBy(x => x.Id).FirstOrDefaultAsync();
        if (s != null) return s;
        var race = DateOnly.TryParse(config["Neo:RaceDate"], out var r) ? r : new DateOnly(2027, 3, 14);
        s = new AppSettings
        {
            ApiKey = NewApiKey(),
            RaceDate = race,
            PlanStart = clock.Today,
            BirthYear = 1980,
            HeightCm = 175,
            StartWeightKg = 76,
            TargetWeightKg = 72,
        };
        db.Settings.Add(s);
        await db.SaveChangesAsync();
        return s;
    }

    public static string NewApiKey() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();

    /// <summary>Crea le giornate mancanti tra l'inizio del piano e la gara.</summary>
    public async Task EnsurePlanAsync()
    {
        var s = await GetSettingsAsync();
        var existing = (await db.PlanDays.Select(d => d.Date).ToListAsync()).ToHashSet();
        var days = PlanGenerator.Generate(s.PlanStart, s.RaceDate, s.RaceDate).Where(d => !existing.Contains(d.Date)).ToList();
        if (days.Count == 0) return;
        db.PlanDays.AddRange(days);
        await db.SaveChangesAsync();
    }

    /// <summary>Rigenera il piano dalla data indicata in poi, mantenendo le giornate con attività già registrate.</summary>
    public async Task<int> RegenerateAsync(DateOnly from)
    {
        var s = await GetSettingsAsync();
        var old = await db.PlanDays.Where(d => d.Date >= from)
            .Where(d => !d.Items.Any(i => i.Status != ItemStatus.Pending) && !d.WaterLogs.Any())
            .ToListAsync();
        db.PlanDays.RemoveRange(old);
        await db.SaveChangesAsync();
        var keep = (await db.PlanDays.Select(d => d.Date).ToListAsync()).ToHashSet();
        var start = from < s.PlanStart ? s.PlanStart : from;
        var days = PlanGenerator.Generate(start, s.RaceDate, s.RaceDate).Where(d => !keep.Contains(d.Date)).ToList();
        db.PlanDays.AddRange(days);
        await db.SaveChangesAsync();
        return days.Count;
    }

    public Task<PlanDay?> GetDayAsync(DateOnly date) => db.PlanDays
        .Include(d => d.Items).ThenInclude(i => i.Foods)
        .Include(d => d.Items).ThenInclude(i => i.Steps)
        .Include(d => d.Items).ThenInclude(i => i.Report).ThenInclude(r => r!.WatchWorkout)
        .Include(d => d.WaterLogs)
        .AsSplitQuery()
        .FirstOrDefaultAsync(d => d.Date == date);

    public Task<PlanItem?> GetItemAsync(int id) => db.PlanItems
        .Include(i => i.PlanDay)
        .Include(i => i.Foods)
        .Include(i => i.Steps)
        .Include(i => i.Report).ThenInclude(r => r!.WatchWorkout)
        .AsSplitQuery()
        .FirstOrDefaultAsync(i => i.Id == id);
}
