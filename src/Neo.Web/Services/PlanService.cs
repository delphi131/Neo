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

    /// <summary>
    /// Quando cambia il menu, aggiorna i pasti da oggi in poi non ancora registrati e senza alimenti cambiati a mano.
    /// </summary>
    public async Task<int> RefreshMenuAsync()
    {
        var s = await GetSettingsAsync();
        if (s.MenuVersion >= PlanGenerator.MenuVersion) return 0;
        var today = clock.Today;
        var days = await db.PlanDays.Where(d => d.Date >= today).Include(d => d.Items).ThenInclude(i => i.Foods).AsSplitQuery().ToListAsync();
        int n = 0;
        foreach (var day in days)
        {
            var fresh = PlanGenerator.Generate(day.Date, day.Date, s.RaceDate).FirstOrDefault();
            if (fresh == null) continue;
            var newMeals = fresh.Items.Where(i => i.Type == ItemType.Meal).ToList();
            foreach (var meal in day.Items.Where(i => i.Type == ItemType.Meal && i.Status == ItemStatus.Pending && !i.Foods.Any(f => f.OriginalFood != null)))
            {
                var nm = newMeals.FirstOrDefault(x => x.Title == meal.Title && x.Time == meal.Time) ?? newMeals.FirstOrDefault(x => x.Title == meal.Title);
                if (nm == null) continue;
                db.FoodPortions.RemoveRange(meal.Foods);
                meal.Foods = nm.Foods.Select(f => new FoodPortion { Order = f.Order, Food = f.Food, Grams = f.Grams, Kcal = f.Kcal, Protein = f.Protein, Carbs = f.Carbs, Fat = f.Fat }).ToList();
                meal.Subtitle = nm.Subtitle;
                RecalcMeal(meal);
                n++;
            }
        }
        s.MenuVersion = PlanGenerator.MenuVersion;
        await db.SaveChangesAsync();
        return n;
    }

    public static void RecalcMeal(PlanItem meal)
    {
        meal.Kcal = meal.Foods.Sum(f => f.Kcal);
        meal.Protein = meal.Foods.Sum(f => f.Protein);
        meal.Carbs = meal.Foods.Sum(f => f.Carbs);
        meal.Fat = meal.Foods.Sum(f => f.Fat);
    }

    /// <summary>
    /// Cambia un alimento del pasto (o solo i grammi). Con <paramref name="alsoFuture"/> lo cambia anche negli stessi pasti
    /// dei giorni successivi non ancora registrati.
    /// </summary>
    public async Task<int> SwapFoodAsync(int portionId, string food, int grams, bool alsoFuture)
    {
        var p = await db.FoodPortions.FirstOrDefaultAsync(x => x.Id == portionId);
        if (p == null || !FoodTable.Has(food)) return 0;
        grams = Math.Clamp(grams, 1, 2000);
        var meal = await db.PlanItems.Include(i => i.PlanDay).Include(i => i.Foods).FirstAsync(i => i.Id == p.PlanItemId);
        var fromFood = p.Food;
        var fromGrams = p.Grams;
        Apply(p, food, grams);
        RecalcMeal(meal);
        int changed = 1;
        if (alsoFuture && !fromFood.Equals(food, StringComparison.OrdinalIgnoreCase))
        {
            var future = await db.PlanItems.Include(i => i.Foods)
                .Where(i => i.Type == ItemType.Meal && i.Title == meal.Title && i.Status == ItemStatus.Pending && i.PlanDay!.Date > meal.PlanDay!.Date)
                .ToListAsync();
            foreach (var m in future)
            {
                var same = m.Foods.Where(f => f.Food == fromFood).ToList();
                foreach (var f in same)
                {
                    // Stessa proporzione: se nel giorno futuro la porzione è diversa, la scala.
                    var g = fromGrams > 0 ? (int)Math.Round(grams * (decimal)f.Grams / fromGrams) : grams;
                    Apply(f, food, g);
                    changed++;
                }
                if (same.Count > 0) RecalcMeal(m);
            }
        }
        await db.SaveChangesAsync();
        return changed;
    }

    private static void Apply(FoodPortion p, string food, int grams)
    {
        if (p.OriginalFood == null && (!p.Food.Equals(food, StringComparison.OrdinalIgnoreCase) || p.Grams != grams))
        {
            p.OriginalFood = p.Food;
            p.OriginalGrams = p.Grams;
        }
        p.Food = food;
        p.Grams = grams;
        var n = FoodTable.For(food, grams);
        p.Kcal = n.Kcal; p.Protein = n.Protein; p.Carbs = n.Carbs; p.Fat = n.Fat;
        if (p.OriginalFood != null && p.OriginalFood.Equals(food, StringComparison.OrdinalIgnoreCase) && p.OriginalGrams == grams)
        {
            p.OriginalFood = null; p.OriginalGrams = null;
        }
    }

    /// <summary>Rimette l'alimento previsto dal piano.</summary>
    public async Task RestoreFoodAsync(int portionId)
    {
        var p = await db.FoodPortions.FirstOrDefaultAsync(x => x.Id == portionId);
        if (p?.OriginalFood == null) return;
        var meal = await db.PlanItems.Include(i => i.Foods).FirstAsync(i => i.Id == p.PlanItemId);
        Apply(p, p.OriginalFood, p.OriginalGrams ?? p.Grams);
        RecalcMeal(meal);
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
