using System.IO.Compression;
using System.Text;
using System.Text.Json;
using static System.Math;

namespace ThreeDHelper.UiChecks;

/// <summary>Libreria dimostrativa con modelli e autori inventati: due cartelle, doppioni, varianti e un gruppo da riordinare.</summary>
internal sealed class DemoLibrary
{
    private readonly record struct P3(double X, double Y, double Z);
    private delegate double Radius(double u, double a);

    public string Root { get; }
    public string Main => Path.Combine(Root, "stampe_3d");
    public string Second => Path.Combine(Root, "progetti_officina");
    public string Downloads => Path.Combine(Root, "scaricati");

    public DemoLibrary(string root)
    {
        Root = root;
        Directory.CreateDirectory(Downloads);
        var small = Vase(34, 90, .28, 16, 1.2);
        var tall = Vase(26, 120, .15, 12, 2);
        var planter = Lathe(Polygon(32, 7, .35), 80, 3, 84);
        Add(Main, @"casa\decorazioni", "Twisted vase", "Ada Demo", "001001", ("vase_small", small), ("vase_tall", tall), ("vase_wavy", Vase(34, 90, .3, 9, .5)));
        Add(Main, @"casa\giardino", "Faceted planter", "Bruno Demo", "001002", ("planter", planter));
        Add(Main, @"casa\ufficio", "Pencil cup", "Carla Demo", "001003", ("cup", Lathe(Polygon(32, 6), 100, 3, twist: .7)));
        Add(Main, @"casa\contenitori", "Stackable box", "Ada Demo", "001004", ("box", Lathe(Rectangle(45, 35), 45, 2.5, 360, 4)), ("box_low", Lathe(Rectangle(45, 35), 25, 2.5, 360, 4)));
        Add(Main, @"casa\cucina_e_pranzo", "Cookie cutter", "Dario Demo", "001005", ("star", Ring((_, a) => 38 + 10 * Cos(5 * a), (_, a) => 36 + 10 * Cos(5 * a), 20)));
        Add(Main, @"Da Sistemare\giocattoli", "Spinning top", "Ada Demo", "001008", ("top", Lathe(Profile((0, 2), (.25, 36), (.4, 34), (.5, 6), (1, 5)), 60, steps: 80)));
        Add(Main, "regali", "Lantern", "Dario Demo", "001012", ("lantern", Vase(30, 100, .3, 20, 1.5, 2)));
        Add(Second, "officina", "Gear set", "Carla Demo", "001007", ("gear_12", Gear(38, 12)), ("gear_8", Gear(28, 8)));
        Add(Second, "officina", "Cable spool", "Ada Demo", "001011", ("spool", Lathe(Profile((0, 34), (.2, 34), (.4, 12), (.6, 12), (.8, 34), (1, 34)), 60, steps: 60)));
        Add(Second, "officina", "Sensor case", "Dario Demo", "001010", ("case", Lathe(Rectangle(45, 30), 22, 2.5, 360, 4)));
        Add(Second, @"casa\cucina_e_pranzo", "Measuring cup", "Bruno Demo", "001006", ("cup_100", Lathe((u, _) => 30 + 5 * u, 80, 2.5)), ("cup_50", Lathe((u, _) => 24 + 4 * u, 60, 2.5)));
        Add(Second, @"giochi\scacchi", "Tower", "Carla Demo", "001009", ("tower", Lathe(Profile((0, 20), (.12, 20), (.18, 12), (.7, 9), (.78, 16), (1, 16)), 80, sides: 8, steps: 80)));
        Add(Second, @"casa\giardino", "Faceted planter", "Bruno Demo", "001002", ("planter", planter));
        // Copia parziale senza indirizzo di origine: due modelli del vaso su tre.
        Add(Second, "regali", "Vase copy", "Ada Demo", null, ("a", small), ("b", tall));
    }

    /// <summary>Tanti progetti piccoli in una categoria da rinominare, per avere il tempo di interrompere il riordino.</summary>
    public string AddUntidy(int count)
    {
        var root = Path.Combine(Root, "da_riordinare");
        for (var i = 0; i < count; i++) SaveStl(Path.Combine(root, "Casa Mia", $"Pezzo Numero {i:000}", "pezzo.stl"), Tetrahedron(10 + i * .01));
        return root;
    }

    /// <summary>Uno ZIP come quelli scaricati; con <paramref name="nested"/> contiene un secondo ZIP.</summary>
    public string AddDownload(string name, bool nested = false, bool large = false)
    {
        var path = Path.Combine(Downloads, name + ".zip");
        var size = 10 + name.Sum(c => c) % 50 + name.Length * .1;
        // Scritto altrove e poi spostato: l'app non deve vederlo a metà.
        var partial = Path.Combine(Root, name + ".partial");
        using (var zip = ZipFile.Open(partial, ZipArchiveMode.Create))
        {
            Entry(zip, "pezzo.stl", large ? Vase(size, 90, .28, 16, 1.2) : Tetrahedron(size));
            if (nested)
            {
                using var memory = new MemoryStream();
                using (var inner = new ZipArchive(memory, ZipArchiveMode.Create, true)) Entry(inner, "interno.stl", Tetrahedron(size + 7));
                using var target = zip.CreateEntry("parti.zip").Open();
                target.Write(memory.ToArray());
            }
        }
        File.Move(partial, path);
        return path;

        static void Entry(ZipArchive zip, string name, List<P3[]> mesh)
        {
            using var stream = zip.CreateEntry(name, CompressionLevel.Fastest).Open();
            WriteStl(stream, mesh);
        }
    }

    private static void Add(string root, string category, string title, string author, string? code, params (string Name, List<P3[]> Mesh)[] models)
    {
        var folder = Path.Combine(root, category, title.ToLowerInvariant().Replace(' ', '_'));
        foreach (var (name, mesh) in models) SaveStl(Path.Combine(folder, "files", name + ".stl"), mesh);
        Directory.CreateDirectory(Path.Combine(folder, ".3dhelper"));
        File.WriteAllText(Path.Combine(folder, ".3dhelper", "project.json"), JsonSerializer.Serialize(new
        {
            Version = 1,
            Name = title,
            Category = category,
            Favorite = title == "Twisted vase",
            SourceUrl = code is null ? null : "https://www.thingiverse.com/thing:" + code,
            SourceConfirmed = code is not null,
            Author = author,
            License = "CC BY 4.0",
            IncludeSubfolders = true,
            Tags = new[] { "regalo", "pla", "stampa lunga" },
        }));
    }

    private static void SaveStl(string path, List<P3[]> mesh)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = File.Create(path);
        WriteStl(stream, mesh);
    }

    private static void WriteStl(Stream stream, List<P3[]> mesh)
    {
        using var writer = new BinaryWriter(new BufferedStream(stream, 1 << 16), Encoding.ASCII);
        writer.Write(Encoding.ASCII.GetBytes("demo".PadRight(80)));
        writer.Write(mesh.Count);
        foreach (var triangle in mesh)
        {
            for (var i = 0; i < 3; i++) writer.Write(0f);
            foreach (var p in triangle) { writer.Write((float)p.X); writer.Write((float)p.Y); writer.Write((float)p.Z); }
            writer.Write((short)0);
        }
    }

    private static List<P3[]> Tetrahedron(double h)
    {
        P3 o = new(0, 0, 0), x = new(h, 0, 0), y = new(0, h, 0), z = new(0, 0, h);
        return [[o, y, x], [o, x, z], [x, y, z], [y, o, z]];
    }

    private static P3 Polar(double r, double a, double turn, double z) => new(r * Cos(a + turn), r * Sin(a + turn), z);

    /// <summary>Solido di rivoluzione; con <paramref name="wall"/> è cavo, con un fondo dello stesso spessore.</summary>
    private static List<P3[]> Lathe(Radius outer, double height, double? wall = null, int sides = 96, int steps = 40, double twist = 0)
    {
        var mesh = new List<P3[]>();
        P3[] Level(Radius r, double u) => [.. Enumerable.Range(0, sides).Select(i => 2 * PI * i / sides).Select(a => Polar(r(u, a), a, twist * u, height * u))];
        void Skin(List<P3[]> levels, bool inward)
        {
            foreach (var (a, b) in levels.Zip(levels.Skip(1)))
                for (var i = 0; i < sides; i++)
                {
                    var j = (i + 1) % sides;
                    P3[][] quad = [[a[i], a[j], b[j]], [a[i], b[j], b[i]]];
                    mesh.AddRange(inward ? quad.Select(t => new[] { t[2], t[1], t[0] }) : quad);
                }
        }
        void Cap(P3[] level, bool up)
        {
            var center = new P3(0, 0, level[0].Z);
            for (var i = 0; i < sides; i++) mesh.Add(up ? [center, level[i], level[(i + 1) % sides]] : [level[(i + 1) % sides], level[i], center]);
        }
        var outside = Enumerable.Range(0, steps + 1).Select(k => Level(outer, k / (double)steps)).ToList();
        Skin(outside, false);
        Cap(outside[0], false);
        if (wall is not { } thickness) { Cap(outside[^1], true); return mesh; }
        var bottom = thickness / height;
        var inside = Enumerable.Range(0, steps + 1).Select(k => Level((u, a) => outer(u, a) - thickness, bottom + (1 - bottom) * k / steps)).ToList();
        Skin(inside, true);
        Cap(inside[0], true);
        Skin([outside[^1], inside[^1]], false);
        return mesh;
    }

    private static List<P3[]> Ring(Radius outer, Radius inner, double height)
    {
        const int sides = 240;
        var mesh = new List<P3[]>();
        for (var i = 0; i < sides; i++)
        {
            double p = 2 * PI * i / sides, q = 2 * PI * (i + 1) / sides;
            P3 At(Radius r, double a, double z) => Polar(r(0, a), a, 0, z);
            P3 a = At(outer, p, 0), b = At(outer, q, 0), c = At(outer, q, height), d = At(outer, p, height), e = At(inner, p, 0), f = At(inner, q, 0), g = At(inner, q, height), h = At(inner, p, height);
            mesh.AddRange([[a, b, c], [a, c, d], [f, e, h], [f, h, g], [d, c, g], [d, g, h], [b, a, e], [b, e, f]]);
        }
        return mesh;
    }

    private static List<P3[]> Vase(double radius, double height, double bulge, int ribs, double twist, double rib = 3) =>
        Lathe((u, a) => radius * (1 + bulge * Sin(PI * u)) + rib * Cos(ribs * a), height, 2.5, 180, 60, twist);

    private static List<P3[]> Gear(double radius, int teeth) => Ring((_, a) => radius + (a * teeth / (2 * PI) % 1 < .5 ? 4 : -4), (_, _) => 7, 10);

    private static Radius Rectangle(double x, double y) => (_, a) => 1 / Max(Abs(Cos(a)) / x, Abs(Sin(a)) / y);

    private static Radius Polygon(double radius, int sides, double taper = 0) => (u, a) => radius * (1 + taper * u) * Cos(PI / sides) / Cos(a % (2 * PI / sides) - PI / sides);

    private static Radius Profile(params (double U, double R)[] points) => (u, _) =>
    {
        foreach (var (from, to) in points.Zip(points.Skip(1)))
            if (u <= to.U) return from.R + (to.R - from.R) * (u - from.U) / (to.U - from.U);
        return points[^1].R;
    };
}
