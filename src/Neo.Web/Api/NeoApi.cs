using Microsoft.EntityFrameworkCore;
using Neo.Web.Data;
using Neo.Web.Services;

namespace Neo.Web.Api;

public record ReportInput(ItemStatus Status, int? Rpe, int? Feeling, int? ActualDurationSec, int? StepsCompleted, int? StepsTotal,
    string? StepLog, string? Notes, decimal? WeightKg, int? Energy, int? Sleep, int? Hunger, int? Pain);

public record PushKeysInput(string? P256dh, string? Auth);
public record PushSubscriptionInput(string? Endpoint, PushKeysInput? Keys);

public static class NeoApi
{
    public static void MapNeoApi(this WebApplication app)
    {
        var api = app.MapGroup("/api").RequireAuthorization();

        // Notifiche push: chiave pubblica, iscrizione del dispositivo, prova.
        api.MapGet("/notifiche/chiave", async (PushService push) => Results.Ok(new { publicKey = (await push.GetKeysAsync()).Public }));
        api.MapPost("/notifiche/iscrivi", async (PushSubscriptionInput input, HttpContext http, PushService push) =>
        {
            if (string.IsNullOrWhiteSpace(input.Endpoint) || !input.Endpoint.StartsWith("https://")
                || string.IsNullOrWhiteSpace(input.Keys?.P256dh) || string.IsNullOrWhiteSpace(input.Keys?.Auth))
                return Results.BadRequest();
            var origin = $"{http.Request.Scheme}://{http.Request.Host}";
            await push.SubscribeAsync(input.Endpoint, input.Keys.P256dh, input.Keys.Auth, origin, http.Request.Headers.UserAgent);
            return Results.Ok(new { ok = true });
        });
        api.MapPost("/notifiche/disiscrivi", async (PushSubscriptionInput input, PushService push) =>
        {
            await push.UnsubscribeAsync(input.Endpoint ?? "");
            return Results.Ok(new { ok = true });
        });
        api.MapPost("/notifiche/prova", async (PushService push) =>
        {
            var n = await push.SendAsync(new PushMessage("Neo", "Le notifiche funzionano. Ti avviso a ogni cambio di attività.", "/giorno", "prova"));
            return Results.Ok(new { sent = n });
        });

        // Salva il resoconto di una voce (usato dall'allenamento guidato).
        api.MapPost("/voci/{id:int}/resoconto", async (int id, ReportInput input, NeoDbContext db) =>
        {
            var item = await db.PlanItems.Include(i => i.Report).FirstOrDefaultAsync(i => i.Id == id);
            if (item == null) return Results.NotFound();
            SaveReport(item, input);
            await db.SaveChangesAsync();
            return Results.Ok(new { url = $"/resoconto/voce/{id}" });
        });

        // Segna velocemente una voce (pasto mangiato, acqua bevuta).
        api.MapPost("/voci/{id:int}/stato/{status}", async (int id, ItemStatus status, NeoDbContext db) =>
        {
            var item = await db.PlanItems.Include(i => i.Report).FirstOrDefaultAsync(i => i.Id == id);
            if (item == null) return Results.NotFound();
            if (status == ItemStatus.Pending)
            {
                item.Status = ItemStatus.Pending;
                item.CompletedAtUtc = null;
                if (item.Report != null) db.ItemReports.Remove(item.Report);
            }
            else SaveReport(item, new ReportInput(status, null, null, null, null, null, null, item.Report?.Notes, null, null, null, null, null));
            await db.SaveChangesAsync();
            return Results.Ok(new { status = item.Status.ToString() });
        });

        // Bicchiere d'acqua bevuto.
        api.MapPost("/giorni/{date}/acqua/{ml:int}", async (DateOnly date, int ml, NeoDbContext db) =>
        {
            var day = await db.PlanDays.FirstOrDefaultAsync(d => d.Date == date);
            if (day == null) return Results.NotFound();
            if (ml < 0)
            {
                var last = await db.WaterLogs.Where(w => w.PlanDayId == day.Id).OrderByDescending(w => w.AtUtc).FirstOrDefaultAsync();
                if (last != null) db.WaterLogs.Remove(last);
            }
            else db.WaterLogs.Add(new WaterLog { PlanDayId = day.Id, AtUtc = DateTime.UtcNow, Ml = Math.Min(ml, 2000) });
            await db.SaveChangesAsync();
            var logs = await db.WaterLogs.Where(w => w.PlanDayId == day.Id).SumAsync(w => w.Ml);
            var items = await db.PlanItems.Where(i => i.PlanDayId == day.Id && i.Type == ItemType.Hydration && (i.Status == ItemStatus.Done || i.Status == ItemStatus.Partial))
                .SumAsync(i => i.WaterMl ?? 0);
            return Results.Ok(new { total = logs + items, target = day.WaterTargetMl });
        });
    }

    public static void SaveReport(PlanItem item, ReportInput input)
    {
        var r = item.Report ??= new ItemReport { CreatedAtUtc = DateTime.UtcNow };
        r.Status = input.Status;
        r.Rpe = input.Rpe ?? r.Rpe;
        r.Feeling = input.Feeling ?? r.Feeling;
        r.ActualDurationSec = input.ActualDurationSec ?? r.ActualDurationSec;
        r.StepsCompleted = input.StepsCompleted ?? r.StepsCompleted;
        r.StepsTotal = input.StepsTotal ?? r.StepsTotal;
        r.StepLog = input.StepLog ?? r.StepLog;
        r.Notes = input.Notes;
        r.WeightKg = input.WeightKg ?? r.WeightKg;
        r.Energy = input.Energy ?? r.Energy;
        r.Sleep = input.Sleep ?? r.Sleep;
        r.Hunger = input.Hunger ?? r.Hunger;
        r.Pain = input.Pain ?? r.Pain;
        item.Status = input.Status;
        item.CompletedAtUtc = input.Status == ItemStatus.Pending ? null : DateTime.UtcNow;
    }
}
