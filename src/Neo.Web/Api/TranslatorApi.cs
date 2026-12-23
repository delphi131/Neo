using Neo.Web.Services;

namespace Neo.Web.Api;

public static class TranslatorApi
{
    public static void MapTranslatorApi(this WebApplication app)
    {
        app.MapPost("/api/traduttore/sessione", async (TranslatorService translator, HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            try { return Results.Ok(await translator.CreateSessionAsync()); }
            catch (TranslatorException e) { return Results.Json(new { error = e.Message }, statusCode: 502); }
        }).RequireAuthorization();
    }
}
