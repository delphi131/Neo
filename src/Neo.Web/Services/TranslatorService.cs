using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace Neo.Web.Services;

/// <summary>Chiave temporanea con cui il browser apre da solo il flusso audio verso Soniox.</summary>
public record TranslatorSession(string Key, string Url, string Model);

/// <summary>Errore da mostrare così com'è a chi usa il traduttore.</summary>
public class TranslatorException(string message) : Exception(message);

/// <summary>
/// Traduttore simultaneo delle call. La chiave Soniox resta sul server, cifrata in App_Data
/// (cartella che la pubblicazione non tocca): al browser arrivano solo chiavi usa e getta.
/// </summary>
public class TranslatorService(IHttpClientFactory http, IDataProtectionProvider protection, IConfiguration config,
    IWebHostEnvironment env, ILogger<TranslatorService> log)
{
    private record Stored(string Key, bool Eu);

    private readonly IDataProtector _protector = protection.CreateProtector("Neo.Translator.ApiKey");
    private string FilePath => config["Translator:SettingsPath"] ?? Path.Combine(env.ContentRootPath, "App_Data", "traduttore.json");

    public bool IsConfigured => Load() != null;

    /// <summary>Controlla la chiave chiedendo una sessione di prova, poi la salva.</summary>
    public async Task SaveKeyAsync(string? key, bool eu)
    {
        key = key?.Trim();
        if (string.IsNullOrEmpty(key) || key.Any(c => char.IsWhiteSpace(c) || c > 126))
            throw new TranslatorException("Incolla la chiave API di Soniox, senza spazi.");
        var stored = new Stored(key, eu);
        await RequestAsync(stored);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
        await File.WriteAllTextAsync(FilePath, JsonSerializer.Serialize(stored with { Key = _protector.Protect(key) }));
    }

    public Task<TranslatorSession> CreateSessionAsync() =>
        RequestAsync(Load() ?? throw new TranslatorException("Manca la chiave Soniox: inseriscila nella pagina del traduttore."));

    private Stored? Load()
    {
        if (!File.Exists(FilePath)) return null;
        try
        {
            var s = JsonSerializer.Deserialize<Stored>(File.ReadAllText(FilePath));
            return s == null ? null : s with { Key = _protector.Unprotect(s.Key) };
        }
        catch (Exception e) when (e is JsonException or System.Security.Cryptography.CryptographicException)
        {
            log.LogWarning(e, "Chiave del traduttore illeggibile: va inserita di nuovo");
            return null;
        }
    }

    private async Task<TranslatorSession> RequestAsync(Stored s)
    {
        var region = s.Eu ? "eu." : "";
        var api = config["Translator:ApiUrl"] ?? $"https://api.{region}soniox.com";
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{api}/v1/auth/temporary-api-key")
        {
            // 18000 secondi (5 ore) è la durata massima di un flusso Soniox.
            Content = JsonContent.Create(new
            {
                usage_type = "transcribe_websocket", expires_in_seconds = 60, single_use = true, max_session_duration_seconds = 18000,
            }),
        };
        req.Headers.Authorization = new("Bearer", s.Key);
        try
        {
            using var client = http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(15);
            using var res = await client.SendAsync(req);
            if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new TranslatorException("Soniox non accetta questa chiave. Controlla di averla copiata intera e che la regione sia giusta.");
            if (res.StatusCode == HttpStatusCode.PaymentRequired)
                throw new TranslatorException("Il credito Soniox è finito: ricaricalo su console.soniox.com.");
            if (!res.IsSuccessStatusCode)
            {
                log.LogWarning("Soniox ha risposto {Status}", (int)res.StatusCode);
                throw new TranslatorException($"Soniox ha risposto con un errore ({(int)res.StatusCode}). Riprova tra poco.");
            }
            var body = await res.Content.ReadFromJsonAsync<JsonElement>();
            return new TranslatorSession(body.GetProperty("api_key").GetString()!,
                config["Translator:StreamUrl"] ?? $"wss://stt-rt.{region}soniox.com/transcribe-websocket",
                config["Translator:Model"] ?? "stt-rt-v6");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            log.LogWarning(e, "Soniox non raggiungibile");
            throw new TranslatorException("Il server di Neo non riesce a raggiungere Soniox. Controlla la connessione del server.");
        }
    }
}
