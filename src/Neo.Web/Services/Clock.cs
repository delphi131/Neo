namespace Neo.Web.Services;

/// <summary>Ora locale dell'utente (di default Europe/Rome), indipendente dal fuso del server IIS.</summary>
public class Clock(IConfiguration config)
{
    private readonly TimeZoneInfo _tz = Find(config["Neo:TimeZone"] ?? "Europe/Rome");

    private static TimeZoneInfo Find(string id)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch { return TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time"); }
    }

    public TimeZoneInfo Zone => _tz;
    public virtual DateTime Now => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, _tz);
    public DateOnly Today => DateOnly.FromDateTime(Now);
    public DateTime ToLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _tz);
    public DateTime ToUtc(DateOnly d, TimeOnly t) => TimeZoneInfo.ConvertTimeToUtc(d.ToDateTime(t), _tz);
}
