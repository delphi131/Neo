using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Neo.Web.Data;
using Neo.Web.Plan;

namespace Neo.Web.Services;

public record SportDayInput(DateOnly Date, string Sport, TimeOnly Start, int Minutes, bool MoveLongRun);

public record RecalcReport(
    DateTime AtLocal, DateOnly From, DateOnly To,
    int WorkoutsDone, int WorkoutsPlanned, int ExtraWorkouts, int ExtraMinutes,
    int MealsDone, int MealsPlanned, decimal? WeightStart, decimal? WeightNow, decimal? KgPerWeek, decimal? AvgPain,
    decimal CarbFactor, decimal TrainingFactor, int DaysChanged, int MealsChanged, int WorkoutsChanged,
    List<string> Notes);

/// <summary>
/// Cambi al programma decisi da te o calcolati da Neo: ellittica al posto della corsa, giornate di sport,
/// ricalcolo di allenamenti e pasti dei giorni futuri. Non tocca mai le voci già registrate.
/// </summary>
public class TrainingService(NeoDbContext db, PlanService plan, Clock clock)
{
    // ------------------------------------------------------------------ ellittica

    /// <summary>Livello di resistenza della ellittica (manopola 1–8) per ogni zona.</summary>
    public static string EllipticalLevel(int zone) => zone switch { <= 1 => "2–3", 2 => "3–4", 3 => "5–6", _ => "7–8" };

    /// <summary>Trasforma una corsa del piano nella stessa seduta sull'ellittica (stessi tempi e zone).</summary>
    public async Task<bool> ToEllipticalAsync(int itemId)
    {
        var item = await db.PlanItems.Include(i => i.Steps).FirstOrDefaultAsync(i => i.Id == itemId);
        if (item == null || item.Status != ItemStatus.Pending || item.WorkoutKind != WorkoutKind.Run) return false;
        ApplyElliptical(item);
        await db.SaveChangesAsync();
        return true;
    }

    public static void ApplyElliptical(PlanItem item)
    {
        bool isLong = item.Title.StartsWith("Lungo");
        foreach (var s in item.Steps)
        {
            if (s.ExerciseKey is not ("run" or "walk")) continue;
            bool warm = s.ExerciseKey == "walk";
            s.ExerciseKey = "elliptical";
            s.Level = warm ? "2" : EllipticalLevel(s.Zone);
            s.Spm = null;
            if (warm) s.Name = s.Name.Replace("Camminata veloce", "Ellittica leggera").Replace("Camminata di defaticamento", "Defaticamento leggero").Replace("Camminata e mobilità", "Ellittica leggera e mobilità");
            else s.Name = s.Name.Replace("Corsa facile", "Ellittica facile").Replace("Corsa", "Ellittica").Replace("Lungo:", "Lungo sull'ellittica, al posto di");
            if (s.DurationSec == null && isLong)
            {
                // Il lungo all'aperto è a km: sull'ellittica si fa a tempo, al massimo 90'.
                var km = ParseKm(item.Title);
                s.DurationSec = Math.Min(90, (int)Math.Round(km * 6.5m)) * 60;
                s.Instructions = "Resistenza 3–4, ritmo di conversazione e costante. Sull'ellittica il lungo si ferma a 90': il resto del lavoro lo fa la regolarità.";
            }
            else if (!warm) s.Instructions = (s.Instructions ?? "") + (s.Zone >= 3 ? " Sull'ellittica: resistenza 5–6 e frequenza più alta, devi riuscire a dire solo poche parole." : " Sull'ellittica: resistenza 3–4, frequenza regolare.");
        }
        int sec = item.Steps.Sum(x => x.DurationSec ?? 60);
        item.DurationMin = (int)Math.Round(sec / 60.0);
        item.WorkoutKind = WorkoutKind.Elliptical;
        item.Title = isLong ? $"Lungo sull'ellittica {item.DurationMin}' (al posto di {ParseKmText(item.Title)} km)"
            : item.Title.Replace("Corsa facile", "Ellittica facile").Replace("Corsa con variazioni", "Ellittica con variazioni").Replace("Corsa", "Ellittica");
        item.Subtitle = "Al posto della corsa · resistenza da 1 a 8 sulla manopola";
        item.Instructions = "Stessa seduta della corsa, senza impatto sulle articolazioni. Regola la resistenza con la manopola: 2–3 recupero, 3–4 facile, 5–6 medio, 7–8 forte.\n" +
                            "Prima: un bicchiere d'acqua 30' prima. Dopo: 500 ml a sorsi nell'ora successiva.";
        item.Tag = "ellittica";
    }

    /// <summary>Durata reale stimata: il lungo è a km, quindi la calcolo a 6:30/km più riscaldamento e defaticamento.</summary>
    public static int EstimatedMinutes(PlanItem w) =>
        w.Title.StartsWith("Lungo") && w.Steps.Any(x => x.DurationSec == null)
            ? (int)Math.Round(ParseKm(w.Title) * 6.5m) + w.Steps.Where(x => x.DurationSec != null).Sum(x => x.DurationSec!.Value) / 60
            : w.DurationMin ?? 60;

    private static decimal ParseKm(string title)
    {
        var m = System.Text.RegularExpressions.Regex.Match(title, @"(\d+)");
        return m.Success ? decimal.Parse(m.Groups[1].Value) : 14;
    }

    private static string ParseKmText(string title)
    {
        var m = System.Text.RegularExpressions.Regex.Match(title, @"(\d+(?:[,–]\d+)?)\s*km");
        return m.Success ? m.Groups[1].Value : ParseKm(title).ToString();
    }

    /// <summary>Rimette la corsa prevista dal piano al posto dell'ellittica.</summary>
    public async Task<bool> BackToRunAsync(int itemId)
    {
        var item = await db.PlanItems.Include(i => i.Steps).Include(i => i.PlanDay).FirstOrDefaultAsync(i => i.Id == itemId);
        if (item == null || item.Status != ItemStatus.Pending || item.Tag != "ellittica") return false;
        var s = await plan.GetSettingsAsync();
        var original = PlanGenerator.BuildDay(item.PlanDay!.Date, s.RaceDate).Items
            .FirstOrDefault(i => i.Type == ItemType.Workout && i.WorkoutKind == WorkoutKind.Run && i.Time == item.Time);
        if (original == null) return false;
        db.WorkoutSteps.RemoveRange(item.Steps);
        CopyWorkout(original, item);
        item.Tag = null;
        await db.SaveChangesAsync();
        return true;
    }

    private static void CopyWorkout(PlanItem from, PlanItem to)
    {
        to.WorkoutKind = from.WorkoutKind; to.Title = from.Title; to.Subtitle = from.Subtitle; to.Instructions = from.Instructions;
        to.DurationMin = from.DurationMin;
        to.Steps = from.Steps.OrderBy(x => x.Order).Select(Clone).ToList();
    }

    private static WorkoutStep Clone(WorkoutStep s) => new()
    {
        Order = s.Order, Name = s.Name, ExerciseKey = s.ExerciseKey, DurationSec = s.DurationSec, Reps = s.Reps, Round = s.Round,
        Rounds = s.Rounds, Level = s.Level, Spm = s.Spm, Zone = s.Zone, IsRest = s.IsRest, Instructions = s.Instructions, Hydration = s.Hydration,
    };

    // ------------------------------------------------------------------ giornata di sport

    public static readonly (string Key, string Name)[] Sports =
    [
        ("footgolf", "Footgolf"), ("calcetto", "Calcetto"), ("padel", "Padel"), ("tennis", "Tennis"),
        ("escursione", "Escursione"), ("bici", "Uscita in bici"), ("altro", "Altro sport"),
    ];

    private static bool IsMainWorkout(PlanItem i) =>
        i.Type == ItemType.Workout && !i.IsExtra && i.WorkoutKind is WorkoutKind.Run or WorkoutKind.Rower or WorkoutKind.Elliptical or WorkoutKind.Stretching or WorkoutKind.Race;

    private static bool IsWorkoutWater(PlanItem i) => i.Type == ItemType.Hydration && i.Title is "Prima dell'allenamento" or "Dopo l'allenamento";

    /// <summary>
    /// Trasforma un giorno in giornata di sport: l'allenamento principale non ancora fatto lascia il posto allo sport,
    /// con acqua e spuntino per il campo. Se salta il lungo, lo sposta al giorno dopo.
    /// </summary>
    public async Task<string> ApplySportDayAsync(SportDayInput input)
    {
        var s = await plan.GetSettingsAsync();
        var day = await plan.GetDayAsync(input.Date);
        if (day == null) return "Questo giorno non è nel piano.";
        if (day.Items.Any(i => i.Tag == "sport"))
        {
            await UndoSportDayAsync(input.Date);
            db.ChangeTracker.Clear();
            s = await plan.GetSettingsAsync();
            day = (await plan.GetDayAsync(input.Date))!;
        }

        var sportName = Sports.FirstOrDefault(x => x.Key == input.Sport).Name ?? "Sport";
        int minutes = Math.Clamp(input.Minutes, 30, 480);
        var start = input.Start;
        var end = start.AddMinutes(minutes);

        var replaced = day.Items.Where(i => IsMainWorkout(i) && i.Status == ItemStatus.Pending).ToList();
        var longRun = replaced.FirstOrDefault(i => i.Title.StartsWith("Lungo"));
        foreach (var r in replaced) db.PlanItems.Remove(r);
        foreach (var w in day.Items.Where(i => IsWorkoutWater(i) && i.Status == ItemStatus.Pending).ToList()) db.PlanItems.Remove(w);

        bool isFoot = input.Sport == "footgolf";
        var steps = new List<WorkoutStep>
        {
            new() { Order = 0, Name = "Riscaldamento", ExerciseKey = "walk", DurationSec = 8 * 60, Zone = 1,
                Instructions = isFoot ? "Camminata svelta, rotazioni di anche e caviglie, qualche tiro leggero prima della prima buca." : "Camminata svelta e mobilità di anche e caviglie." },
            new() { Order = 1, Name = isFoot ? "Footgolf: 18 buche" : sportName, ExerciseKey = isFoot ? "footgolf" : "walk", DurationSec = (minutes - 13) * 60, Zone = 2,
                Instructions = isFoot ? "Tra una buca e l'altra cammina a passo svelto. Tiri lunghi col collo del piede, putt con l'interno." : "Ritmo tuo, divertiti.",
                Hydration = "Bevi 150–200 ml ogni 20–30 minuti (ogni 3–4 buche), anche senza sete." },
            new() { Order = 2, Name = "Stretching", ExerciseKey = "stretch", DurationSec = 5 * 60, Zone = 1,
                Instructions = "Polpacci, quadricipiti, flessori dell'anca: 30\" per lato." },
        };

        var sport = new PlanItem
        {
            PlanDayId = day.Id, Type = ItemType.Workout, WorkoutKind = WorkoutKind.Sport, Time = start, Tag = "sport",
            Title = isFoot ? "Footgolf · giornata di sport" : $"{sportName} · giornata di sport",
            Subtitle = $"{minutes / 60}h{minutes % 60:00} · al posto di: {(replaced.Count == 0 ? "nessun allenamento" : string.Join(", ", replaced.Select(r => r.Title)))}",
            Instructions = "Giornata di sport fuori programma: conta come allenamento aerobico leggero (tante ore di cammino).\n" +
                           "Porta 750 ml–1 litro d'acqua e lo spuntino. Crema solare e cappellino se c'è sole.",
            DurationMin = minutes, Steps = steps, NotifiedAtUtc = null,
        };
        db.PlanItems.Add(sport);
        db.PlanItems.Add(new PlanItem { PlanDayId = day.Id, Type = ItemType.Hydration, Time = start.AddMinutes(-30), Tag = "sport",
            Title = $"Prima del {sportName.ToLowerInvariant()}", WaterMl = 400, Subtitle = "400 ml", Instructions = "A sorsi, poi riempi la borraccia per il campo." });
        db.PlanItems.Add(new PlanItem { PlanDayId = day.Id, Type = ItemType.Hydration, Time = start.AddMinutes(minutes / 2), Tag = "sport",
            Title = "Borraccia in campo", WaterMl = 750, Subtitle = "750 ml", Instructions = "Durante il gioco: 150–200 ml ogni 3–4 buche." });
        db.PlanItems.Add(new PlanItem { PlanDayId = day.Id, Type = ItemType.Hydration, Time = end.AddMinutes(10), Tag = "sport",
            Title = $"Dopo il {sportName.ToLowerInvariant()}", WaterMl = 500, Subtitle = "500 ml", Instructions = "Nell'ora successiva, con un pizzico di sale se hai sudato molto." });
        var snack = new PlanItem
        {
            PlanDayId = day.Id, Type = ItemType.Meal, Time = start.AddMinutes(minutes / 2), Tag = "sport",
            Title = "Spuntino in campo", Subtitle = "Pane integrale, parmigiano e fette biscottate, facili da portare",
            Instructions = "Verso metà giro, con qualche sorso d'acqua.",
            Foods = [Portion(0, "pane integrale", 60), Portion(1, "parmigiano", 20), Portion(2, "fette biscottate", 20)],
        };
        PlanService.RecalcMeal(snack);
        db.PlanItems.Add(snack);

        // Pasti pensati per il lungo: la colazione cambia nome, il recupero durante il gioco lascia il posto allo spuntino in campo.
        foreach (var m in day.Items.Where(i => i.Type == ItemType.Meal && i.Status == ItemStatus.Pending).ToList())
        {
            if (m.Title.StartsWith("Prima del lungo")) m.Title = $"Colazione prima del {sportName.ToLowerInvariant()}";
            else if (m.Title.StartsWith("Dopo il lungo") || (m.Time > start && m.Time < end && m.Tag == null)) db.PlanItems.Remove(m);
        }
        day.WaterTargetMl += 1000;
        day.Notes = $"Giornata di {sportName.ToLowerInvariant()}: niente allenamento del piano, conta lo sport. Bevi spesso e mangia lo spuntino a metà giro.";

        string moved = "";
        if (longRun != null && input.MoveLongRun)
            moved = await MoveLongRunAsync(longRun, input.Date.AddDays(1));
        await db.SaveChangesAsync();
        return $"{sportName} inserito il {Ui.Short(input.Date)} alle {start:HH\\:mm}." +
               (replaced.Count > 0 ? $" Al suo posto è uscito: {string.Join(", ", replaced.Select(r => r.Title))}." : "") + moved;
    }

    private static FoodPortion Portion(int order, string food, int g)
    {
        var n = FoodTable.For(food, g);
        return new FoodPortion { Order = order, Food = food, Grams = g, Kcal = n.Kcal, Protein = n.Protein, Carbs = n.Carbs, Fat = n.Fat };
    }

    private async Task<string> MoveLongRunAsync(PlanItem longRun, DateOnly to)
    {
        var next = await plan.GetDayAsync(to);
        if (next == null) return "";
        var target = next.Items.Where(i => IsMainWorkout(i) && i.Status == ItemStatus.Pending && i.WorkoutKind != WorkoutKind.Stretching).OrderBy(i => i.Time).FirstOrDefault();
        var time = target?.Time ?? new TimeOnly(7, 0);
        if (target != null) db.PlanItems.Remove(target);
        var copy = new PlanItem
        {
            PlanDayId = next.Id, Type = ItemType.Workout, Time = time, Tag = "spostato",
        };
        CopyWorkout(longRun, copy);
        copy.Subtitle = $"Spostato da {Ui.Short(to.AddDays(-1))} per la giornata di sport" + (target != null ? $" · al posto di {target.Title}" : "");
        db.PlanItems.Add(copy);
        // La colazione si sposta a dopo il lungo, con le proteine per il recupero; l'acqua "dopo l'allenamento" segue il lungo.
        var end = time.AddMinutes(EstimatedMinutes(copy));
        var after = new TimeOnly(end.Hour, end.Minute / 5 * 5).AddMinutes(15);
        var breakfast = next.Items.Where(i => i.Type == ItemType.Meal && i.Status == ItemStatus.Pending && i.Time >= time.AddMinutes(-30) && i.Time < after)
            .OrderBy(i => i.Time).FirstOrDefault();
        if (breakfast != null)
        {
            db.PlanItems.Remove(breakfast);
            var moved = new PlanItem
            {
                PlanDayId = next.Id, Type = ItemType.Meal, Time = after, Tag = "spostato",
                Title = $"{breakfast.Title} dopo il lungo", Subtitle = breakfast.Subtitle + " + proteine per il recupero",
                Instructions = "Entro 30–45 minuti dalla fine del lungo: carboidrati e proteine per recuperare.",
                Foods = breakfast.Foods.OrderBy(f => f.Order).Select(f => Portion(f.Order, f.Food, f.Grams)).ToList(),
            };
            moved.Foods.Add(Portion(moved.Foods.Count, "proteine whey", 25));
            PlanService.RecalcMeal(moved);
            db.PlanItems.Add(moved);
        }
        foreach (var w in next.Items.Where(i => IsWorkoutWater(i) && i.Status == ItemStatus.Pending && i.Time > time && i.Time < end.AddMinutes(60)).ToList())
            db.PlanItems.Remove(w);
        db.PlanItems.Add(new PlanItem { PlanDayId = next.Id, Type = ItemType.Hydration, Time = end.AddMinutes(10), Tag = "spostato",
            Title = "Dopo il lungo", WaterMl = 600, Subtitle = "600 ml", Instructions = "Nell'ora successiva, a sorsi, con un pizzico di sale o sali minerali." });
        next.WaterTargetMl += 400;
        return $" Il {longRun.Title.ToLowerInvariant()} passa a {Ui.Short(to)} alle {time:HH\\:mm}" + (target != null ? $", al posto di {target.Title.ToLowerInvariant()}." : ".");
    }

    /// <summary>Toglie la giornata di sport e rimette gli allenamenti del piano (anche quello spostato al giorno dopo).</summary>
    public async Task UndoSportDayAsync(DateOnly date, bool save = true)
    {
        var s = await plan.GetSettingsAsync();
        foreach (var d in new[] { date, date.AddDays(1) })
        {
            var day = await plan.GetDayAsync(d);
            if (day == null) continue;
            var tag = d == date ? "sport" : "spostato";
            var mine = day.Items.Where(i => i.Tag == tag && i.Status == ItemStatus.Pending).ToList();
            if (mine.Count == 0) continue;
            db.PlanItems.RemoveRange(mine);
            var fresh = PlanGenerator.BuildDay(d, s.RaceDate);
            foreach (var orig in fresh.Items.Where(i => IsMainWorkout(i) || IsWorkoutWater(i) || i.Type == ItemType.Meal))
            {
                if (day.Items.Any(i => i.Type == orig.Type && !mine.Contains(i) && (i.Time == orig.Time && i.Title == orig.Title || (i.Type == ItemType.Meal && (i.Title == orig.Title || i.Time == orig.Time))))) continue;
                orig.PlanDayId = day.Id;
                orig.Order = 0;
                db.PlanItems.Add(orig);
            }
            if (d == date)
            {
                foreach (var m in day.Items.Where(i => i.Type == ItemType.Meal && i.Status == ItemStatus.Pending && i.Tag == null))
                {
                    var o = fresh.Items.FirstOrDefault(x => x.Type == ItemType.Meal && x.Time == m.Time);
                    if (o != null) m.Title = o.Title;
                }
                day.Notes = fresh.Notes;
            }
            day.WaterTargetMl = fresh.WaterTargetMl;
        }
        if (save) await db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ ricalcolo

    /// <summary>
    /// Guarda le ultime due settimane (allenamenti fatti, attività in più, pasti, peso, dolori) e adatta i giorni da domani:
    /// porzioni di carboidrati e durata degli allenamenti della prossima settimana. Le voci già registrate e
    /// quelle che hai cambiato a mano non vengono toccate. Ripetere il ricalcolo non accumula le modifiche.
    /// </summary>
    public async Task<RecalcReport> RecalculateAsync()
    {
        var s = await plan.GetSettingsAsync();
        var today = clock.Today;
        var from = today.AddDays(-14);
        var past = await db.PlanDays.Where(d => d.Date >= from && d.Date <= today)
            .Include(d => d.Items).ThenInclude(i => i.Report).AsSplitQuery().ToListAsync();
        var items = past.SelectMany(d => d.Items).Where(i => i.PlanDay!.Date < today || i.Status != ItemStatus.Pending).ToList();
        var notes = new List<string>();

        bool Done(PlanItem i) => i.Status is ItemStatus.Done or ItemStatus.Partial;
        var planned = items.Where(i => i.Type == ItemType.Workout && !i.IsExtra).ToList();
        var extras = items.Where(i => i.Type == ItemType.Workout && i.IsExtra && Done(i)).ToList();
        int wDone = planned.Count(Done), wTot = planned.Count;
        int extraMin = extras.Sum(e => e.Report?.ActualDurationSec / 60 ?? e.DurationMin ?? 0);
        var meals = items.Where(i => i.Type == ItemType.Meal).ToList();
        int mDone = meals.Count(Done);

        // Peso: pesate del piano e dati dell'iPhone.
        var weights = items.Where(i => i.Report?.WeightKg != null).Select(i => (Date: i.PlanDay!.Date, Kg: i.Report!.WeightKg!.Value)).ToList();
        var fromUtc = from.ToDateTime(TimeOnly.MinValue);
        var hk = await db.HealthSamples.Where(x => x.Metric == "weight" && x.StartUtc >= fromUtc).ToListAsync();
        weights.AddRange(hk.Select(x => (DateOnly.FromDateTime(clock.ToLocal(x.StartUtc)), x.Value)));
        weights = weights.OrderBy(w => w.Date).ToList();
        decimal? w0 = null, w1 = null, perWeek = null;
        if (weights.Count >= 2 && weights[^1].Date.DayNumber - weights[0].Date.DayNumber >= 5)
        {
            w0 = Avg(weights.Take(Math.Max(1, weights.Count / 3)).Select(w => w.Kg));
            w1 = Avg(weights.Skip(weights.Count - Math.Max(1, weights.Count / 3)).Select(w => w.Kg));
            var days = weights[^1].Date.DayNumber - weights[0].Date.DayNumber;
            perWeek = Math.Round((w1!.Value - w0!.Value) / days * 7, 2);
        }
        var pains = items.Where(i => i.Report?.Pain != null).Select(i => (decimal)i.Report!.Pain!.Value).ToList();
        decimal? pain = pains.Count > 0 ? Math.Round(pains.Average(), 1) : null;

        // Alimentazione: obiettivo circa -0,3/-0,6 kg a settimana finché sei sopra il peso obiettivo.
        decimal carb = 1m;
        if (perWeek is decimal kgw)
        {
            var now = w1 ?? s.StartWeightKg;
            if (kgw < -0.8m) { carb = 1.15m; notes.Add($"Stai calando {Math.Abs(kgw):0.0} kg a settimana, troppo in fretta per la preparazione: aumento i carboidrati del 15%."); }
            else if (kgw > 0.1m && now > s.TargetWeightKg) { carb = 0.9m; notes.Add($"Il peso è salito ({kgw:+0.0;-0.0} kg a settimana): riduco del 10% le porzioni di pasta, pane, riso e avena nei giorni senza lungo."); }
            else if (kgw > -0.2m && now > s.TargetWeightKg + 1) { carb = 0.95m; notes.Add("Il peso è fermo e sei sopra l'obiettivo: riduco del 5% le porzioni di carboidrati nei giorni senza lungo."); }
            else notes.Add($"Peso in linea ({kgw:+0.0;-0.0} kg a settimana): porzioni invariate.");
        }
        else notes.Add("Non ho abbastanza pesate (servono almeno due a 5 giorni di distanza): porzioni invariate. Pesati ogni mattina.");
        if (extraMin >= 120 && carb < 1.05m)
        {
            carb = Math.Max(carb, 1.0m);
            notes.Add($"Hai fatto {extraMin} minuti di attività in più: niente tagli ai carboidrati.");
        }
        if (meals.Count > 0 && mDone < meals.Count * 0.6)
            notes.Add($"Hai segnato solo {mDone} pasti su {meals.Count}: ricordati di toccare \"Mangiato\", altrimenti il resoconto delle calorie non è affidabile.");

        // Allenamento: se salti tanto o hai dolori, la prossima settimana è più leggera.
        decimal train = 1m;
        double adherence = wTot == 0 ? 1 : (double)wDone / wTot;
        if (pain >= 3.5m) { train = 0.75m; notes.Add($"Dolori medi {pain}/5: la prossima settimana gli allenamenti durano il 25% in meno. Se il dolore resta, fermati e fatti vedere."); }
        else if (wTot >= 4 && adherence < 0.5) { train = 0.8m; notes.Add($"Hai fatto {wDone} allenamenti su {wTot}: riparto più piano, la prossima settimana durano il 20% in meno."); }
        else if (wTot >= 4 && adherence < 0.75) { train = 0.9m; notes.Add($"Hai fatto {wDone} allenamenti su {wTot}: la prossima settimana durano il 10% in meno."); }
        else notes.Add(wTot == 0 ? "Nessun allenamento da valutare ancora." : $"Hai fatto {wDone} allenamenti su {wTot}: si prosegue come da piano.");
        if (extras.Count > 0) notes.Add($"Attività in più contate: {extras.Count} ({extraMin} minuti).");

        // Applico ai giorni da domani: sempre partendo dal piano originale, così i ricalcoli non si sommano.
        var future = await db.PlanDays.Where(d => d.Date > today)
            .Include(d => d.Items).ThenInclude(i => i.Foods)
            .Include(d => d.Items).ThenInclude(i => i.Steps)
            .AsSplitQuery().ToListAsync();
        int daysChanged = 0, mealsChanged = 0, workoutsChanged = 0;
        foreach (var day in future)
        {
            var fresh = PlanGenerator.BuildDay(day.Date, s.RaceDate);
            bool longDay = day.Items.Any(i => i.Type == ItemType.Workout && i.Title.StartsWith("Lungo")) || day.Items.Any(i => i.Tag == "sport");
            bool changed = false;
            foreach (var m in day.Items.Where(i => i.Type == ItemType.Meal && i.Status == ItemStatus.Pending && i.Tag is null or "ricalcolo" && i.Foods.All(f => f.OriginalFood == null)))
            {
                var o = fresh.Items.FirstOrDefault(x => x.Type == ItemType.Meal && x.Time == m.Time && x.Foods.Count == m.Foods.Count);
                if (o == null) continue;
                decimal f = longDay ? Math.Max(1m, carb) : carb;
                bool any = false;
                foreach (var (p, op) in m.Foods.OrderBy(x => x.Order).Zip(o.Foods.OrderBy(x => x.Order)))
                {
                    if (p.Food != op.Food) continue;
                    int g = FoodTable.GroupOf(p.Food) == FoodTable.Group.Carboidrati ? (int)(Math.Round(op.Grams * f / 5m) * 5) : op.Grams;
                    if (g == p.Grams) continue;
                    var n = FoodTable.For(p.Food, g);
                    p.Grams = g; p.Kcal = n.Kcal; p.Protein = n.Protein; p.Carbs = n.Carbs; p.Fat = n.Fat;
                    any = true;
                }
                if (!any) continue;
                PlanService.RecalcMeal(m);
                m.Tag = f == 1m ? null : "ricalcolo";
                mealsChanged++; changed = true;
            }
            bool nextWeek = day.Date <= today.AddDays(7);
            foreach (var w in day.Items.Where(i => i.Type == ItemType.Workout && i.Status == ItemStatus.Pending && !i.IsExtra
                                                   && i.Tag is null or "ricalcolo" or "ellittica"
                                                   && i.WorkoutKind is not (WorkoutKind.Race or WorkoutKind.Sport)))
            {
                var o = fresh.Items.FirstOrDefault(x => x.Type == ItemType.Workout && x.Time == w.Time && x.Steps.Count == w.Steps.Count);
                if (o == null) continue;
                decimal f = nextWeek ? train : 1m;
                bool any = false;
                foreach (var (st, os) in w.Steps.OrderBy(x => x.Order).Zip(o.Steps.OrderBy(x => x.Order)))
                {
                    if (os.DurationSec is not int sec || st.IsRest) continue;
                    // Riduco solo le fasi lunghe (oltre 2 minuti): ripetute e recuperi restano uguali.
                    int nsec = sec > 120 ? (int)(Math.Round(sec * f / 60m) * 60) : sec;
                    if (w.Tag == "ellittica" && st.ExerciseKey == "elliptical" && os.ExerciseKey == "run" && os.DurationSec == null) continue;
                    if (st.DurationSec == nsec) continue;
                    st.DurationSec = nsec; any = true;
                }
                if (!any) continue;
                w.DurationMin = (int)Math.Round(w.Steps.Sum(x => x.DurationSec ?? 60) / 60.0);
                if (f < 1m)
                {
                    w.Tag = w.Tag == "ellittica" ? "ellittica" : "ricalcolo";
                    var note = $"Alleggerito al {f:P0} dal ricalcolo del {Ui.Short(today)}.";
                    if (w.Subtitle == null || !w.Subtitle.Contains("Alleggerito")) w.Subtitle = (w.Subtitle == null ? note : w.Subtitle + " · " + note);
                }
                else if (w.Tag == "ricalcolo") { w.Tag = null; w.Subtitle = o.Subtitle; }
                workoutsChanged++; changed = true;
            }
            if (changed) daysChanged++;
        }

        var report = new RecalcReport(clock.Now, from, today, wDone, wTot, extras.Count, extraMin, mDone, meals.Count,
            w0 is null ? null : Math.Round(w0.Value, 1), w1 is null ? null : Math.Round(w1.Value, 1), perWeek, pain,
            carb, train, daysChanged, mealsChanged, workoutsChanged, notes);
        s.LastRecalcJson = JsonSerializer.Serialize(report);
        s.LastRecalcUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return report;
    }

    private static decimal Avg(IEnumerable<decimal> v) { var l = v.ToList(); return l.Count == 0 ? 0 : l.Average(); }

    public async Task<RecalcReport?> LastReportAsync()
    {
        var s = await plan.GetSettingsAsync();
        if (string.IsNullOrEmpty(s.LastRecalcJson)) return null;
        try { return JsonSerializer.Deserialize<RecalcReport>(s.LastRecalcJson); } catch { return null; }
    }
}
