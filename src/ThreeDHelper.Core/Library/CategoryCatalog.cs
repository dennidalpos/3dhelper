namespace ThreeDHelper.Core.Library;

/// <param name="Original">Nome usato da Thingiverse.</param>
/// <param name="Title">Nome da mostrare, con la sottocategoria dopo la barra: "Casa\Cucina".</param>
public sealed record CatalogCategory(string Original, string Title, int? SiteId = null)
{
    /// <summary>Cartella in snake_case: "casa\cucina".</summary>
    public string Path { get; } = NameNormalizer.SnakePath(Title);
}

/// <summary>Categorie di Thingiverse (rilevate dal sito il 2027-01-01) con i nomi italiani usati per le cartelle.</summary>
public static class CategoryCatalog
{
    private static readonly (string Original, string Name, int Id, (string Original, string Name)[] Children)[] Source =
    [
        ("3D Printing", "Stampa 3D", 73, [("3D Printer Accessories", "Accessori stampante"), ("3D Printer Extruders", "Estrusori"), ("3D Printer Parts", "Parti stampante"),
            ("3D Printers", "Stampanti"), ("3D Printing Tests", "Test di stampa")]),
        ("Art", "Arte", 63, [("2D Art", "Arte 2D"), ("Art Tools", "Strumenti artistici"), ("Coins & Badges", "Monete e distintivi"), ("Interactive Art", "Arte interattiva"),
            ("Math Art", "Arte matematica"), ("Scans & Replicas", "Scansioni e repliche"), ("Sculptures", "Sculture"), ("Signs & Logos", "Insegne e loghi")]),
        ("Fashion", "Moda", 64, [("Accessories", "Accessori"), ("Bracelets", "Bracciali"), ("Costume", "Costumi"), ("Earrings", "Orecchini"), ("Glasses", "Occhiali"),
            ("Jewelry", "Gioielli"), ("Keychains", "Portachiavi"), ("Rings", "Anelli")]),
        ("Gadgets", "Gadget", 65, [("Audio", "Audio"), ("Camera", "Fotocamera"), ("Computer", "Computer"), ("Mobile Phone", "Telefono"), ("Tablet", "Tablet"), ("Video Games", "Videogiochi")]),
        ("Hobby", "Hobby", 66, [("Automotive", "Auto"), ("DIY", "Fai da te"), ("Electronics", "Elettronica"), ("Music", "Musica"), ("R/C Vehicles", "Veicoli RC"),
            ("Robotics", "Robotica"), ("Sport & Outdoors", "Sport e aria aperta")]),
        ("Household", "Casa", 67, [("Bathroom", "Bagno"), ("Containers", "Contenitori"), ("Decor", "Decorazioni"), ("Household Supplies", "Articoli per la casa"),
            ("Kitchen & Dining", "Cucina"), ("Office", "Ufficio"), ("Organization", "Organizzazione"), ("Outdoor & Garden", "Giardino"), ("Pets", "Animali domestici"),
            ("Replacement Parts", "Ricambi")]),
        ("Learning", "Didattica", 69, [("Biology", "Biologia"), ("Engineering", "Ingegneria"), ("Math", "Matematica"), ("Physics & Astronomy", "Fisica e astronomia")]),
        ("Models", "Modelli", 70, [("Animals", "Animali"), ("Buildings & Structures", "Edifici e strutture"), ("Creatures", "Creature"), ("Food & Drink", "Cibo e bevande"),
            ("Model Furniture", "Mobili in miniatura"), ("Model Robots", "Robot in miniatura"), ("People", "Persone"), ("Props", "Oggetti di scena"), ("Vehicles", "Veicoli")]),
        ("Tools", "Utensili", 71, [("Hand Tools", "Utensili a mano"), ("Machine Tools", "Macchine utensili"), ("Tool Holders & boxes", "Portautensili e scatole"), ("Parts", "Parti")]),
        ("Toys & Games", "Giochi", 72, [("Chess", "Scacchi"), ("Construction Toys", "Costruzioni"), ("Dice", "Dadi"), ("Games", "Giochi di società"),
            ("Mechanical Toys", "Giocattoli meccanici"), ("Playsets", "Playset"), ("Puzzles", "Rompicapo"), ("Toy & Game Accessories", "Accessori per giochi")]),
        ("Other", "Altro", 0, []),
    ];

    public static IReadOnlyList<CatalogCategory> Top { get; } = [.. Source.Select(s => new CatalogCategory(s.Original, s.Name, s.Id))];

    public static IReadOnlyList<CatalogCategory> All { get; } =
        [.. Source.SelectMany(s => s.Children.Select(c => new CatalogCategory(c.Original, $@"{s.Name}\{c.Name}")).Prepend(new CatalogCategory(s.Original, s.Name, s.Id)))];

    private static readonly HashSet<string> Roots = new(Top.Select(c => c.Path), StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> Titles = All.ToDictionary(c => c.Path, c => c.Title, StringComparer.OrdinalIgnoreCase);

    /// <summary>Vero se la cartella appartiene alla struttura di Thingiverse; le altre sono categorie personali.</summary>
    public static bool Contains(string category) => Roots.Contains(NameNormalizer.SnakePath(category).Split('\\')[0]);

    /// <summary>Vero per le categorie fisse, che non si possono rinominare; le sottocartelle aggiunte dall'utente sì.</summary>
    public static bool IsFixed(string category) => Titles.ContainsKey(NameNormalizer.SnakePath(category));

    /// <summary>Nome leggibile di una cartella di categoria: "stampa_3d\test_di_stampa" diventa "Stampa 3D\Test di stampa".</summary>
    public static string TitleOf(string path)
    {
        if (path.Length == 0) return "";
        if (Titles.TryGetValue(NameNormalizer.SnakePath(path), out var title)) return title;
        var name = Path.GetFileName(path).Replace('_', ' ').Trim();
        if (name.Length == 0) name = Path.GetFileName(path);
        name = char.ToUpperInvariant(name[0]) + name[1..];
        return Path.GetDirectoryName(path) is { Length: > 0 } parent ? $@"{TitleOf(parent)}\{name}" : name;
    }
}
