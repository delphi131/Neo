namespace Neo.Web.Data;

public enum ItemType { Meal = 0, Workout = 1, Hydration = 2, Check = 3 }
public enum WorkoutKind { None = 0, Rower = 1, Run = 2, Calisthenics = 3, Rest = 4, Stretching = 5, Race = 6, Elliptical = 7, Sport = 8 }
public enum ItemStatus { Pending = 0, Done = 1, Partial = 2, Skipped = 3 }
public enum CheckKind { None = 0, Weight = 1, DailyCheck = 2, WeeklyReview = 3 }

/// <summary>Un giorno del piano: obiettivi e fase della preparazione.</summary>
public class PlanDay
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public int WeekNumber { get; set; }
    public string Phase { get; set; } = "";
    public string Title { get; set; } = "";
    public string? Notes { get; set; }
    public bool IsDeload { get; set; }
    public int TargetKcal { get; set; }
    public int TargetProtein { get; set; }
    public int TargetCarbs { get; set; }
    public int TargetFat { get; set; }
    public int WaterTargetMl { get; set; }
    public List<PlanItem> Items { get; set; } = new();
    public List<WaterLog> WaterLogs { get; set; } = new();
}

/// <summary>Una voce della giornata: pasto, allenamento, acqua o controllo.</summary>
public class PlanItem
{
    public int Id { get; set; }
    public int PlanDayId { get; set; }
    public PlanDay? PlanDay { get; set; }
    public ItemType Type { get; set; }
    public WorkoutKind WorkoutKind { get; set; }
    public CheckKind CheckKind { get; set; }
    public TimeOnly Time { get; set; }
    public int Order { get; set; }
    public string Title { get; set; } = "";
    public string? Subtitle { get; set; }
    /// <summary>Come farlo: testo libero con le indicazioni.</summary>
    public string? Instructions { get; set; }
    public int? DurationMin { get; set; }
    public int? WaterMl { get; set; }
    public int Kcal { get; set; }
    public decimal Protein { get; set; }
    public decimal Carbs { get; set; }
    public decimal Fat { get; set; }
    public ItemStatus Status { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    /// <summary>Attività aggiunta da te (allenamento libero), non prevista dal piano.</summary>
    public bool IsExtra { get; set; }
    /// <summary>Da dove viene una modifica al piano: "ellittica", "sport", "spostato", "ricalcolo" (null = come da piano).</summary>
    public string? Tag { get; set; }
    /// <summary>Quando è partita la notifica push di inizio attività (null = non ancora inviata).</summary>
    public DateTime? NotifiedAtUtc { get; set; }
    public List<FoodPortion> Foods { get; set; } = new();
    public List<WorkoutStep> Steps { get; set; } = new();
    public ItemReport? Report { get; set; }
}

public class FoodPortion
{
    public int Id { get; set; }
    public int PlanItemId { get; set; }
    public int Order { get; set; }
    public string Food { get; set; } = "";
    public int Grams { get; set; }
    /// <summary>Alimento previsto dal piano, se l'hai sostituito (null = non cambiato).</summary>
    public string? OriginalFood { get; set; }
    public int? OriginalGrams { get; set; }
    public int Kcal { get; set; }
    public decimal Protein { get; set; }
    public decimal Carbs { get; set; }
    public decimal Fat { get; set; }
}

/// <summary>Una fase dell'allenamento guidato.</summary>
public class WorkoutStep
{
    public int Id { get; set; }
    public int PlanItemId { get; set; }
    public int Order { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Chiave dell'esercizio nella libreria (figura e istruzioni).</summary>
    public string ExerciseKey { get; set; } = "";
    public string? Instructions { get; set; }
    public int? DurationSec { get; set; }
    public string? Reps { get; set; }
    public int? Round { get; set; }
    public int? Rounds { get; set; }
    /// <summary>Livello di resistenza del vogatore (1–16).</summary>
    public string? Level { get; set; }
    /// <summary>Colpi al minuto.</summary>
    public string? Spm { get; set; }
    /// <summary>1 recupero, 2 facile, 3 medio, 4 forte.</summary>
    public int Zone { get; set; }
    public bool IsRest { get; set; }
    public string? Hydration { get; set; }
}

/// <summary>Resoconto compilato dopo aver completato una voce.</summary>
public class ItemReport
{
    public int Id { get; set; }
    public int PlanItemId { get; set; }
    public PlanItem? PlanItem { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public ItemStatus Status { get; set; }
    /// <summary>Fatica percepita 1–10.</summary>
    public int? Rpe { get; set; }
    /// <summary>Come ti sei sentito 1–5.</summary>
    public int? Feeling { get; set; }
    public int? ActualDurationSec { get; set; }
    /// <summary>Calorie attive (dal Watch o stimate da durata e intensità).</summary>
    public int? ActiveKcal { get; set; }
    public decimal? DistanceKm { get; set; }
    public int? StepsCompleted { get; set; }
    public int? StepsTotal { get; set; }
    public string? StepLog { get; set; }
    public decimal? WeightKg { get; set; }
    public int? Energy { get; set; }
    public int? Sleep { get; set; }
    public int? Hunger { get; set; }
    public int? Pain { get; set; }
    public string? Notes { get; set; }
    public int? WatchWorkoutId { get; set; }
    public WatchWorkout? WatchWorkout { get; set; }
}

public class WaterLog
{
    public int Id { get; set; }
    public int PlanDayId { get; set; }
    public DateTime AtUtc { get; set; }
    public int Ml { get; set; }
}

/// <summary>Allenamento registrato dall'Apple Watch.</summary>
public class WatchWorkout
{
    public int Id { get; set; }
    public string? ExternalId { get; set; }
    public string Source { get; set; } = "";
    public string ActivityType { get; set; } = "";
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public int DurationSec { get; set; }
    public decimal? ActiveKcal { get; set; }
    public decimal? DistanceKm { get; set; }
    public int? AvgHeartRate { get; set; }
    public int? MaxHeartRate { get; set; }
    public int? PlanItemId { get; set; }
    public DateTime ReceivedAtUtc { get; set; }
}

/// <summary>Singolo valore di salute (battito, passi, peso, HRV...).</summary>
public class HealthSample
{
    public long Id { get; set; }
    public string Metric { get; set; } = "";
    public decimal Value { get; set; }
    public string? Unit { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime? EndUtc { get; set; }
    public string Source { get; set; } = "";
}

public class AppSettings
{
    public int Id { get; set; }
    public string DisplayName { get; set; } = "Atleta";
    public string? PasswordHash { get; set; }
    public string ApiKey { get; set; } = "";
    public int BirthYear { get; set; } = 1980;
    public int HeightCm { get; set; } = 175;
    public decimal StartWeightKg { get; set; } = 76;
    public decimal TargetWeightKg { get; set; } = 72;
    public DateOnly PlanStart { get; set; }
    public DateOnly RaceDate { get; set; }
    public string RaceName { get; set; } = "Maratona di Roma";
    /// <summary>Chiavi VAPID per le notifiche push, generate da Neo al primo avvio.</summary>
    public string? VapidPublicKey { get; set; }
    public string? VapidPrivateKey { get; set; }
    /// <summary>Minuti di anticipo della notifica rispetto all'orario dell'attività.</summary>
    public int NotifyLeadMin { get; set; }
    /// <summary>Versione del menu applicata ai giorni futuri (per aggiornarli quando cambia il menu).</summary>
    public int MenuVersion { get; set; }
    /// <summary>Esito dell'ultimo ricalcolo del calendario (JSON).</summary>
    public string? LastRecalcJson { get; set; }
    public DateTime? LastRecalcUtc { get; set; }
}

/// <summary>Un dispositivo (iPhone, Mac...) iscritto alle notifiche push.</summary>
public class PushDevice
{
    public int Id { get; set; }
    public string Endpoint { get; set; } = "";
    public string P256dh { get; set; } = "";
    public string Auth { get; set; } = "";
    /// <summary>Indirizzo del sito da cui si è iscritto (serve come "subject" VAPID).</summary>
    public string Origin { get; set; } = "";
    public string? UserAgent { get; set; }
    public DateTime CreatedUtc { get; set; }
    public DateTime? LastSentUtc { get; set; }
}
