namespace Neo.Web.Plan;

/// <summary>Valori nutrizionali per 100 g (a crudo), da tabelle CREA/USDA arrotondate.</summary>
public static class FoodTable
{
    public record Nutrients(int Kcal, decimal Protein, decimal Carbs, decimal Fat);

    private static readonly Dictionary<string, Nutrients> Per100 = new(StringComparer.OrdinalIgnoreCase)
    {
        ["yogurt greco 0%"] = new(57, 10m, 4m, 0.4m),
        ["fiocchi d'avena"] = new(372, 13.5m, 58.7m, 7m),
        ["banana"] = new(89, 1.1m, 22.8m, 0.3m),
        ["noci"] = new(654, 15.2m, 7m, 65m),
        ["mela"] = new(52, 0.3m, 13.8m, 0.2m),
        ["pasta integrale"] = new(340, 13m, 66m, 2.5m),
        ["passata di pomodoro"] = new(30, 1.3m, 5m, 0.2m),
        ["tonno al naturale"] = new(103, 24m, 0m, 0.8m),
        ["verdure"] = new(25, 1.8m, 4m, 0.3m),
        ["olio extravergine"] = new(899, 0m, 0m, 99.9m),
        ["pane integrale"] = new(245, 9m, 43m, 3.4m),
        ["bresaola"] = new(151, 32m, 0.5m, 2m),
        ["petto di pollo"] = new(110, 23m, 0m, 1.5m),
        ["patate"] = new(77, 2m, 17m, 0.1m),
        ["fiocchi di latte"] = new(98, 11m, 3.4m, 4.3m),
        ["pane comune"] = new(270, 8.5m, 55m, 1.5m),
        ["miele"] = new(304, 0.3m, 82m, 0m),
        ["latte parzialmente scremato"] = new(46, 3.3m, 4.9m, 1.6m),
        ["proteine whey"] = new(380, 78m, 6m, 5m),
        ["riso basmati"] = new(350, 7.5m, 78m, 0.8m),
        ["lenticchie secche"] = new(325, 24m, 50m, 1.5m),
        ["parmigiano"] = new(392, 33m, 0m, 28m),
        ["kiwi"] = new(61, 1.1m, 14.7m, 0.5m),
        ["salmone"] = new(208, 20m, 0m, 13m),
        ["arancia"] = new(47, 0.9m, 11.8m, 0.1m),
        ["farro"] = new(340, 15m, 67m, 2.5m),
        ["ceci lessati"] = new(120, 7m, 16m, 2.5m),
        ["uova"] = new(143, 12.6m, 0.7m, 9.5m),
        ["pasta di semola"] = new(353, 12.5m, 71m, 1.5m),
        ["fesa di tacchino"] = new(107, 24m, 0m, 1.2m),
        ["merluzzo"] = new(82, 18m, 0m, 0.7m),
        ["manzo magro"] = new(130, 21.5m, 0m, 5m),
        ["cioccolato fondente 85%"] = new(600, 10m, 20m, 50m),
        ["macinato magro di manzo"] = new(140, 20.5m, 0m, 6.5m),
        ["pizza margherita"] = new(250, 10m, 33m, 8.5m),
        ["gel energetico"] = new(260, 0m, 65m, 0m),
        ["marmellata"] = new(220, 0.5m, 55m, 0m),
        ["fette biscottate"] = new(410, 11m, 75m, 6m),
    };

    public static Nutrients For(string food, int grams)
    {
        if (!Per100.TryGetValue(food, out var n)) return new(0, 0, 0, 0);
        decimal f = grams / 100m;
        return new((int)Math.Round(n.Kcal * f), Math.Round(n.Protein * f, 1), Math.Round(n.Carbs * f, 1), Math.Round(n.Fat * f, 1));
    }

    public static bool Has(string food) => Per100.ContainsKey(food);
}
