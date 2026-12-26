using System.Globalization;
using Neo.Web.Data;

namespace Neo.Web.Services;

public static class Ui
{
    public static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");

    public static string Date(DateOnly d) => It.TextInfo.ToTitleCase(d.ToString("dddd d MMMM", It));
    public static string Short(DateOnly d) => d.ToString("ddd d MMM", It);
    public static string Url(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static string Css(PlanItem i) => i.Type switch
    {
        ItemType.Meal => "meal", ItemType.Hydration => "water", ItemType.Workout => "work", _ => "check",
    };

    public static string Kind(PlanItem i) => i.Type switch
    {
        ItemType.Meal => "Pasto",
        ItemType.Hydration => "Acqua",
        ItemType.Check => "Controllo",
        _ => i.WorkoutKind switch
        {
            WorkoutKind.Rower => "Vogatore", WorkoutKind.Run => "Corsa", WorkoutKind.Calisthenics => "Corpo libero",
            WorkoutKind.Stretching => "Mobilità", WorkoutKind.Race => "Gara", WorkoutKind.Elliptical => "Ellittica",
            WorkoutKind.Sport => "Sport", _ => "Allenamento",
        },
    };

    public static string Status(ItemStatus s) => s switch
    {
        ItemStatus.Done => "Fatto", ItemStatus.Partial => "In parte", ItemStatus.Skipped => "Saltato", _ => "Da fare",
    };

    public static string Zone(int z) => z switch { 1 => "Recupero", 2 => "Facile", 3 => "Medio", 4 => "Forte", _ => "" };

    public static string Dur(int? sec)
    {
        if (sec is null) return "—";
        var t = TimeSpan.FromSeconds(sec.Value);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}h{t.Minutes:00}'" : t.Seconds == 0 ? $"{t.Minutes}'" : $"{t.Minutes}'{t.Seconds:00}\"";
    }

    public static string L(decimal ml) => (ml / 1000m).ToString("0.0#", It);

    public static decimal? ParseDecimal(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim().Replace(',', '.');
        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;
    }
}
