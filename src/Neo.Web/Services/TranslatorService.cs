using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;

namespace Neo.Web.Services;

/// <summary>Gettone temporaneo con cui il browser manda da solo l'audio al motore. Target: regione Azure o indirizzo Soniox.</summary>
public record TranslatorSession(string Token, string Target);

/// <summary>Errore da mostrare così com'è a chi usa il traduttore.</summary>
public class TranslatorException(string message) : Exception(message);

/// <summary>
/// Traduttore delle call e dei testi. Le chiavi restano sul server, cifrate in App_Data (cartella che la
/// pubblicazione non tocca): al browser arrivano solo gettoni temporanei.
/// </summary>
public partial class TranslatorService(IHttpClientFactory http, IDataProtectionProvider protection, IConfiguration config,
    IWebHostEnvironment env, ILogger<TranslatorService> log)
{
    /// <summary>Azure Speech (voce), Soniox (voce), Azure Translator (testo scritto).</summary>
    public const string Azure = "azure", Soniox = "soniox", Text = "testo";
    public const int MaxChars = 5000, MaxRows = 500;

    private record Stored(string Key, string Region);

    private readonly IDataProtector _protector = protection.CreateProtector("Neo.Translator.Keys");
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string FilePath => config["Translator:SettingsPath"] ?? Path.Combine(env.ContentRootPath, "App_Data", "traduttore.json");

    public bool IsConfigured(string provider) => Find(provider) != null;

    // La regione finisce nell'indirizzo chiamato dal server: solo lettere e cifre.
    [GeneratedRegex("^[a-z0-9]{2,40}$")]
    private static partial Regex RegionFormat();

    /// <summary>Prova la chiave con il suo servizio, poi la salva.</summary>
    public async Task SaveKeyAsync(string? provider, string? key, string? region)
    {
        if (provider is not (Azure or Soniox or Text)) throw new TranslatorException("Motore sconosciuto.");
        key = key?.Trim();
        region = region?.Replace(" ", "").ToLowerInvariant() ?? "";
        if (string.IsNullOrEmpty(key) || key.Any(c => c <= ' ' || c > '~'))
            throw new TranslatorException("Incolla la chiave così com'è, senza spazi.");
        if (provider == Soniox ? region is not ("us" or "eu") : !RegionFormat().IsMatch(region))
            throw new TranslatorException("Scrivi la regione come la mostra Azure, per esempio westeurope.");

        var stored = new Stored(key, region);
        if (provider == Text) await TranslateAsync(stored, "it", ["ciao"]);
        else await OpenAsync(provider, stored);
        await UpdateAsync(all => all[provider] = stored with { Key = _protector.Protect(key) });
    }

    public Task RemoveKeyAsync(string? provider) => UpdateAsync(all => all.Remove(provider ?? ""));

    public Task<TranslatorSession> CreateSessionAsync(string provider) =>
        OpenAsync(provider, (provider is Azure or Soniox ? Find(provider) : null)
            ?? throw new TranslatorException("Manca la chiave di questo motore: inseriscila nelle impostazioni."));

    /// <summary>Traduce righe di testo tra italiano e inglese.</summary>
    public Task<string[]> TranslateAsync(string? from, string[]? texts)
    {
        if (from is not ("it" or "en") || texts is null || texts.Length is 0 or > MaxRows
            || texts.Any(t => t is null) || texts.Sum(t => t.Length) > MaxChars)
            throw new TranslatorException($"Testo troppo lungo: al massimo {MaxChars} caratteri.");
        return TranslateAsync(Find(Text) ?? throw new TranslatorException("Manca la chiave Azure Translator: inseriscila nelle impostazioni."), from, texts);
    }

    private Dictionary<string, Stored> Load()
    {
        if (!File.Exists(FilePath)) return [];
        try { return JsonSerializer.Deserialize<Dictionary<string, Stored>>(File.ReadAllText(FilePath)) ?? []; }
        catch (JsonException e)
        {
            log.LogWarning(e, "Impostazioni del traduttore illeggibili: le chiavi vanno inserite di nuovo");
            return [];
        }
    }

    private Stored? Find(string provider)
    {
        if (!Load().TryGetValue(provider, out var s)) return null;
        try { return RegionFormat().IsMatch(s.Region) ? s with { Key = _protector.Unprotect(s.Key) } : null; }
        catch (System.Security.Cryptography.CryptographicException e)
        {
            log.LogWarning(e, "Chiave {Provider} illeggibile: va inserita di nuovo", provider);
            return null;
        }
    }

    private async Task UpdateAsync(Action<Dictionary<string, Stored>> change)
    {
        await _gate.WaitAsync();
        try
        {
            var all = Load();
            change(all);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
            await File.WriteAllTextAsync(FilePath, JsonSerializer.Serialize(all));
        }
        finally { _gate.Release(); }
    }

    private async Task<TranslatorSession> OpenAsync(string provider, Stored s)
    {
        if (provider == Azure)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post,
                $"{config["Translator:AzureUrl"] ?? $"https://{s.Region}.api.cognitive.microsoft.com"}/sts/v1.0/issueToken")
            { Content = new ByteArrayContent([]) };
            req.Headers.Add("Ocp-Apim-Subscription-Key", s.Key);
            return new TranslatorSession(await SendAsync("Azure", req), s.Region);
        }
        var region = s.Region == "eu" ? "eu." : "";
        using var temp = new HttpRequestMessage(HttpMethod.Post,
            $"{config["Translator:SonioxUrl"] ?? $"https://api.{region}soniox.com"}/v1/auth/temporary-api-key")
        {
            // 18000 secondi (5 ore) è la durata massima di un flusso Soniox.
            Content = JsonContent.Create(new
            {
                usage_type = "transcribe_websocket", expires_in_seconds = 60, single_use = true, max_session_duration_seconds = 18000,
            }),
        };
        temp.Headers.Authorization = new("Bearer", s.Key);
        var body = JsonSerializer.Deserialize<JsonElement>(await SendAsync("Soniox", temp));
        return new TranslatorSession(body.GetProperty("api_key").GetString()!, $"wss://stt-rt.{region}soniox.com/transcribe-websocket");
    }

    private async Task<string[]> TranslateAsync(Stored s, string from, string[] texts)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post,
            $"{config["Translator:TextUrl"] ?? "https://api.cognitive.microsofttranslator.com"}/translate?api-version=3.0&from={from}&to={(from == "it" ? "en" : "it")}")
        { Content = JsonContent.Create(texts.Select(t => new { Text = t })) };
        req.Headers.Add("Ocp-Apim-Subscription-Key", s.Key);
        // Le risorse "global" non vogliono la regione nell'intestazione.
        if (s.Region != "global") req.Headers.Add("Ocp-Apim-Subscription-Region", s.Region);
        var body = JsonSerializer.Deserialize<JsonElement>(await SendAsync("Azure Translator", req));
        return body.EnumerateArray().Select(x => x.GetProperty("translations")[0].GetProperty("text").GetString() ?? "").ToArray();
    }

    private async Task<string> SendAsync(string name, HttpRequestMessage req)
    {
        try
        {
            using var client = http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(15);
            using var res = await client.SendAsync(req);
            var body = await res.Content.ReadAsStringAsync();
            if (res.IsSuccessStatusCode) return body;
            log.LogWarning("{Service} ha risposto {Status}", name, (int)res.StatusCode);
            throw new TranslatorException(res.StatusCode switch
            {
                HttpStatusCode.Unauthorized => $"{name} non accetta questa chiave. Controlla di averla copiata intera e che la regione sia giusta.",
                HttpStatusCode.PaymentRequired => $"Il credito {name} è finito.",
                HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests => $"{name} rifiuta la richiesta: limite raggiunto o chiave non abilitata.",
                _ => $"{name} ha risposto con un errore ({(int)res.StatusCode}). Riprova tra poco.",
            });
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            log.LogWarning(e, "{Service} non raggiungibile", name);
            throw new TranslatorException($"Il server di Neo non raggiunge {name}. Controlla la regione e la connessione del server.");
        }
    }
}
