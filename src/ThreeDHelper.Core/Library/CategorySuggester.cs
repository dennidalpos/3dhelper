using System.Text.RegularExpressions;

namespace ThreeDHelper.Core.Library;

public static partial class CategorySuggester
{
    public const string Fallback = "Altro";

    // L'ordine conta: vince la prima regola con una parola in comune. Le categorie più specifiche vengono prima.
    private static readonly (string Category, string[] Words)[] Rules =
    [
        ("Natale", ["christmas", "xmas", "natale", "natalizio", "natalizia", "santa", "reindeer", "renna", "bauble", "ornament", "advent", "avvento", "snowman", "gift"]),
        ("Placche elettriche", ["placca", "placche", "placchetta", "bticino", "vimar", "gewiss", "wallplate", "faceplate"]),
        ("Lampade", ["lamp", "lampada", "lampade", "lampshade", "lithophane", "litofania", "lantern", "lanterna", "chandelier", "tealight", "paralume"]),
        ("Monete", ["coin", "cash", "moneta", "monete", "euro"]),
        ("Bagno", ["soap", "sapone", "toothbrush", "toothpaste", "spazzolino", "shower", "doccia", "bathroom", "bagno", "toilet", "razor"]),
        ("Vasi", ["vase", "vaso", "vasi", "planter", "flowerpot", "flower", "succulent", "cactus", "plant", "fioriera", "pianta"]),
        ("Cucina", ["kitchen", "cucina", "spice", "spezie", "portaspezie", "cutlery", "posate", "towel", "garbage", "tagliere", "mug", "cup", "coaster",
            "cookie", "coffee", "caffè", "fridge", "knife", "fork", "spoon", "pan", "bottle"]),
        // Dopo Cucina, così "pots and pans" non finisce tra i vasi.
        ("Vasi", ["pot"]),
        ("Natale", ["snowflake"]),
        ("Bambini", ["baby", "toy", "kid", "child", "children", "bimbi", "bambini", "giocattolo", "puzzle", "rattle", "sonaglio", "dinosaur", "flexi", "articulated",
            "octopus", "elephant", "horse", "rex", "doll", "fidget"]),
        ("Elettronica", ["nuc", "raspberry", "arduino", "esp32", "pcb", "usb", "hdmi", "cable", "cord", "smartphone", "phone", "iphone", "tablet", "laptop", "headphone",
            "battery", "batteries", "batterie", "charger", "server"]),
        ("Stampante e utensili", ["printer", "stampante", "stampanti", "filament", "filamento", "extruder", "nozzle", "ender", "prusa", "bambu", "spool", "calibration", "benchy",
            "tool", "utensile", "utensili", "screwdriver", "wrench", "plier", "drill", "tweezer", "clamp", "jig", "zip", "screw"]),
        ("Contenitori", ["box", "container", "contenitore", "contenitori", "scatola", "storage", "organizer", "organiser", "drawer", "cassetto", "basket", "tray", "stackable", "gridfinity", "pen", "pencil", "penne"]),
        ("Casa", ["hook", "gancio", "ganci", "hanger", "key", "chiavi", "holder", "ashtray", "cigarette", "trash", "bin", "clip", "shelf", "mensola", "stand", "mount", "bracket",
            "door", "car", "cart", "knob", "adapter", "replacement", "spare", "ricambio", "ricambi", "gear"]),
    ];

    public static readonly IReadOnlyList<string> Defaults = [.. Rules.Select(r => r.Category).Distinct().Order(StringComparer.CurrentCultureIgnoreCase), Fallback];

    // Separa "VaseV300" in "Vase V 300" e "1-baseFine" in "1 base Fine".
    [GeneratedRegex(@"\p{Lu}+(?!\p{Ll})|\p{Lu}?\p{Ll}+")] private static partial Regex Words();

    [GeneratedRegex(@"\b(vase|spiral)[ _-]mode\b", RegexOptions.IgnoreCase)] private static partial Regex PrintMode();

    /// <summary>Preferisce una categoria già presente nella libreria, poi le regole, infine "Altro".</summary>
    /// <param name="fileNames">Nomi dei modelli, usati solo se nome e tag non bastano.</param>
    public static string Suggest(string name, IEnumerable<string> tags, IEnumerable<string> existing, IEnumerable<string>? fileNames = null)
    {
        var used = existing.Order(StringComparer.OrdinalIgnoreCase).ToList();
        return Match(tags.Append(name), used) ?? Match(fileNames ?? [], used) ?? Existing(Fallback, used);
    }

    private static string? Match(IEnumerable<string> texts, List<string> existing)
    {
        var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var original in texts)
        {
            // "Vase mode" è un modo di stampare, non un vaso.
            var text = PrintMode().Replace(original, " ");
            words.UnionWith(text.Split([' ', '-', '_', '+', '.', '(', ')', ',', '&', '/', '\\'], StringSplitOptions.RemoveEmptyEntries));
            words.UnionWith(Words().Matches(text).Select(m => m.Value));
        }
        foreach (var category in existing)
            if (category.Split('\\')[^1].Split(' ').All(words.Contains))
                return category;
        foreach (var (category, keys) in Rules)
            if (keys.Any(k => words.Contains(k) || words.Contains(k + "s") || words.Contains(k + "es")))
                return Existing(category, existing);
        return null;
    }

    // Una sola grafia per categoria: su Windows "vasi" e "Vasi" sono la stessa cartella.
    private static string Existing(string category, List<string> existing) =>
        existing.FirstOrDefault(c => c.Equals(category, StringComparison.OrdinalIgnoreCase)) ?? category;
}
