using System.Text.RegularExpressions;

namespace ThreeDHelper.Core.Library;

public static partial class CategorySuggester
{
    public const string Fallback = "altro";
    private const string Supplies = @"Casa\Articoli per la casa";

    // Parole che dicono l'uso solo insieme: serve una parola di ogni gruppo. Vengono prima delle regole a parola singola.
    private static readonly (string Category, string[] First, string[] Second)[] Pairs =
    [
        (@"Casa\Cucina", ["bag", "chip", "sacchetto", "sacchetti"], ["clip"]),
        (@"Casa\Ufficio", ["pen", "pencil", "penne", "portapenne"], ["vase", "vaso", "vasi"]),
        (@"Casa\Animali domestici", ["cat", "kitten", "gatto", "gatti", "dog", "cane", "cani"], ["drinking", "fountain", "waterer", "abbeveratoio", "fontanella"]),
        (@"Stampa 3D\Test di stampa", ["bed", "buildplate", "piano"], ["test", "prova", "leveling", "levelling", "livellamento"]),
        (@"Casa\Organizzazione", ["cable", "cord", "usb", "cavo", "cavi"], ["organizer", "organiser", "organizzatore", "storage"]),
    ];

    // L'ordine conta: vince la prima regola con una parola in comune. Le categorie più specifiche vengono prima.
    // "Personal" è una categoria senza equivalente su Thingiverse: si usa solo se l'utente la ha già.
    private static readonly (string Category, string? Personal, string[] Words)[] Rules =
    [
        (@"Casa\Decorazioni", "Natale", ["christmas", "xmas", "natale", "natalizio", "natalizia", "santa", "reindeer", "renna", "bauble", "ornament", "advent", "avvento", "snowman", "gift"]),
        (Supplies, "Placche elettriche", ["placca", "placche", "placchetta", "bticino", "vimar", "gewiss", "wallplate", "faceplate"]),
        (@"Moda\Portachiavi", null, ["keychain", "keyring", "portachiavi"]),
        (@"Moda\Orecchini", null, ["earring", "orecchino", "orecchini"]),
        (@"Moda\Bracciali", null, ["bracelet", "bracciale", "bracciali"]),
        (@"Moda\Gioielli", null, ["jewelry", "jewellery", "necklace", "pendant", "collana", "ciondolo", "gioiello", "gioielli"]),
        (@"Moda\Occhiali", null, ["glasses", "sunglasses", "eyeglass", "occhiali"]),
        (@"Moda\Costumi", null, ["costume", "cosplay", "mask", "maschera", "helmet"]),
        (@"Casa\Decorazioni", null, ["lamp", "lampada", "lampade", "lampshade", "lithophane", "litofania", "lantern", "lanterna", "chandelier", "tealight", "paralume"]),
        (@"Arte\Monete e distintivi", null, ["coin", "cash", "moneta", "monete", "euro", "badge", "medal", "medaglia"]),
        (@"Casa\Bagno", null, ["soap", "sapone", "toothbrush", "toothpaste", "spazzolino", "shower", "doccia", "bathroom", "bagno", "toilet", "razor"]),
        (@"Casa\Decorazioni", null, ["vase", "vaso", "vasi", "flower"]),
        (@"Casa\Giardino", null, ["planter", "flowerpot", "succulent", "cactus", "plant", "fioriera", "pianta", "garden", "giardino", "sprinkler"]),
        (@"Casa\Cucina", null, ["kitchen", "cucina", "spice", "spezie", "portaspezie", "cutlery", "posate", "towel", "garbage", "tagliere", "mug", "cup", "coaster",
            "cookie", "coffee", "caffè", "fridge", "knife", "fork", "spoon", "pan", "bottle"]),
        // Dopo Cucina, così "pots and pans" non finisce in giardino.
        (@"Casa\Giardino", null, ["pot"]),
        (@"Casa\Decorazioni", "Natale", ["snowflake"]),
        (@"Casa\Animali domestici", null, ["pet", "litter", "leash", "kennel", "birdhouse", "feeder", "guinzaglio"]),
        (@"Giochi\Scacchi", null, ["chess", "scacchi"]),
        (@"Giochi\Dadi", null, ["dice", "dadi", "d20"]),
        (@"Giochi\Rompicapo", null, ["puzzle", "rompicapo"]),
        (@"Giochi\Giocattoli meccanici", null, ["baby", "toy", "kid", "child", "children", "bimbi", "bambini", "giocattolo", "rattle", "sonaglio", "flexi", "articulated", "fidget", "doll"]),
        (@"Gadget\Telefono", null, ["smartphone", "phone", "iphone", "telefono"]),
        (@"Gadget\Tablet", null, ["tablet", "ipad", "kindle"]),
        (@"Gadget\Audio", null, ["headphone", "earbud", "airpod", "speaker", "cuffie"]),
        (@"Gadget\Fotocamera", null, ["camera", "gopro", "tripod", "lens", "fotocamera"]),
        (@"Gadget\Videogiochi", null, ["xbox", "playstation", "ps5", "nintendo", "joystick", "controller"]),
        (@"Gadget\Computer", null, ["nuc", "laptop", "usb", "hdmi", "keyboard", "server", "ssd", "computer"]),
        (@"Hobby\Elettronica", null, ["raspberry", "arduino", "esp32", "pcb", "cable", "cord", "battery", "batteries", "batterie", "charger", "led", "sensor"]),
        (@"Stampa 3D\Test di stampa", null, ["calibration", "benchy", "calibrazione"]),
        (@"Stampa 3D\Estrusori", null, ["extruder", "nozzle", "hotend", "estrusore"]),
        (@"Stampa 3D\Accessori stampante", null, ["printer", "stampante", "stampanti", "filament", "filamento", "ender", "prusa", "bambu", "spool", "effector"]),
        (@"Utensili\Utensili a mano", null, ["tool", "utensile", "utensili", "screwdriver", "wrench", "plier", "drill", "tweezer", "clamp", "jig", "zip", "screw"]),
        (@"Casa\Ufficio", null, ["pen", "pencil", "penne", "portapenne", "desk", "scrivania", "office", "bookmark"]),
        (@"Casa\Contenitori", null, ["box", "container", "contenitore", "contenitori", "scatola", "basket", "bucket", "stackable"]),
        (@"Casa\Organizzazione", null, ["storage", "organizer", "organiser", "drawer", "cassetto", "tray", "gridfinity", "hook", "gancio", "ganci", "hanger", "shelf", "mensola", "mensole"]),
        // Dopo gli oggetti utili: un gancio a forma di gatto è un gancio.
        (@"Modelli\Animali", null, ["dinosaur", "octopus", "elephant", "horse", "rex", "cat", "kitten", "dog", "gatto", "cane", "owl", "bear", "orso", "frog", "bird", "fish"]),
        (@"Modelli\Creature", null, ["dragon", "drago", "monster", "mostro", "alien"]),
        (@"Hobby\Auto", null, ["car", "auto", "bmw", "motorcycle", "bike"]),
        (@"Casa\Ricambi", null, ["replacement", "spare", "ricambio", "ricambi", "adapter", "knob", "gear"]),
        (@"Arte\Insegne e loghi", null, ["sign", "logo", "insegna", "letter", "font"]),
        (@"Arte\Sculture", null, ["statue", "bust", "sculpture", "statua", "scultura", "figurine"]),
        (Supplies, null, ["key", "chiavi", "holder", "ashtray", "cigarette", "trash", "bin", "clip", "stand", "mount", "bracket", "door", "cart"]),
        // In fondo, così contano solo per ciò che finirebbe in "Altro".
        (@"Casa\Decorazioni", null, ["moon", "luna", "lune"]),
        (@"Arte\Sculture", null, ["meme", "sahur", "trollface", "doge"]),
    ];

    // Equivalenti delle categorie usate fino alla 0.2, quando le parole del progetto non dicono di più.
    private static readonly Dictionary<string, string> Former = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bagno"] = @"Casa\Bagno",
        ["bambini"] = "Giochi",
        ["casa"] = Supplies,
        ["contenitori"] = @"Casa\Contenitori",
        ["cucina"] = @"Casa\Cucina",
        ["elettronica"] = @"Hobby\Elettronica",
        ["lampade"] = @"Casa\Decorazioni",
        ["monete"] = @"Arte\Monete e distintivi",
        ["stampante_e_utensili"] = "Utensili",
        ["vasi"] = @"Casa\Decorazioni",
    };
    // Categorie che raccolgono cose diverse: qui contano prima le parole del progetto.
    private static readonly HashSet<string> Mixed = new(StringComparer.OrdinalIgnoreCase) { "bambini", "casa", "elettronica", "stampante_e_utensili", Fallback };

    // Separa "VaseV300" in "Vase V 300" e "1-baseFine" in "1 base Fine".
    [GeneratedRegex(@"\p{Lu}+(?!\p{Ll})|\p{Lu}?\p{Ll}+")] private static partial Regex Words();

    [GeneratedRegex(@"\b(vase|spiral)[ _-]mode\b", RegexOptions.IgnoreCase)] private static partial Regex PrintMode();

    [GeneratedRegex(@"\btea[ _-]light", RegexOptions.IgnoreCase)] private static partial Regex TeaLight();

    /// <summary>Preferisce una categoria personale nominata dal progetto, poi la struttura di Thingiverse, infine "Altro".</summary>
    /// <returns>Percorso della categoria in snake_case.</returns>
    /// <param name="fileNames">Nomi dei modelli, usati solo se nome e tag non bastano.</param>
    public static string Suggest(string name, IEnumerable<string> tags, IEnumerable<string> existing, IEnumerable<string>? fileNames = null)
    {
        var used = existing.Select(NameNormalizer.SnakePath).Distinct().Order(StringComparer.Ordinal).ToList();
        return Match(tags.Append(name), used) ?? Match(fileNames ?? [], used) ?? Fallback;
    }

    /// <summary>Categoria di Thingiverse equivalente a quella attuale; null se il progetto sta già bene dov'è, per esempio in una categoria solo dell'utente.</summary>
    public static string? Convert(Project project)
    {
        var current = NameNormalizer.SnakePath(project.Category);
        var isFallback = current.Equals(Fallback, StringComparison.OrdinalIgnoreCase);
        if (project.IsLoose || (!Former.ContainsKey(current) && !isFallback)) return null;
        var found = Mixed.Contains(current) ? Match(project.Metadata.Tags.Append(project.Name), []) ?? Match(project.Models.Select(m => Path.GetFileNameWithoutExtension(m.RelativePath)), []) : null;
        var target = found ?? (isFallback ? Fallback : NameNormalizer.SnakePath(Former[current]));
        return target.Equals(current, StringComparison.OrdinalIgnoreCase) ? null : target;
    }

    private static string? Match(IEnumerable<string> texts, List<string> existing)
    {
        var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var original in texts)
        {
            // "Vase mode" è un modo di stampare, non un vaso.
            var text = TeaLight().Replace(PrintMode().Replace(original, " "), "tealight");
            words.UnionWith(text.Split([' ', '-', '_', '+', '.', '(', ')', ',', '&', '/', '\\'], StringSplitOptions.RemoveEmptyEntries));
            words.UnionWith(Words().Matches(text).Select(m => m.Value));
        }
        foreach (var category in existing)
            if (!CategoryCatalog.Contains(category) && category.Split('\\')[^1].Split('_').All(words.Contains))
                return category;
        bool Has(string[] keys) => keys.Any(k => words.Contains(k) || words.Contains(k + "s") || words.Contains(k + "es"));
        foreach (var (category, first, second) in Pairs)
            if (Has(first) && Has(second)) return NameNormalizer.SnakePath(category);
        foreach (var (category, personal, keys) in Rules)
            if (Has(keys))
                return personal is not null && existing.Contains(NameNormalizer.Snake(personal)) ? NameNormalizer.Snake(personal) : NameNormalizer.SnakePath(category);
        return null;
    }
}
