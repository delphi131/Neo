using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Neo.Web.Api;
using Neo.Web.Data;
using Neo.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Interfaccia in italiano (date, numeri) indipendentemente dalla lingua del server.
var italian = new System.Globalization.CultureInfo("it-IT");
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = italian;
System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = italian;

// Database: SQL Server in produzione (IIS); SQLite solo per provare l'app in locale senza SQL Server.
var provider = builder.Configuration["Database:Provider"] ?? "SqlServer";
builder.Services.AddDbContext<NeoDbContext>(o =>
{
    if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
        o.UseSqlite(builder.Configuration.GetConnectionString("Sqlite") ?? "Data Source=neo.db");
    else
        o.UseSqlServer(builder.Configuration.GetConnectionString("Neo"),
            sql => sql.EnableRetryOnFailure(3));
});

// Chiavi dei cookie salvate nella cartella dell'app, così il login resta valido dopo il riciclo del pool IIS.
builder.Services.AddDataProtection()
    .SetApplicationName("Neo")
    .PersistKeysToFileSystem(new DirectoryInfo(builder.Configuration["Neo:KeysPath"]
        ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data", "keys")));

builder.Services.AddSingleton<Clock>();
builder.Services.AddSingleton<AuthService>();
builder.Services.AddScoped<PlanService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<HealthIngestService>();
builder.Services.AddScoped<PushService>();
builder.Services.AddScoped<ExtraService>();
builder.Services.AddScoped<TrainingService>();
builder.Services.AddHttpClient();
builder.Services.AddSingleton<TranslatorService>();
builder.Services.AddSingleton<PushScheduler>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<PushScheduler>());

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/accesso";
        o.ExpireTimeSpan = TimeSpan.FromDays(60);
        o.SlidingExpiration = true;
        o.Cookie.Name = "neo.auth";
    });
builder.Services.AddAuthorization();
builder.Services.AddRazorPages(o =>
{
    o.Conventions.AuthorizeFolder("/");
    o.Conventions.AllowAnonymousToPage("/Account/Login");
    o.Conventions.AllowAnonymousToPage("/Account/Setup");
    o.Conventions.AllowAnonymousToPage("/Error");
});
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.Configure<ForwardedHeadersOptions>(o =>
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);

var app = builder.Build();

// Crea o aggiorna il database e genera il piano fino alla gara.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<NeoDbContext>();
    if (db.Database.IsSqlServer()) await db.Database.MigrateAsync();
    else await db.Database.EnsureCreatedAsync();
    var planService = scope.ServiceProvider.GetRequiredService<PlanService>();
    await planService.EnsurePlanAsync();
    await planService.RefreshMenuAsync();
}

app.UseForwardedHeaders();
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new Microsoft.AspNetCore.Localization.RequestCulture(italian),
    SupportedCultures = [italian], SupportedUICultures = [italian],
});
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}
if (app.Configuration.GetValue("Neo:HttpsRedirect", true)) app.UseHttpsRedirection();

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages().WithStaticAssets();
app.MapNeoApi();
app.MapWatchApi();
app.MapTranslatorApi();

app.Run();
