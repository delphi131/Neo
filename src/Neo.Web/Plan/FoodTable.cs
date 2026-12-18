namespace Neo.Web.Plan;

/// <summary>Valori nutrizionali per 100 g (a crudo), da tabelle CREA/USDA arrotondate.</summary>
public static class FoodTable
{
    public record Nutrients(int Kcal, decimal Protein, decimal Carbs, decimal Fat);

    private static readonly Dictionary<string, Nutrients> Per100 = new(StringComparer.OrdinalIgnoreCase)
    {
        ["yogurt greco 0%"] = new(57, 10m, 4m, 0.4m),
        ["fiocchi d'avena"] = new(372, 13.5m, 58.7m, 7m),
        ["noci"] = new(654, 15.2m, 7m, 65m),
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
        ["salmone"] = new(208, 20m, 0m, 13m),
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
        ["gallette di riso"] = new(380, 8m, 80m, 2.8m),
    };

    public static Nutrients For(string food, int grams)
    {
        if (!Per100.TryGetValue(food, out var n)) return new(0, 0, 0, 0);
        decimal f = grams / 100m;
        return new((int)Math.Round(n.Kcal * f), Math.Round(n.Protein * f, 1), Math.Round(n.Carbs * f, 1), Math.Round(n.Fat * f, 1));
    }

    public static bool Has(string food) => Per100.ContainsKey(food);

    public static IEnumerable<string> All => Per100.Keys.OrderBy(k => k, StringComparer.Create(new System.Globalization.CultureInfo("it-IT"), true));

    // ------------------------------------------------------------------ sostituzioni

    public enum Group { Carboidrati, Proteine, Latticini, Grassi, Dolci, Verdure, Altro }

    private static readonly Dictionary<string, Group> Groups = new(StringComparer.OrdinalIgnoreCase)
    {
        ["fiocchi d'avena"] = Group.Carboidrati, ["pasta integrale"] = Group.Carboidrati, ["pane integrale"] = Group.Carboidrati,
        ["patate"] = Group.Carboidrati, ["pane comune"] = Group.Carboidrati, ["riso basmati"] = Group.Carboidrati,
        ["farro"] = Group.Carboidrati, ["pasta di semola"] = Group.Carboidrati, ["fette biscottate"] = Group.Carboidrati,
        ["gallette di riso"] = Group.Carboidrati,
        ["tonno al naturale"] = Group.Proteine, ["bresaola"] = Group.Proteine, ["petto di pollo"] = Group.Proteine,
        ["salmone"] = Group.Proteine, ["uova"] = Group.Proteine, ["fesa di tacchino"] = Group.Proteine, ["merluzzo"] = Group.Proteine,
        ["manzo magro"] = Group.Proteine, ["macinato magro di manzo"] = Group.Proteine, ["lenticchie secche"] = Group.Proteine,
        ["ceci lessati"] = Group.Proteine, ["proteine whey"] = Group.Proteine,
        ["yogurt greco 0%"] = Group.Latticini, ["fiocchi di latte"] = Group.Latticini, ["latte parzialmente scremato"] = Group.Latticini,
        ["parmigiano"] = Group.Latticini,
        ["noci"] = Group.Grassi, ["olio extravergine"] = Group.Grassi, ["cioccolato fondente 85%"] = Group.Grassi,
        ["miele"] = Group.Dolci, ["marmellata"] = Group.Dolci, ["gel energetico"] = Group.Dolci,
        ["verdure"] = Group.Verdure, ["passata di pomodoro"] = Group.Verdure,
        ["pizza margherita"] = Group.Altro,
    };

    public static Group GroupOf(string food) => Groups.TryGetValue(food, out var g) ? g : Group.Altro;

    /// <summary>
    /// Grammi di <paramref name="to"/> equivalenti a <paramref name="grams"/> di <paramref name="from"/>:
    /// stessi carboidrati per carboidrati e dolci, stesse proteine per proteine e latticini, stesse calorie per il resto.
    /// </summary>
    public static int Equivalent(string from, int grams, string to)
    {
        if (!Per100.TryGetValue(from, out var a) || !Per100.TryGetValue(to, out var b)) return grams;
        var g = GroupOf(from);
        decimal num, den;
        if (g == Group.Verdure && GroupOf(to) == Group.Verdure) return grams;
        if (g is Group.Carboidrati or Group.Dolci && b.Carbs > 5) { num = a.Carbs; den = b.Carbs; }
        else if (g is Group.Proteine or Group.Latticini && b.Protein > 3 && GroupOf(to) is Group.Proteine or Group.Latticini) { num = a.Protein; den = b.Protein; }
        else { num = a.Kcal; den = b.Kcal; }
        if (den <= 0) return grams;
        var raw = grams * num / den;
        var rounded = (int)(Math.Round(raw / 5m) * 5);
        return Math.Clamp(rounded, 5, 1000);
    }

    /// <summary>Alternative dello stesso gruppo con la quantità equivalente.</summary>
    public static List<(string Food, int Grams)> Alternatives(string food, int grams)
    {
        var g = GroupOf(food);
        return All.Where(f => !f.Equals(food, StringComparison.OrdinalIgnoreCase) && GroupOf(f) == g && f != "gel energetico")
            .Select(f => (f, Equivalent(food, grams, f))).ToList();
    }
}
