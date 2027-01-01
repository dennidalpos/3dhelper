namespace ThreeDHelper.Core.Library;

public static class CategorySuggester
{
    public const string Fallback = "Altro";
    public static readonly IReadOnlyList<string> Defaults = ["Casa", "Utensili", "Ricambi", "Elettronica", "Stampante", Fallback];

    // L'ordine conta: vince la prima regola che corrisponde a una parola del nome o a un tag.
    private static readonly (string Category, string[] Words)[] Rules =
    [
        ("Stampante", ["printer", "stampante", "stampanti", "filament", "filamento", "extruder", "nozzle", "ender", "prusa", "bambu", "spool", "calibration"]),
        ("Elettronica", ["nuc", "raspberry", "arduino", "pcb", "usb", "cable", "cord", "smartphone", "phone", "battery", "batterie", "rack", "charger"]),
        ("Ricambi", ["ricambio", "ricambi", "spare", "replacement", "repair", "gear", "knob", "bracket", "adapter"]),
        ("Utensili", ["tool", "tools", "utensili", "screwdriver", "wrench", "drill", "tweezers", "clamp", "jig", "zip", "tie"]),
        ("Casa", ["kitchen", "cucina", "soap", "dispenser", "hook", "ganci", "gancio", "vase", "vaso", "lamp", "lampada", "key", "holder",
            "ashtray", "cigarette", "trash", "bin", "clip", "storage", "organizer", "shelf", "placche", "coin", "cart", "car", "box"]),
    ];

    /// <summary>Preferisce una categoria già presente nella libreria, poi le regole, infine "Altro".</summary>
    public static string Suggest(string name, IEnumerable<string> tags, IEnumerable<string> existing)
    {
        var words = tags.Append(name)
            .SelectMany(t => t.Split([' ', '-', '_', '+', '.', '(', ')', ',', '&'], StringSplitOptions.RemoveEmptyEntries))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var category in existing.Order(StringComparer.OrdinalIgnoreCase))
            if (category.Split('\\')[^1].Split(' ').All(words.Contains))
                return category;
        foreach (var (category, keys) in Rules)
            if (keys.Any(words.Contains))
                return category;
        return Fallback;
    }
}
