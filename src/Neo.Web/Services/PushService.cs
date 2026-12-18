using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Neo.Web.Data;
using WebPush;

namespace Neo.Web.Services;

public record PushMessage(string Title, string Body, string Url, string Tag);

/// <summary>Notifiche push (Web Push con chiavi VAPID) verso l'iPhone e gli altri dispositivi iscritti.</summary>
public class PushService(NeoDbContext db, PlanService plan, IConfiguration config, ILogger<PushService> log)
{
    private static readonly WebPushClient Client = new();

    /// <summary>Chiave pubblica VAPID; la prima volta crea la coppia di chiavi e la salva nel database.</summary>
    public async Task<(string Public, string Private)> GetKeysAsync()
    {
        var cfgPub = config["Neo:Push:PublicKey"];
        var cfgPriv = config["Neo:Push:PrivateKey"];
        if (!string.IsNullOrWhiteSpace(cfgPub) && !string.IsNullOrWhiteSpace(cfgPriv)) return (cfgPub, cfgPriv);

        var s = await plan.GetSettingsAsync();
        if (string.IsNullOrEmpty(s.VapidPublicKey) || string.IsNullOrEmpty(s.VapidPrivateKey))
        {
            var keys = VapidHelper.GenerateVapidKeys();
            s.VapidPublicKey = keys.PublicKey;
            s.VapidPrivateKey = keys.PrivateKey;
            await db.SaveChangesAsync();
        }
        return (s.VapidPublicKey!, s.VapidPrivateKey!);
    }

    public async Task SubscribeAsync(string endpoint, string p256dh, string auth, string origin, string? userAgent)
    {
        var d = await db.PushDevices.FirstOrDefaultAsync(x => x.Endpoint == endpoint);
        if (d == null)
        {
            d = new PushDevice { Endpoint = endpoint, CreatedUtc = DateTime.UtcNow };
            db.PushDevices.Add(d);
        }
        d.P256dh = p256dh;
        d.Auth = auth;
        d.Origin = origin;
        d.UserAgent = userAgent?.Length > 400 ? userAgent[..400] : userAgent;
        await db.SaveChangesAsync();
    }

    public async Task UnsubscribeAsync(string endpoint)
    {
        await db.PushDevices.Where(x => x.Endpoint == endpoint).ExecuteDeleteAsync();
    }

    /// <summary>Manda il messaggio a tutti i dispositivi; toglie quelli che Apple/Google dicono non più validi.</summary>
    public async Task<int> SendAsync(PushMessage msg, CancellationToken ct = default)
    {
        var devices = await db.PushDevices.ToListAsync(ct);
        if (devices.Count == 0) return 0;
        var (pub, priv) = await GetKeysAsync();
        var payload = JsonSerializer.Serialize(new { title = msg.Title, body = msg.Body, url = msg.Url, tag = msg.Tag },
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var sent = 0;
        foreach (var d in devices)
        {
            // Il "subject" deve essere un indirizzo https o mailto valido, altrimenti Apple rifiuta la notifica.
            var subject = config["Neo:Push:Subject"];
            if (string.IsNullOrWhiteSpace(subject)) subject = d.Origin.StartsWith("https://") ? d.Origin : "mailto:neo@example.com";
            try
            {
                await Client.SendNotificationAsync(new PushSubscription(d.Endpoint, d.P256dh, d.Auth), payload,
                    new VapidDetails(subject, pub, priv), ct);
                d.LastSentUtc = DateTime.UtcNow;
                sent++;
            }
            catch (WebPushException ex) when (ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
            {
                log.LogInformation("Dispositivo push non più valido, lo tolgo: {Endpoint}", d.Endpoint);
                db.PushDevices.Remove(d);
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Notifica push non inviata a {Endpoint}", d.Endpoint);
            }
        }
        await db.SaveChangesAsync(ct);
        return sent;
    }

    /// <summary>Testo della notifica per una voce del piano.</summary>
    public static PushMessage ForItem(PlanItem i)
    {
        var time = i.Time.ToString("HH:mm");
        string body = i.Type switch
        {
            ItemType.Meal when i.Foods.Count > 0 =>
                string.Join(", ", i.Foods.OrderBy(f => f.Order).Select(f => f.Grams > 0 ? $"{f.Food} {f.Grams} g" : f.Food)),
            ItemType.Hydration when i.WaterMl > 0 => $"Bevi {i.WaterMl} ml. {i.Subtitle}".Trim(),
            ItemType.Workout when i.DurationMin > 0 => $"{i.DurationMin} minuti. {i.Subtitle}".Trim(),
            _ => i.Subtitle ?? "",
        };
        if (string.IsNullOrWhiteSpace(body)) body = "Tocca per aprire.";
        if (body.Length > 180) body = body[..177] + "…";
        var url = i.Type == ItemType.Workout && i.Steps.Count > 0 ? $"/allenamento/{i.Id}" : $"/voce/{i.Id}";
        return new PushMessage($"{time} · {i.Title}", body, url, $"voce-{i.Id}");
    }
}

/// <summary>Ogni 30 secondi controlla se è iniziata una nuova attività e manda la notifica.</summary>
public class PushScheduler(IServiceScopeFactory scopes, Clock clock, ILogger<PushScheduler> log) : BackgroundService
{
    // Dopo un riavvio non manda notifiche per attività iniziate da più di 10 minuti.
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(10), ct);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            try { await TickAsync(ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex) { log.LogWarning(ex, "Controllo notifiche non riuscito"); }
        } while (await timer.WaitForNextTickAsync(ct));
    }

    public async Task TickAsync(CancellationToken ct = default)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NeoDbContext>();
        if (!await db.PushDevices.AnyAsync(ct)) return;
        var push = scope.ServiceProvider.GetRequiredService<PushService>();
        var settings = await scope.ServiceProvider.GetRequiredService<PlanService>().GetSettingsAsync();

        var now = clock.Now.AddMinutes(settings.NotifyLeadMin);
        var today = DateOnly.FromDateTime(now);
        var upTo = TimeOnly.FromDateTime(now);
        var from = TimeOnly.FromDateTime(now - Window);
        if (from > upTo) from = TimeOnly.MinValue; // appena dopo mezzanotte

        var due = await db.PlanItems
            .Include(i => i.Foods).Include(i => i.Steps)
            .Where(i => i.PlanDay!.Date == today && i.NotifiedAtUtc == null && i.Status == ItemStatus.Pending
                        && i.Time <= upTo && i.Time > from)
            .OrderBy(i => i.Time).ThenBy(i => i.Order)
            .ToListAsync(ct);
        foreach (var item in due)
        {
            item.NotifiedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);   // prima di inviare: niente doppioni se l'invio è lento
            await push.SendAsync(PushService.ForItem(item), ct);
        }
    }
}
