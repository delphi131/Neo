using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Neo.Web.Data;

namespace Neo.Web.Services;

/// <summary>
/// Riceve i dati dell'Apple Watch (via Comandi rapidi di iOS o app "Health Auto Export")
/// e li collega alle attività del piano, creando il resoconto in automatico.
/// </summary>
public class HealthIngestService(NeoDbContext db, Clock clock, ExtraService extras, ILogger<HealthIngestService> log)
{
    public record WorkoutDto(string? Id, string? Type, DateTime? Start, DateTime? End, double? DurationMin,
        double? ActiveKcal, double? DistanceKm, double? AvgHr, double? MaxHr, string? Source);

    public record SampleDto(string Metric, double Value, string? Unit, DateTime? Date, DateTime? End);

    public record IngestResult(int Workouts, int Samples, List<string> Matched);

    // ---------------------------------------------------------------- formato Neo (Comandi rapidi)

    public async Task<IngestResult> IngestNeoAsync(JsonElement body)
    {
        var res = new IngestResult(0, 0, new());
        if (body.ValueKind == JsonValueKind.Object && (Has(body, "type") || Has(body, "durationMin") || Has(body, "start")) && !Has(body, "samples"))
            res = await AddWorkoutAsync(ParseNeoWorkout(body), res);
        if (body.TryGetProperty("workouts", out var ws) && ws.ValueKind == JsonValueKind.Array)
            foreach (var w in ws.EnumerateArray()) res = await AddWorkoutAsync(ParseNeoWorkout(w), res);
        if (body.TryGetProperty("samples", out var ss) && ss.ValueKind == JsonValueKind.Array)
        {
            var list = new List<SampleDto>();
            foreach (var s in ss.EnumerateArray())
            {
                var metric = Str(s, "metric") ?? Str(s, "type");
                var val = Num(s, "value");
                if (metric == null || val == null) continue;
                list.Add(new SampleDto(Normalize(metric), val.Value, Str(s, "unit"), Date(s, "date") ?? Date(s, "start"), Date(s, "end")));
            }
            res = await AddSamplesAsync(list, "Comandi rapidi", res);
        }
        return res;
    }

    private WorkoutDto ParseNeoWorkout(JsonElement e) => new(
        Str(e, "id"), Str(e, "type") ?? Str(e, "name"), Date(e, "start"), Date(e, "end"),
        Num(e, "durationMin") ?? (Num(e, "durationSec") / 60) ?? (Num(e, "duration") is double d ? (d > 600 ? d / 60 : d) : null),
        Num(e, "activeKcal") ?? Num(e, "kcal") ?? Num(e, "activeEnergy"), Num(e, "distanceKm") ?? Num(e, "distance"),
        Num(e, "avgHr") ?? Num(e, "avgHeartRate"), Num(e, "maxHr") ?? Num(e, "maxHeartRate"), Str(e, "source") ?? "Apple Watch");

    // ---------------------------------------------------------------- formato Health Auto Export

    public async Task<IngestResult> IngestHealthAutoExportAsync(JsonElement body)
    {
        var res = new IngestResult(0, 0, new());
        var data = body.TryGetProperty("data", out var d) ? d : body;
        if (data.TryGetProperty("workouts", out var ws) && ws.ValueKind == JsonValueKind.Array)
        {
            foreach (var w in ws.EnumerateArray())
            {
                double? dur = Num(w, "duration");
                var dto = new WorkoutDto(Str(w, "id"), Str(w, "name"), Date(w, "start"), Date(w, "end"),
                    dur.HasValue ? dur / 60 : null,
                    Qty(w, "activeEnergyBurned") ?? Qty(w, "activeEnergy"),
                    Distance(w),
                    Qty(w, "avgHeartRate") ?? Nested(w, "heartRate", "avg"),
                    Qty(w, "maxHeartRate") ?? Nested(w, "heartRate", "max"),
                    "Health Auto Export");
                res = await AddWorkoutAsync(dto, res);
            }
        }
        if (data.TryGetProperty("metrics", out var ms) && ms.ValueKind == JsonValueKind.Array)
        {
            var list = new List<SampleDto>();
            foreach (var m in ms.EnumerateArray())
            {
                var name = Str(m, "name");
                if (name == null || !m.TryGetProperty("data", out var pts) || pts.ValueKind != JsonValueKind.Array) continue;
                var unit = Str(m, "units");
                foreach (var p in pts.EnumerateArray())
                {
                    var v = Num(p, "qty") ?? Num(p, "Avg") ?? Num(p, "avg");
                    if (v == null) continue;
                    list.Add(new SampleDto(Normalize(name), v.Value, unit, Date(p, "date"), null));
                }
            }
            res = await AddSamplesAsync(list, "Health Auto Export", res);
        }
        return res;
    }

    // ---------------------------------------------------------------- salvataggio e abbinamento

    private async Task<IngestResult> AddWorkoutAsync(WorkoutDto w, IngestResult res)
    {
        var end = w.End ?? DateTime.UtcNow;
        var start = w.Start ?? end.AddMinutes(-(w.DurationMin ?? 30));
        if (w.End == null && w.Start != null && w.DurationMin != null) end = start.AddMinutes(w.DurationMin.Value);
        start = start.ToUniversalTime(); end = end.ToUniversalTime();

        if (w.Id != null && await db.WatchWorkouts.AnyAsync(x => x.ExternalId == w.Id))
            return res;
        if (await db.WatchWorkouts.AnyAsync(x => x.StartUtc > start.AddMinutes(-1) && x.StartUtc < start.AddMinutes(1)))
            return res; // già ricevuto

        var ww = new WatchWorkout
        {
            ExternalId = w.Id, Source = w.Source ?? "Apple Watch", ActivityType = w.Type ?? "Allenamento",
            StartUtc = start, EndUtc = end, DurationSec = (int)Math.Round(w.DurationMin.HasValue ? w.DurationMin.Value * 60 : (end - start).TotalSeconds),
            ActiveKcal = Dec(w.ActiveKcal), DistanceKm = Dec(w.DistanceKm),
            AvgHeartRate = w.AvgHr.HasValue ? (int)Math.Round(w.AvgHr.Value) : null,
            MaxHeartRate = w.MaxHr.HasValue ? (int)Math.Round(w.MaxHr.Value) : null,
            ReceivedAtUtc = DateTime.UtcNow,
        };
        db.WatchWorkouts.Add(ww);
        await db.SaveChangesAsync();

        var item = await MatchAsync(ww);
        if (item != null)
        {
            ww.PlanItemId = item.Id;
            if (item.Report == null)
            {
                item.Report = new ItemReport
                {
                    CreatedAtUtc = DateTime.UtcNow, Status = ItemStatus.Done, ActualDurationSec = ww.DurationSec,
                    Notes = "Registrato in automatico dall'Apple Watch.", WatchWorkoutId = ww.Id,
                };
                item.Status = ItemStatus.Done;
                item.CompletedAtUtc = ww.EndUtc;
            }
            else item.Report.WatchWorkoutId = ww.Id;
            await db.SaveChangesAsync();
            res.Matched.Add($"{ww.ActivityType} → {item.Title}");
        }
        else
        {
            // Nessun allenamento del piano corrisponde: lo aggiungo come attività libera, così conta nel giorno.
            var localStart = clock.ToLocal(ww.StartUtc);
            var key = ww.ActivityType.ToLowerInvariant() switch
            {
                var x when x.Contains("golf") || x.Contains("calcio") || x.Contains("soccer") => "footgolf",
                var x when x.Contains("ellipt") || x.Contains("ellitt") => "ellittica",
                var x when x.Contains("run") || x.Contains("cors") => "corsa",
                var x when x.Contains("row") || x.Contains("vog") || x.Contains("rem") => "vogatore",
                var x when x.Contains("walk") || x.Contains("cammin") => "camminata",
                var x when x.Contains("cycl") || x.Contains("bici") || x.Contains("bike") => "bici",
                var x when x.Contains("swim") || x.Contains("nuot") => "nuoto",
                var x when x.Contains("strength") || x.Contains("core") || x.Contains("forza") || x.Contains("funz") || x.Contains("hiit") => "corpo-libero",
                var x when x.Contains("yoga") || x.Contains("flex") || x.Contains("stretch") => "stretching",
                _ => "altro",
            };
            var extra = await extras.AddFreeAsync(new FreeWorkoutInput(key, localStart, Math.Max(1, ww.DurationSec / 60), ww.DistanceKm, null, null,
                "Registrato in automatico dall'Apple Watch."));
            extra.Report!.WatchWorkoutId = ww.Id;
            if (ww.ActiveKcal is > 0) extra.Report.ActiveKcal = (int)Math.Round(ww.ActiveKcal.Value);
            ww.PlanItemId = extra.Id;
            await db.SaveChangesAsync();
            res.Matched.Add($"{ww.ActivityType} → {extra.Title}");
        }
        log.LogInformation("Allenamento ricevuto: {Type} {Start}", ww.ActivityType, ww.StartUtc);
        return res with { Workouts = res.Workouts + 1 };
    }

    private async Task<PlanItem?> MatchAsync(WatchWorkout w)
    {
        var local = clock.ToLocal(w.StartUtc);
        var date = DateOnly.FromDateTime(local);
        var items = await db.PlanItems.Include(i => i.Report).Include(i => i.PlanDay)
            .Where(i => i.PlanDay!.Date == date && i.Type == ItemType.Workout).ToListAsync();
        var kinds = KindsFor(w.ActivityType);
        var t = TimeOnly.FromDateTime(local);
        static double Gap(TimeOnly a, TimeOnly b) { var d = Math.Abs((a - b).TotalMinutes); return d > 720 ? 1440 - d : d; }
        return items
            .Where(i => kinds.Contains(i.WorkoutKind) && (i.Report == null || i.Report.WatchWorkoutId == null))
            // Un allenamento già registrato a mano si abbina solo se l'orario è vicino; altrimenti è un'attività in più.
            .Where(i => i.Report == null || Gap(i.Time, t) <= 120 || (i.CompletedAtUtc is DateTime c && Math.Abs((c - w.EndUtc).TotalMinutes) <= 120))
            .OrderBy(i => Math.Abs((i.Time - t).TotalMinutes) > 720 ? 1440 - Math.Abs((i.Time - t).TotalMinutes) : Math.Abs((i.Time - t).TotalMinutes))
            .FirstOrDefault();
    }

    public static WorkoutKind[] KindsFor(string type)
    {
        var s = type.ToLowerInvariant();
        // Sport che il piano non prevede: diventano attività libere.
        if (s.Contains("golf") || s.Contains("calcio") || s.Contains("soccer")) return [WorkoutKind.Sport];
        if (s.Contains("ellipt") || s.Contains("ellitt")) return [WorkoutKind.Elliptical, WorkoutKind.Run];
        if (new[] { "swim", "nuot", "cycl", "bici", "bike", "tennis", "padel", "skiing", "hiking", "escurs" }.Any(s.Contains))
            return [];
        if (s.Contains("row") || s.Contains("vog") || s.Contains("remo") || s.Contains("rema")) return [WorkoutKind.Rower];
        if (s.Contains("run") || s.Contains("cors") || s.Contains("marat")) return [WorkoutKind.Run, WorkoutKind.Race];
        if (s.Contains("walk") || s.Contains("cammin")) return [WorkoutKind.Stretching, WorkoutKind.Run];
        if (s.Contains("flex") || s.Contains("stretch") || s.Contains("cool") || s.Contains("defat") || s.Contains("yoga")) return [WorkoutKind.Stretching];
        if (s.Contains("strength") || s.Contains("forza") || s.Contains("core") || s.Contains("hiit") || s.Contains("funz") || s.Contains("functional") || s.Contains("calis"))
            return [WorkoutKind.Calisthenics];
        return [WorkoutKind.Rower, WorkoutKind.Run, WorkoutKind.Calisthenics];
    }

    private async Task<IngestResult> AddSamplesAsync(List<SampleDto> list, string source, IngestResult res)
    {
        int added = 0;
        foreach (var s in list)
        {
            var at = (s.Date ?? DateTime.UtcNow).ToUniversalTime();
            if (await db.HealthSamples.AnyAsync(x => x.Metric == s.Metric && x.StartUtc == at)) continue;
            db.HealthSamples.Add(new HealthSample
            {
                Metric = s.Metric, Value = Math.Round((decimal)s.Value, 3), Unit = s.Unit, StartUtc = at,
                EndUtc = s.End?.ToUniversalTime(), Source = source,
            });
            added++;
            if (s.Metric == "weight") await ApplyWeightAsync(at, (decimal)s.Value, s.Unit);
        }
        await db.SaveChangesAsync();
        return res with { Samples = res.Samples + added };
    }

    private async Task ApplyWeightAsync(DateTime atUtc, decimal value, string? unit)
    {
        if (unit != null && unit.StartsWith("lb", StringComparison.OrdinalIgnoreCase)) value *= 0.4536m;
        var date = DateOnly.FromDateTime(clock.ToLocal(atUtc));
        var item = await db.PlanItems.Include(i => i.Report)
            .FirstOrDefaultAsync(i => i.PlanDay!.Date == date && i.Type == ItemType.Check && i.CheckKind == CheckKind.Weight);
        if (item == null || item.Report != null) return;
        item.Report = new ItemReport
        {
            CreatedAtUtc = DateTime.UtcNow, Status = ItemStatus.Done, WeightKg = Math.Round(value, 1),
            Notes = "Peso ricevuto da Salute (Apple Health).",
        };
        item.Status = ItemStatus.Done;
        item.CompletedAtUtc = atUtc;
    }

    // ---------------------------------------------------------------- utilità JSON

    public static string Normalize(string metric)
    {
        var m = metric.Trim().ToLowerInvariant().Replace(' ', '_');
        return m switch
        {
            "heart_rate" or "battito" or "frequenza_cardiaca" or "hr" => "heart_rate",
            "resting_heart_rate" or "battito_a_riposo" or "frequenza_a_riposo" => "resting_heart_rate",
            "heart_rate_variability" or "hrv" or "variabilità_cardiaca" => "hrv",
            "step_count" or "steps" or "passi" => "steps",
            "weight_body_mass" or "body_mass" or "weight" or "peso" => "weight",
            "active_energy" or "calorie_attive" or "energia_attiva" => "active_energy",
            "sleep_analysis" or "sleep" or "sonno" => "sleep",
            "vo2_max" or "vo2max" => "vo2max",
            _ => m,
        };
    }

    private static bool Has(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out _);

    private static string? Str(JsonElement e, string p) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null,
        } : null;

    private static double? Num(JsonElement e, string p)
    {
        if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number) return v.GetDouble();
        if (v.ValueKind == JsonValueKind.String)
        {
            var s = v.GetString()!.Trim().Replace(" ", "");
            // i Comandi rapidi in italiano usano la virgola decimale e talvolta l'unità ("75,4 kg")
            s = new string(s.TakeWhile(c => char.IsDigit(c) || c is ',' or '.' or '-').ToArray());
            if (System.Text.RegularExpressions.Regex.IsMatch(s, @"^-?\d{1,3}(\.\d{3})+$")) s = s.Replace(".", ""); // 10.234 = diecimila
            else if (s.Contains(',') && !s.Contains('.')) s = s.Replace(',', '.');
            else s = s.Replace(",", "");
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
        }
        if (v.ValueKind == JsonValueKind.Object) return Num(v, "qty");
        return null;
    }

    private static double? Qty(JsonElement e, string p) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) ? v.ValueKind == JsonValueKind.Object ? Num(v, "qty") : Num(e, p) : null;

    private static double? Nested(JsonElement e, string p, string q) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Object ? Qty(v, q) : null;

    private static double? Distance(JsonElement w)
    {
        if (!w.TryGetProperty("distance", out var d)) return null;
        var qty = d.ValueKind == JsonValueKind.Object ? Num(d, "qty") : Num(w, "distance");
        var units = d.ValueKind == JsonValueKind.Object ? Str(d, "units") : null;
        if (qty == null) return null;
        return units switch { "m" => qty / 1000, "mi" => qty * 1.609, _ => qty };
    }

    private static readonly string[] Formats =
        ["yyyy-MM-dd HH:mm:ss zzz", "yyyy-MM-dd HH:mm:ss zzzz", "yyyy-MM-dd HH:mm:ss Z", "yyyy-MM-dd HH:mm:ss", "dd/MM/yyyy HH:mm", "dd/MM/yyyy, HH:mm", "d MMM yyyy, HH:mm", "d MMM yyyy 'alle' HH:mm"];

    private DateTime? Date(JsonElement e, string p)
    {
        var s = Str(e, p);
        if (string.IsNullOrWhiteSpace(s)) return null;
        // "2026-12-16 07:00:00 +0100" (Health Auto Export)
        var fixedTz = System.Text.RegularExpressions.Regex.Replace(s, @" ([+-]\d{2})(\d{2})$", " $1:$2");
        if (DateTimeOffset.TryParse(fixedTz, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dto) && HasOffset(fixedTz))
            return dto.UtcDateTime;
        var it = CultureInfo.GetCultureInfo("it-IT");
        if (DateTime.TryParseExact(s, Formats, it, DateTimeStyles.None, out var local) ||
            DateTime.TryParse(s, it, DateTimeStyles.None, out local) ||
            DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out local))
            return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), clock.Zone);
        return null;
    }

    private static bool HasOffset(string s) =>
        s.EndsWith('Z') || System.Text.RegularExpressions.Regex.IsMatch(s, @"[+-]\d{2}:\d{2}$");

    private static decimal? Dec(double? d) => d.HasValue ? Math.Round((decimal)d.Value, 2) : null;
}
