using Neo.Web.Services;

namespace Neo.Web.Api;

public record TranslateInput(string? From, string[]? Texts);

public static class TranslatorApi
{
    public static void MapTranslatorApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/traduttore").RequireAuthorization();

        // Gettone temporaneo per mandare l'audio della call al motore scelto.
        api.MapPost("/sessione/{provider}", (string provider, TranslatorService translator, HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return Run(() => translator.CreateSessionAsync(provider));
        });

        // Traduttore scritto.
        api.MapPost("/testo", (TranslateInput input, TranslatorService translator) =>
            Run(async () => new { texts = await translator.TranslateAsync(input.From, input.Texts) }));
    }

    private static async Task<IResult> Run<T>(Func<Task<T>> work)
    {
        try { return Results.Ok(await work()); }
        catch (TranslatorException e) { return Results.Json(new { error = e.Message }, statusCode: 502); }
    }
}
