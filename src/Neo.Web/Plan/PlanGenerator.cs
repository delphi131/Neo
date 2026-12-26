using Neo.Web.Data;

namespace Neo.Web.Plan;

/// <summary>
/// Trasforma il piano (vogatore + corsa + calisthenics + alimentazione) in giornate concrete,
/// con orari, pasti, acqua, controlli e allenamenti guidati passo per passo.
/// </summary>
public static class PlanGenerator
{
    // 13 settimane fino alla gara: minuti di vogatore, lungo di corsa (km), tipo settimana.
    private static readonly (int RowMin, string LongKm, int LongKmNum, char Kind)[] Weeks =
    [
        (150, "14", 14, 'n'), (160, "16", 16, 'n'), (170, "18", 18, 'n'), (120, "14", 14, 'd'),
        (175, "20", 20, 'n'), (185, "22", 22, 'n'), (195, "24", 24, 'n'), (135, "18", 18, 'd'),
        (200, "26", 26, 'n'), (200, "28", 28, 'n'), (190, "30–32", 31, 'n'), (130, "20", 20, 'd'),
        (60, "42,2", 42, 'r'),
    ];

    public static DateOnly Week1Monday(DateOnly raceDate)
    {
        int back = ((int)raceDate.DayOfWeek + 6) % 7; // giorni dal lunedì
        return raceDate.AddDays(-back).AddDays(-7 * 12);
    }

    public static int WeekNumber(DateOnly date, DateOnly raceDate)
    {
        int w = (date.DayNumber - Week1Monday(raceDate).DayNumber) / 7 + 1;
        if (date < Week1Monday(raceDate)) w = 1;
        return Math.Clamp(w, 1, 13);
    }

    public static List<PlanDay> Generate(DateOnly from, DateOnly to, DateOnly raceDate)
    {
        var days = new List<PlanDay>();
        for (var d = from; d <= to && d <= raceDate; d = d.AddDays(1))
            days.Add(BuildDay(d, raceDate));
        return days;
    }

    private static string PhaseFor(int week, char kind) => kind switch
    {
        'r' => "Settimana della gara",
        _ when week == 12 => "Scarico pre-gara",
        'd' => "Settimana di scarico",
        _ when week <= 7 => "Base",
        _ => "Costruzione",
    };

    public static PlanDay BuildDay(DateOnly date, DateOnly raceDate)
    {
        int week = WeekNumber(date, raceDate);
        var w = Weeks[week - 1];
        bool deload = w.Kind == 'd';
        bool build = week >= 8;
        int month = week <= 4 ? 1 : week <= 8 ? 2 : 3;
        int dow = ((int)date.DayOfWeek + 6) % 7; // 0 = lunedì
        bool isRace = date == raceDate;

        var day = new PlanDay
        {
            Date = date,
            WeekNumber = week,
            Phase = PhaseFor(week, w.Kind),
            IsDeload = deload || week >= 12,
        };

        var items = new List<PlanItem>();
        var workouts = new List<PlanItem>();
        int water = 2500;

        if (w.Kind == 'r') BuildRaceWeek(dow, isRace, workouts, ref water);
        else if (week == 12) BuildTaperWeek(dow, w, workouts, ref water);
        else BuildNormalWeek(dow, week, w, deload, build, month, workouts, ref water);

        items.AddRange(workouts);
        items.AddRange(Meals(dow, isRace, w.Kind == 'r'));
        items.AddRange(Hydration(workouts, water));
        items.AddRange(Checks(dow));

        var main = workouts.FirstOrDefault(x => x.WorkoutKind is WorkoutKind.Rower or WorkoutKind.Run or WorkoutKind.Race)
                   ?? workouts.FirstOrDefault();
        day.Title = main?.Title ?? "Riposo";
        day.WaterTargetMl = water;

        int order = 0;
        foreach (var it in items.OrderBy(i => i.Time).ThenBy(i => i.Type))
        {
            it.Order = order++;
            day.Items.Add(it);
        }
        var meals = day.Items.Where(i => i.Type == ItemType.Meal).ToList();
        day.TargetKcal = meals.Sum(m => m.Kcal);
        day.TargetProtein = (int)meals.Sum(m => m.Protein);
        day.TargetCarbs = (int)meals.Sum(m => m.Carbs);
        day.TargetFat = (int)meals.Sum(m => m.Fat);
        day.Notes = DayNote(dow, week, w.Kind, isRace);
        return day;
    }

    private static string DayNote(int dow, int week, char kind, bool isRace)
    {
        if (isRace) return "Giorno della gara. Parti piano: i primi 5 km più lenti del ritmo obiettivo. Bevi a ogni ristoro.";
        if (kind == 'r') return "Settimana della gara: poco volume, tanto riposo, carboidrati in aumento da venerdì.";
        if (week == 12) return "Scarico pre-gara: vogatore solo facile, volume ridotto del 40%.";
        if (kind == 'd') return "Settimana di scarico: carico ridotto del 30% per recuperare e assorbire il lavoro.";
        return dow switch
        {
            5 or 6 => "Oggi non sei in deficit: carboidrati in più per il lungo.",
            4 => "Giorno di riposo: muoviti comunque, una camminata di 20–30 minuti va benissimo.",
            _ => "Giorno in leggero deficit: proteine a ogni pasto, verdure a volontà.",
        };
    }

    // ------------------------------------------------------------------ settimane

    private static void BuildNormalWeek(int dow, int week, (int RowMin, string LongKm, int LongKmNum, char Kind) w, bool deload, bool build, int month, List<PlanItem> list, ref int water)
    {
        int easyMin = deload ? 30 : week <= 3 ? 35 : week <= 7 ? 40 : 45;
        switch (dow)
        {
            case 0:
                list.Add(RowEasy(T(7, 0), easyMin, withPushups: true));
                list.Add(Calisthenics('A', T(21, 0), month, deload));
                water = 3000; break;
            case 1:
                if (build && !deload && week % 2 == 1) list.Add(RowPyramid(T(7, 0)));
                else list.Add(RowIntervals(T(7, 0), reps: deload ? 4 : build ? 8 : 6, strongLevel: build ? "10" : "9"));
                list.Add(Calisthenics('C', T(21, 0), month, deload));
                water = 3000; break;
            case 2:
                list.Add(RunEasy(T(18, 0), deload ? 35 : week <= 3 ? 40 : week <= 7 ? 45 : 50));
                list.Add(Calisthenics('B', T(21, 30), month, deload));
                water = 2800; break;
            case 3:
                list.Add(RowTempo(T(7, 0), blocks: deload ? 2 : 3, blockMin: build ? 12 : 10));
                list.Add(Calisthenics('A', T(21, 0), month, deload));
                water = 3000; break;
            case 4:
                list.Add(Stretching(T(18, 30), 20, "Camminata facile 20' e stretching", withWalk: true));
                list.Add(Calisthenics('C', T(21, 0), month, deload));
                break;
            case 5:
                list.Add(RunVariations(T(9, 0), deload ? 35 : 45));
                water = 2800; break;
            case 6:
                list.Add(LongRun(T(8, 45), w.LongKm, w.LongKmNum));
                list.Add(Stretching(T(18, 0), 10, "Stretching dopo il lungo"));
                water = 3200; break;
        }
    }

    private static void BuildTaperWeek(int dow, (int RowMin, string LongKm, int LongKmNum, char Kind) w, List<PlanItem> list, ref int water)
    {
        switch (dow)
        {
            case 0: list.Add(RowEasy(T(7, 0), 30, false)); list.Add(Calisthenics('C', T(21, 0), 3, true)); water = 2800; break;
            case 1: list.Add(RowIntervals(T(7, 0), reps: 4, strongLevel: "8")); water = 2800; break;
            case 2: list.Add(RunEasy(T(18, 0), 35)); list.Add(Calisthenics('B', T(21, 30), 3, true)); water = 2800; break;
            case 3: list.Add(RowEasy(T(7, 0), 30, false)); water = 2800; break;
            case 4: list.Add(Stretching(T(18, 30), 20, "Camminata facile 20' e stretching", withWalk: true)); break;
            case 5: list.Add(RunVariations(T(9, 0), 30)); water = 2800; break;
            case 6: list.Add(LongRun(T(8, 45), w.LongKm, w.LongKmNum)); list.Add(Stretching(T(18, 0), 10, "Stretching dopo il lungo")); water = 3200; break;
        }
    }

    private static void BuildRaceWeek(int dow, bool isRace, List<PlanItem> list, ref int water)
    {
        switch (dow)
        {
            case 0: list.Add(RowEasy(T(7, 0), 25, false)); water = 2800; break;
            case 1:
            {
                var run = RunEasy(T(18, 0), 30);
                run.Title = "Corsa 30' con 4 allunghi a ritmo gara";
                run.Steps.Insert(2, Step("Allunghi a ritmo gara", "run", 4 * 60, zone: 3, instr: "4 volte 1' al ritmo che vuoi tenere in gara, con 1' facile in mezzo."));
                list.Add(run); water = 2800; break;
            }
            case 2: list.Add(RowEasy(T(7, 0), 20, false)); water = 2800; break;
            case 3: list.Add(RunEasy(T(18, 0), 20)); water = 2800; break;
            case 4: list.Add(Stretching(T(18, 30), 15, "Riposo attivo: camminata e mobilità", withWalk: true)); water = 3000; break;
            case 5:
            {
                var run = RunEasy(T(9, 0), 15);
                run.Title = "Sgambata 15' + 4 allunghi";
                list.Add(run); water = 3000; break;
            }
            case 6 when isRace: list.Add(Race(T(8, 0))); water = 3500; break;
        }
    }

    // ------------------------------------------------------------------ allenamenti

    private const string PreRow = "Prima: se è mattina presto basta un bicchiere d'acqua; per le ripetute mangia qualcosa di leggero 30–60' prima (pane e miele o due fette biscottate).";
    private const string PostRow = "Dopo: bevi 500 ml nell'ora successiva, a sorsi. Fai colazione entro 45 minuti, con proteine (yogurt, latte, uova).";

    private static PlanItem Workout(WorkoutKind k, TimeOnly t, string title, string sub, string instr, List<WorkoutStep> steps)
    {
        for (int i = 0; i < steps.Count; i++) steps[i].Order = i;
        int sec = steps.Sum(s => s.DurationSec ?? 60);
        return new PlanItem
        {
            Type = ItemType.Workout, WorkoutKind = k, Time = t, Title = title, Subtitle = sub,
            Instructions = instr, Steps = steps, DurationMin = (int)Math.Ceiling(sec / 60.0),
        };
    }

    private static WorkoutStep Step(string name, string key, int? sec, int zone = 2, string? level = null, string? spm = null,
        string? reps = null, string? instr = null, bool rest = false, int? round = null, int? rounds = null, string? hydration = null) => new()
    {
        Name = name, ExerciseKey = key, DurationSec = sec, Zone = zone, Level = level, Spm = spm, Reps = reps,
        Instructions = instr, IsRest = rest, Round = round, Rounds = rounds, Hydration = hydration,
    };

    private static PlanItem RowEasy(TimeOnly t, int min, bool withPushups)
    {
        var steps = new List<WorkoutStep>
        {
            Step("Riscaldamento", "row", 5 * 60, 1, "3–4", "18–20", instr: "Tecnica pulita, nessuna fretta."),
            Step("Vogata facile", "row", (min - 8) * 60, 2, "5", "20–22", instr: "Ritmo costante, devi riuscire a parlare in frasi intere. Concentrati su gambe → busto → braccia.",
                hydration: min >= 35 ? "Bevi 2–3 sorsi ogni 15 minuti." : null),
            Step("Defaticamento", "row", 3 * 60, 1, "3", "18", instr: "Rallenta e lascia scendere il battito."),
        };
        if (withPushups)
            steps.Add(Step("Piegamenti", "push", null, 3, reps: "3×15", instr: "3 serie da 15 (anche sulle ginocchia), 45\" di pausa tra le serie."));
        return Workout(WorkoutKind.Rower, t, $"Vogatore facile {min}'", "Livello 5 · 20–22 colpi/min", PreRow + "\n" + PostRow, steps);
    }

    private static PlanItem RowIntervals(TimeOnly t, int reps, string strongLevel)
    {
        var steps = new List<WorkoutStep>
        {
            Step("Riscaldamento", "row", 10 * 60, 2, "5", "20–22", instr: "Gli ultimi 2 minuti un po' più svelti per preparare il cuore."),
        };
        for (int i = 1; i <= reps; i++)
        {
            steps.Add(Step($"Forte {i}/{reps}", "row", 120, 4, strongLevel, "26–28", instr: "Spinta potente con le gambe, solo qualche parola possibile.", round: i, rounds: reps));
            steps.Add(Step($"Recupero {i}/{reps}", "row", 120, 1, "4", "18–20", instr: "Vogata lenta, respira col naso.", rest: true, round: i, rounds: reps,
                hydration: i % 3 == 0 ? "Un sorso d'acqua adesso." : null));
        }
        steps.Add(Step("Defaticamento", "row", 5 * 60, 1, "3–4", "18–20"));
        return Workout(WorkoutKind.Rower, t, $"Ripetute vogatore {reps}×2'", $"2' livello {strongLevel} · 2' livello 4", PreRow + "\n" + PostRow, steps);
    }

    private static PlanItem RowPyramid(TimeOnly t)
    {
        var steps = new List<WorkoutStep> { Step("Riscaldamento", "row", 10 * 60, 2, "5", "20–22") };
        int[] p = [1, 2, 3, 4, 3, 2, 1];
        for (int i = 0; i < p.Length; i++)
        {
            steps.Add(Step($"Forte {p[i]}'", "row", p[i] * 60, 4, p[i] == 1 ? "10" : "9", "26–28", round: i + 1, rounds: p.Length));
            steps.Add(Step("Recupero", "row", p[i] * 30, 1, "4", "18–20", rest: true, round: i + 1, rounds: p.Length,
                hydration: p[i] >= 3 ? "Un sorso d'acqua." : null));
        }
        steps.Add(Step("Defaticamento", "row", 5 * 60, 1, "3–4", "18–20"));
        return Workout(WorkoutKind.Rower, t, "Piramide al vogatore", "1-2-3-4-3-2-1' forte · livello 9", PreRow + "\n" + PostRow, steps);
    }

    private static PlanItem RowTempo(TimeOnly t, int blocks, int blockMin)
    {
        var steps = new List<WorkoutStep> { Step("Riscaldamento", "row", 8 * 60, 2, "5", "20–22") };
        for (int i = 1; i <= blocks; i++)
        {
            steps.Add(Step($"Ritmo medio {i}/{blocks}", "row", blockMin * 60, 3, "7", "24–25", instr: "Ritmo che riesci a tenere uguale per tutto il blocco, frasi corte.", round: i, rounds: blocks,
                hydration: "A metà blocco, se ti serve, un sorso."));
            if (i < blocks) steps.Add(Step("Recupero", "row", 120, 1, "4", "18–20", rest: true, hydration: "Bevi 2–3 sorsi."));
        }
        steps.Add(Step("Defaticamento", "row", 3 * 60, 1, "3", "18"));
        return Workout(WorkoutKind.Rower, t, $"Vogatore ritmo {blocks}×{blockMin}'", "Livello 7 · 24 colpi/min", PreRow + "\n" + PostRow, steps);
    }

    private const string PreRun = "Prima: mangia carboidrati 1–2 ore prima (pane e miele, fette biscottate). Bevi 250 ml 30 minuti prima.";
    private const string PostRun = "Dopo: 500 ml d'acqua a sorsi nell'ora successiva; se hai sudato molto aggiungi un pizzico di sale o sali minerali. Proteine e carboidrati entro un'ora.";

    private static PlanItem RunEasy(TimeOnly t, int min) => Workout(WorkoutKind.Run, t, $"Corsa facile {min}'", "Con la pioggia: vogatore facile, stessa durata",
        PreRun + "\n" + PostRun,
        [
            Step("Camminata veloce", "walk", 3 * 60, 1),
            Step("Corsa facile", "run", (min - 3) * 60, 2, instr: "Ritmo di conversazione. Se non riesci a parlare, rallenta.",
                hydration: min >= 45 ? "Oltre i 45': porta acqua e bevi 150 ml a metà." : null),
            Step("Camminata di defaticamento", "walk", 3 * 60, 1),
        ]);

    private static PlanItem RunVariations(TimeOnly t, int min)
    {
        int reps = min >= 45 ? 5 : 3;
        var steps = new List<WorkoutStep> { Step("Corsa facile di riscaldamento", "run", 10 * 60, 2) };
        for (int i = 1; i <= reps; i++)
        {
            steps.Add(Step($"Ritmo maratona {i}/{reps}", "run", 3 * 60, 3, instr: "Il ritmo che pensi di tenere in gara: impegnativo ma controllato.", round: i, rounds: reps));
            steps.Add(Step($"Lento {i}/{reps}", "run", 2 * 60, 1, rest: true, round: i, rounds: reps));
        }
        steps.Add(Step("Corsa facile di defaticamento", "run", Math.Max(5, min - 10 - reps * 5) * 60, 2));
        return Workout(WorkoutKind.Run, t, $"Corsa con variazioni {min}'", "Oppure vogatore progressivo 40'", PreRun + "\n" + PostRun, steps);
    }

    private static PlanItem LongRun(TimeOnly t, string km, int kmNum)
    {
        int estMin = (int)Math.Round(kmNum * 6.5);
        var steps = new List<WorkoutStep>
        {
            Step("Camminata e mobilità", "walk", 5 * 60, 1, instr: "Ruota caviglie e anche, qualche slancio delle gambe."),
            Step($"Lungo: {km} km facili", "run", null, 2,
                instr: $"Ritmo facile e costante, circa {estMin / 60}h{estMin % 60:00}' a 6:30/km. Premi Fatto quando hai finito i km.",
                hydration: "Bevi 150–200 ml ogni 20 minuti, a piccoli sorsi." + (kmNum >= 18 ? " Dopo 60' prendi un gel o 30 g di carboidrati ogni 40'." : "")),
            Step("Camminata di defaticamento", "walk", 5 * 60, 1),
        };
        var item = Workout(WorkoutKind.Run, t, $"Lungo di corsa {km} km", "Sempre di corsa: con la pioggia max 60–75' di vogatore, una volta al mese",
            "Prima: colazione ricca di carboidrati 2 ore prima, 400 ml d'acqua entro 1 ora prima.\nDurante: porta acqua o pianifica fontanelle.\n" + PostRun, steps);
        item.DurationMin = estMin + 10;   // il lungo è a km: durata stimata a 6:30/km
        return item;
    }

    private static PlanItem Race(TimeOnly t) => Workout(WorkoutKind.Race, t, "MARATONA DI ROMA 42,2 km", "Il giorno che stavi preparando",
        "Prima: colazione 3 ore prima (pane e miele), 500 ml d'acqua entro 2 ore prima, poi solo sorsi.\nDurante: bevi a ogni ristoro (150–200 ml), un gel ogni 40' a partire dal 45'.\nDopo: acqua, sali e carboidrati subito; proteine entro 2 ore.",
        [
            Step("Partenza controllata", "run", null, 2, instr: "Primi 5 km più lenti del ritmo obiettivo, non farti trascinare."),
            Step("Dal 5° al 30° km", "run", null, 3, instr: "Ritmo gara costante, bevi a ogni ristoro.", hydration: "150–200 ml a ogni ristoro, gel ogni 40'."),
            Step("Dal 30° all'arrivo", "run", null, 3, instr: "Stringi i denti, passo corto, braccia attive."),
        ]);

    private static PlanItem Stretching(TimeOnly t, int min, string title, bool withWalk = false)
    {
        var steps = new List<WorkoutStep>();
        if (withWalk) steps.Add(Step("Camminata facile", "walk", 20 * 60, 1));
        steps.Add(Step("Polpacci", "stretch", 60, 1, instr: "Mani al muro, gamba dietro tesa, tallone a terra. 30\" per lato."));
        steps.Add(Step("Flessori dell'anca", "stretch", 60, 1, instr: "Affondo con ginocchio a terra, spingi il bacino avanti. 30\" per lato."));
        steps.Add(Step("Femorali", "stretch", 60, 1, instr: "Seduto, gamba tesa, busto avanti a schiena dritta. 30\" per lato."));
        steps.Add(Step("Glutei", "stretch", 60, 1, instr: "Supino, caviglia sul ginocchio opposto, tira verso il petto. 30\" per lato."));
        if (min >= 15 || withWalk) steps.Add(Step("Schiena e dorsali", "stretch", 60, 1, instr: "In ginocchio, siediti sui talloni e allunga le braccia avanti a terra."));
        return Workout(WorkoutKind.Stretching, t, title, $"{min}' di allungamento", "Stretching dolce: tensione sopportabile, mai dolore.", steps);
    }

    private static PlanItem Calisthenics(char kind, TimeOnly t, int month, bool easy)
    {
        int plank = month switch { 1 => 30, 2 => 45, _ => 60 };
        int side = month switch { 1 => 20, 2 => 30, _ => 40 };
        string push = month switch { 1 => "8–10", 2 => "12–15", _ => "15" };
        string wide = month switch { 1 => "8", 2 => "10", _ => "12" };
        var steps = new List<WorkoutStep>();
        string title, sub;
        int rounds;
        (string name, string key, int? sec, string? reps, string instr)[] ex;
        switch (kind)
        {
            case 'A':
                title = "Sera A · petto e fianchi"; rounds = month == 3 ? 4 : 3;
                ex =
                [
                    ("Piegamenti", "push", null, push, "Corpo dritto, scendi fino a 5 cm dal pavimento."),
                    ("Piegamenti larghi", "wide", null, wide, "Mani più larghe delle spalle: lavora di più il petto."),
                    ("Plank sugli avambracci", "plank", plank, null, "Pancia dentro, glutei stretti, non alzare il sedere."),
                    ("Plank laterale destro", "side", side, null, "Anca alta: lavora i fianchi."),
                    ("Plank laterale sinistro", "side", side, null, "Anca alta: lavora i fianchi."),
                    ("Mountain climber", "climb", null, month == 1 ? "20" : month == 2 ? "24" : "30", "Lenti e controllati, totali."),
                ];
                break;
            case 'B':
                title = "Sera B · core e gambe da runner"; rounds = 3;
                ex =
                [
                    ("Ponte glutei", "bridge", null, month == 3 ? "20" : "15", "2\" di tenuta in alto."),
                    ("Affondo indietro", "lunge", null, month == 1 ? "10 per gamba" : "12 per gamba", "Ginocchio davanti sopra la caviglia."),
                    ("Dead bug", "dead", null, month == 3 ? "12 per lato" : "10 per lato", "Schiena incollata a terra."),
                    ("Bird dog", "bird", null, month == 1 ? "8 per lato" : "10 per lato", "Braccio e gamba opposti."),
                ];
                break;
            default:
                title = "Sera C · plank 10 minuti"; rounds = 2;
                ex =
                [
                    ("Plank frontale", "plank", plank, null, "Respira, non andare in apnea."),
                    ("Plank laterale destro", "side", side, null, "Anca alta."),
                    ("Plank laterale sinistro", "side", side, null, "Anca alta."),
                    ("Plank con tocco spalla", "taps", null, month == 1 ? "20" : month == 2 ? "24" : "30", "Tocchi alternati, bacino fermo."),
                    ("Piegamenti lenti", "slowpush", null, month == 1 ? "6" : month == 2 ? "8" : "10", "3\" per scendere."),
                ];
                break;
        }
        if (easy) rounds = Math.Max(2, rounds - 1);
        for (int r = 1; r <= rounds; r++)
        {
            foreach (var e in ex)
                steps.Add(Step(e.name, e.key, e.sec, e.sec.HasValue ? 3 : 2, reps: e.reps, instr: e.instr, round: r, rounds: rounds));
            if (r < rounds) steps.Add(Step($"Riposo fine giro {r}", "rest", 60, 1, rest: true, round: r, rounds: rounds, hydration: "Un sorso d'acqua se vuoi."));
        }
        sub = $"{rounds} giri · plank {plank}\" · laterale {side}\"";
        return Workout(WorkoutKind.Calisthenics, t, title, sub,
            "Passa da un esercizio al successivo senza fermarti, riposa 1' alla fine del giro. Niente fiatone: movimenti controllati. Alla fine 5' di stretching di anche e polpacci.",
            steps);
    }

    // ------------------------------------------------------------------ pasti

    /// <summary>Aumenta quando cambia il menu: all'avvio Neo aggiorna i pasti dei giorni futuri.</summary>
    public const int MenuVersion = 2;   // 2: niente frutta

    private record MealT(int H, int M, string Name, string Desc, (string Food, int G)[] Foods);

    private static readonly MealT[][] Menu =
    [
        // Lunedì
        [
            new(7, 50, "Colazione", "Yogurt con avena e noci, fette biscottate", [("yogurt greco 0%", 200), ("fiocchi d'avena", 50), ("noci", 10), ("fette biscottate", 30)]),
            new(10, 30, "Spuntino", "Gallette di riso e fiocchi di latte", [("gallette di riso", 20), ("fiocchi di latte", 100)]),
            new(13, 0, "Pranzo", "Pasta integrale al pomodoro e tonno, insalata", [("pasta integrale", 80), ("passata di pomodoro", 100), ("tonno al naturale", 80), ("verdure", 200), ("olio extravergine", 10)]),
            new(16, 30, "Merenda", "Pane integrale e bresaola", [("pane integrale", 40), ("bresaola", 40)]),
            new(20, 0, "Cena", "Pollo alla piastra, patate al forno, verdure", [("petto di pollo", 180), ("patate", 250), ("verdure", 250), ("olio extravergine", 10)]),
            new(21, 45, "Sera", "Fiocchi di latte", [("fiocchi di latte", 150)]),
        ],
        // Martedì
        [
            new(6, 30, "Prima delle ripetute", "Pane con miele", [("pane comune", 35), ("miele", 15)]),
            new(8, 0, "Colazione dopo", "Latte con proteine e avena", [("latte parzialmente scremato", 250), ("proteine whey", 25), ("fiocchi d'avena", 55)]),
            new(13, 0, "Pranzo", "Riso e lenticchie con verdure e parmigiano", [("riso basmati", 70), ("lenticchie secche", 50), ("verdure", 200), ("olio extravergine", 10), ("parmigiano", 10)]),
            new(16, 30, "Merenda", "Yogurt greco con avena e miele", [("yogurt greco 0%", 170), ("fiocchi d'avena", 20), ("miele", 10)]),
            new(20, 0, "Cena", "Salmone al forno, pane integrale, verdure", [("salmone", 180), ("pane integrale", 60), ("verdure", 250), ("olio extravergine", 5)]),
        ],
        // Mercoledì
        [
            new(7, 30, "Colazione", "Pane integrale e miele, yogurt", [("pane integrale", 70), ("miele", 15), ("yogurt greco 0%", 170)]),
            new(10, 30, "Spuntino", "Gallette di riso e noci", [("gallette di riso", 25), ("noci", 15)]),
            new(13, 0, "Pranzo", "Farro con ceci e verdure", [("farro", 80), ("ceci lessati", 150), ("verdure", 200), ("olio extravergine", 10)]),
            new(19, 0, "Dopo la corsa", "Latte con proteine", [("latte parzialmente scremato", 250), ("proteine whey", 25)]),
            new(20, 30, "Cena", "Frittata di 3 uova con verdure, pane integrale", [("uova", 180), ("verdure", 250), ("pane integrale", 50), ("olio extravergine", 5)]),
            new(22, 0, "Sera", "Fiocchi di latte", [("fiocchi di latte", 150)]),
        ],
        // Giovedì
        [
            new(7, 50, "Colazione", "Yogurt con avena e noci, fette biscottate", [("yogurt greco 0%", 200), ("fiocchi d'avena", 60), ("noci", 10), ("fette biscottate", 30)]),
            new(10, 30, "Spuntino", "Pane integrale e bresaola", [("pane integrale", 40), ("bresaola", 50)]),
            new(13, 0, "Pranzo", "Pasta al pomodoro, tacchino ai ferri, insalata", [("pasta di semola", 80), ("passata di pomodoro", 100), ("parmigiano", 10), ("fesa di tacchino", 120), ("verdure", 200), ("olio extravergine", 10)]),
            new(16, 30, "Merenda", "Yogurt greco con avena", [("yogurt greco 0%", 150), ("fiocchi d'avena", 20)]),
            new(20, 0, "Cena", "Merluzzo al forno con patate e verdure", [("merluzzo", 220), ("patate", 250), ("verdure", 250), ("olio extravergine", 10)]),
        ],
        // Venerdì
        [
            new(7, 30, "Colazione", "Yogurt con avena e noci", [("yogurt greco 0%", 200), ("fiocchi d'avena", 60), ("noci", 10)]),
            new(10, 30, "Spuntino", "Gallette di riso e fiocchi di latte", [("gallette di riso", 20), ("fiocchi di latte", 100)]),
            new(13, 0, "Pranzo", "Insalatona con tonno, uovo e pane integrale", [("tonno al naturale", 80), ("uova", 60), ("verdure", 250), ("pane integrale", 60), ("olio extravergine", 10)]),
            new(16, 30, "Merenda", "Fiocchi di latte e gallette di riso", [("fiocchi di latte", 150), ("gallette di riso", 20)]),
            new(20, 0, "Cena", "Tagliata di manzo, patate, verdure", [("manzo magro", 180), ("patate", 200), ("verdure", 300), ("olio extravergine", 10)]),
            new(21, 45, "Sera", "Un quadratino di fondente", [("cioccolato fondente 85%", 10)]),
        ],
        // Sabato
        [
            new(7, 30, "Colazione", "Pane integrale e miele, yogurt, fette biscottate", [("pane integrale", 80), ("miele", 20), ("yogurt greco 0%", 200), ("fette biscottate", 30)]),
            new(10, 30, "Spuntino", "Gallette di riso e noci", [("gallette di riso", 25), ("noci", 15)]),
            new(13, 0, "Pranzo", "Riso basmati con pollo e verdure", [("riso basmati", 100), ("petto di pollo", 150), ("verdure", 200), ("olio extravergine", 10)]),
            new(16, 30, "Merenda", "Latte con proteine e avena", [("latte parzialmente scremato", 250), ("proteine whey", 25), ("fiocchi d'avena", 30)]),
            new(20, 0, "Cena", "Pasta al pomodoro e parmigiano, merluzzo, poche verdure cotte", [("pasta di semola", 110), ("passata di pomodoro", 150), ("parmigiano", 15), ("olio extravergine", 10), ("merluzzo", 150), ("verdure", 150)]),
        ],
        // Domenica
        [
            new(6, 45, "Prima del lungo", "Pane e miele, 2 ore prima", [("pane comune", 100), ("miele", 30)]),
            new(11, 30, "Dopo il lungo", "Latte con proteine e avena", [("latte parzialmente scremato", 300), ("proteine whey", 30), ("fiocchi d'avena", 40)]),
            new(13, 30, "Pranzo", "Pasta al ragù magro con parmigiano, insalata", [("pasta di semola", 100), ("macinato magro di manzo", 100), ("passata di pomodoro", 150), ("parmigiano", 10), ("olio extravergine", 10), ("verdure", 200)]),
            new(17, 0, "Merenda", "Yogurt greco e miele", [("yogurt greco 0%", 150), ("miele", 10)]),
            new(20, 30, "Cena", "Pizza margherita (la cena libera della settimana)", [("pizza margherita", 320)]),
        ],
    ];

    private static readonly MealT[] RaceDayMenu =
    [
        new(5, 0, "Colazione pre-gara", "3 ore prima: pane e miele. Niente cibi nuovi.", [("pane comune", 120), ("miele", 35)]),
        new(7, 15, "Ultimo spuntino", "45' prima del via: mezzo gel o due fette biscottate", [("fette biscottate", 20)]),
        new(13, 30, "Pranzo di recupero", "Pasta al pomodoro e parmigiano, pollo", [("pasta di semola", 120), ("passata di pomodoro", 150), ("parmigiano", 15), ("petto di pollo", 150), ("olio extravergine", 10)]),
        new(17, 0, "Merenda", "Yogurt, avena e miele", [("yogurt greco 0%", 200), ("fiocchi d'avena", 30), ("miele", 20)]),
        new(20, 30, "Cena", "Pizza margherita: te la sei meritata", [("pizza margherita", 350)]),
    ];

    private static IEnumerable<PlanItem> Meals(int dow, bool isRace, bool raceWeek)
    {
        var menu = isRace ? RaceDayMenu : Menu[dow];
        foreach (var m in menu)
        {
            var foods = m.Foods.Select((f, i) =>
            {
                int g = f.G;
                // Carico di carboidrati negli ultimi due giorni prima della gara.
                if (raceWeek && dow is 4 or 5 && f.Food is "pasta di semola" or "riso basmati" or "pane integrale") g = (int)(g * 1.3);
                var n = FoodTable.For(f.Food, g);
                return new FoodPortion { Order = i, Food = f.Food, Grams = g, Kcal = n.Kcal, Protein = n.Protein, Carbs = n.Carbs, Fat = n.Fat };
            }).ToList();
            yield return new PlanItem
            {
                Type = ItemType.Meal, Time = T(m.H, m.M), Title = m.Name, Subtitle = m.Desc, Foods = foods,
                Kcal = foods.Sum(f => f.Kcal), Protein = foods.Sum(f => f.Protein), Carbs = foods.Sum(f => f.Carbs), Fat = foods.Sum(f => f.Fat),
                Instructions = "Grammi a crudo. Verdure a volontà, olio misurato (1 cucchiaio = 10 g). Bevi un bicchiere d'acqua durante il pasto." +
                               (raceWeek && dow is 4 or 5 ? "\nCarico di carboidrati per la gara: porzioni di pasta, riso e pane aumentate del 30%, poche fibre." : ""),
            };
        }
    }

    // ------------------------------------------------------------------ acqua

    private static IEnumerable<PlanItem> Hydration(List<PlanItem> workouts, int target)
    {
        var list = new List<PlanItem>
        {
            Water(T(6, 40), "Al risveglio", 300, "Un bicchiere grande a temperatura ambiente, a piccoli sorsi, prima del caffè."),
            Water(T(11, 0), "Metà mattina", 400, "Tieni la borraccia sulla scrivania e bevi a sorsi nell'ora."),
            Water(T(15, 30), "Pomeriggio", 400, "A sorsi. Se l'urina è scura, bevi un bicchiere in più."),
            Water(T(21, 15), "Sera", 200, "Poco, per non svegliarti di notte. Stop un'ora prima di dormire."),
        };
        foreach (var w in workouts.Where(x => x.WorkoutKind is WorkoutKind.Rower or WorkoutKind.Run or WorkoutKind.Race))
        {
            var before = w.Time.AddMinutes(w.WorkoutKind == WorkoutKind.Race ? -90 : -30);
            if (before < T(7, 0))
            {
                // Allenamento appena sveglio: un unico momento per bere, dopo la pesata.
                var wake = list[0];
                wake.Time = before < T(6, 25) ? before : T(6, 25);
                wake.Title = "Al risveglio, prima dell'allenamento";
                wake.WaterMl = w.WorkoutKind == WorkoutKind.Race ? 500 : 400;
                wake.Instructions = "Un bicchiere grande e mezzo a temperatura ambiente, a piccoli sorsi: lo stomaco deve restare leggero.";
            }
            else
                list.Add(Water(before, "Prima dell'allenamento", 250, "A sorsi, non tutto insieme: lo stomaco deve essere leggero."));
            var after = w.Time.AddMinutes((w.DurationMin ?? 45) + 10);
            after = new TimeOnly(after.Hour, after.Minute / 5 * 5);
            list.Add(Water(after, "Dopo l'allenamento", 500,
                "Nell'ora successiva, a sorsi. Dopo oltre 60' o con molto sudore aggiungi un pizzico di sale o sali minerali."));
        }
        int planned = list.Sum(x => x.WaterMl ?? 0);
        int meals = 4 * 200; // un bicchiere a pasto
        int missing = target - planned - meals;
        if (missing > 0) list[1].WaterMl += missing / 2;
        if (missing > 0) list[2].WaterMl += missing - missing / 2;
        foreach (var x in list) x.Subtitle = $"{x.WaterMl} ml";
        return list;
    }

    private static PlanItem Water(TimeOnly t, string title, int ml, string how) => new()
    {
        Type = ItemType.Hydration, Time = t, Title = title, WaterMl = ml, Instructions = how,
    };

    // ------------------------------------------------------------------ controlli

    private static IEnumerable<PlanItem> Checks(int dow)
    {
        if (dow is 0 or 3)
            yield return new PlanItem
            {
                Type = ItemType.Check, CheckKind = CheckKind.Weight, Time = T(6, 15), Title = "Pesata a digiuno",
                Subtitle = "Dopo il bagno, prima di bere e mangiare",
                Instructions = "Stessa bilancia, stesso orario, senza vestiti. Conta la media di 2 settimane, non il singolo valore. Se in 3 settimane non scendi, togli 150 kcal al giorno.",
            };
        yield return new PlanItem
        {
            Type = ItemType.Check, CheckKind = CheckKind.DailyCheck, Time = T(22, 15), Title = "Check della sera",
            Subtitle = "Energia, sonno, fame, dolori",
            Instructions = "Un minuto per segnare come è andata la giornata. Dolore a ginocchia, Achille o schiena che dura più di 2 giorni: sostituisci la corsa col vogatore facile.",
        };
        if (dow == 6)
            yield return new PlanItem
            {
                Type = ItemType.Check, CheckKind = CheckKind.WeeklyReview, Time = T(21, 30), Title = "Resoconto settimanale",
                Subtitle = "Peso medio, allenamenti fatti, come ti senti",
                Instructions = "Guarda il resoconto della settimana e scrivi cosa cambiare nella prossima.",
            };
    }

    private static TimeOnly T(int h, int m) => new(h, m);
}
