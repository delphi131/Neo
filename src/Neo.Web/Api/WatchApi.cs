using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Neo.Web.Data;
using Neo.Web.Services;

namespace Neo.Web.Api;

/// <summary>
/// Endpoint per l'Apple Watch / iPhone. Protetti da chiave API (header X-Api-Key o ?key=),
/// così i Comandi rapidi possono chiamarli senza login.
/// </summary>
public static class WatchApi
{
    public static void MapWatchApi(this WebApplication app)
    {
        var g = app.MapGroup("/api/watch").AddEndpointFilter(async (ctx, next) =>
        {
            var http = ctx.HttpContext;
            var key = http.Request.Headers["X-Api-Key"].FirstOrDefault() ?? http.Request.Query["key"].FirstOrDefault();
            var db = http.RequestServices.GetRequiredService<NeoDbContext>();
            var s = await db.Settings.AsNoTracking().OrderBy(x => x.Id).FirstOrDefaultAsync();
            if (s == null || string.IsNullOrEmpty(key) || !CryptographicEquals(key, s.ApiKey))
                return Results.Unauthorized();
            return await next(ctx);
        });

        g.MapGet("/ping", () => Results.Ok(new { ok = true, app = "Neo" }));

        g.MapPost("/workout", async (JsonElement body, HealthIngestService svc) => Results.Ok(await svc.IngestNeoAsync(body)));
        g.MapPost("/samples", async (JsonElement body, HealthIngestService svc) => Results.Ok(await svc.IngestNeoAsync(body)));
        g.MapPost("/health-auto-export", async (JsonElement body, HealthIngestService svc) => Results.Ok(await svc.IngestHealthAutoExportAsync(body)));

        // Testo breve da mostrare sul Watch con "Mostra risultato" nei Comandi rapidi.
        g.MapGet("/oggi", async (PlanService plan, Clock clock) =>
        {
            var today = clock.Today;
            var day = await plan.GetDayAsync(today);
            if (day == null) return Results.Text("Nessun piano per oggi.");
            var now = TimeOnly.FromDateTime(clock.Now);
            var sb = new StringBuilder();
            sb.AppendLine($"{today:ddd d MMM} · sett. {day.WeekNumber}");
            var pending = day.Items.Where(i => i.Status == ItemStatus.Pending && i.Type != ItemType.Hydration)
                .OrderBy(i => i.Time).Where(i => i.Time >= now.AddMinutes(-90)).Take(4).ToList();
            foreach (var i in pending)
            {
                sb.Append($"{i.Time:HH\\:mm} {i.Title}");
                if (i.Type == ItemType.Workout && i.Subtitle != null) sb.Append($" ({i.Subtitle})");
                if (i.Type == ItemType.Meal) sb.Append($" · {i.Kcal} kcal");
                sb.AppendLine();
            }
            if (pending.Count == 0) sb.AppendLine("Tutto fatto per oggi!");
            var water = ReportService.Summarize(day).WaterMl;
            sb.AppendLine($"Acqua {water / 1000.0:0.0}/{day.WaterTargetMl / 1000.0:0.0} L");
            return Results.Text(sb.ToString(), "text/plain", Encoding.UTF8);
        });

        // Bicchiere d'acqua registrato dal Watch.
        g.MapPost("/acqua/{ml:int}", async (int ml, NeoDbContext db, Clock clock) =>
        {
            var today = clock.Today;
            var day = await db.PlanDays.FirstOrDefaultAsync(d => d.Date == today);
            if (day == null) return Results.NotFound();
            db.WaterLogs.Add(new WaterLog { PlanDayId = day.Id, AtUtc = DateTime.UtcNow, Ml = Math.Clamp(ml, 50, 2000) });
            await db.SaveChangesAsync();
            return Results.Text($"+{ml} ml registrati");
        });
    }

    private static bool CryptographicEquals(string a, string b) =>
        System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}
