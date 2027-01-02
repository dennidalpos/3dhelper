using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Xml;

namespace ThreeDHelper.Core.Geometry;

public static class ThreeMfFormat
{
    private const long MaxModelBytes = 2L << 30;
    private const int MaxDepth = 16;
    /// <summary>Quanti ne può contenere un STL da 1 GB, il file più grande di cui si crea l'anteprima.</summary>
    public const int MaxTriangles = 20_000_000;

    private sealed class ObjectData
    {
        public List<Vector3> Points { get; } = [];
        public List<(int A, int B, int C)> Triangles { get; } = [];
        public List<Reference> Components { get; } = [];
    }

    private readonly record struct Reference(string? Path, string Id, Matrix4x4 Transform);

    private sealed class Part
    {
        public Dictionary<string, ObjectData> Objects { get; } = [];
        public List<Reference> Items { get; } = [];
        public float Unit { get; set; } = 1f;
    }

    public static Mesh Read(Stream stream, CancellationToken ct = default)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        var main = zip.Entries.FirstOrDefault(e => Normalize(e.FullName).Equals("3D/3dmodel.model", StringComparison.OrdinalIgnoreCase))
            ?? zip.Entries.FirstOrDefault(e => e.FullName.EndsWith(".model", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("Il file 3MF non contiene un modello.");

        var parts = new Dictionary<string, Part>(StringComparer.OrdinalIgnoreCase);
        var mainPath = Normalize(main.FullName);
        var root = Load(mainPath);
        var scale = Matrix4x4.CreateScale(root.Unit);
        var items = root.Items.Count > 0 ? root.Items : [.. root.Objects.Keys.Select(id => new Reference(null, id, Matrix4x4.Identity))];
        // I componenti si moltiplicano a ogni livello: si conta prima di riservare la memoria.
        var counts = new Dictionary<(string, string), long>();
        var total = 0L;
        foreach (var item in items) total = Add(total, Count(mainPath, item, 0));
        var result = new List<Vector3>((int)total * 3);
        foreach (var item in items) Append(mainPath, item, scale, 0);
        return new Mesh([.. result]);

        Part Load(string path)
        {
            if (parts.TryGetValue(path, out var part)) return part;
            var entry = zip.Entries.FirstOrDefault(e => Normalize(e.FullName).Equals(path, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException($"Parte mancante nel file 3MF: {path}");
            if (entry.Length > MaxModelBytes) throw new InvalidDataException("Il modello 3MF è troppo grande.");
            using var s = entry.Open();
            return parts[path] = Parse(s, ct);
        }

        static long Add(long a, long b) => a + b <= MaxTriangles ? a + b : throw new InvalidDataException($"Il modello 3MF supera {MaxTriangles / 1_000_000} milioni di triangoli.");

        (string Path, ObjectData Data) Find(string path, Reference reference, int depth)
        {
            ct.ThrowIfCancellationRequested();
            if (depth > MaxDepth) throw new InvalidDataException("Componenti 3MF annidati in modo non valido.");
            var target = reference.Path is null ? path : Normalize(reference.Path);
            return Load(target).Objects.TryGetValue(reference.Id, out var data) ? (target, data) : throw new InvalidDataException("Il file 3MF fa riferimento a un oggetto inesistente.");
        }

        long Count(string path, Reference reference, int depth)
        {
            var (target, data) = Find(path, reference, depth);
            var key = (target.ToUpperInvariant(), reference.Id);
            if (counts.TryGetValue(key, out var known)) return known;
            long count = data.Triangles.Count;
            foreach (var component in data.Components) count = Add(count, Count(target, component, depth + 1));
            return counts[key] = count;
        }

        void Append(string path, Reference reference, Matrix4x4 parent, int depth)
        {
            var (target, data) = Find(path, reference, depth);
            // Un oggetto vuoto può comunque ripetersi miliardi di volte.
            if (counts[(target.ToUpperInvariant(), reference.Id)] == 0) return;
            var matrix = reference.Transform * parent;
            foreach (var (a, b, c) in data.Triangles)
            {
                if ((uint)a >= data.Points.Count || (uint)b >= data.Points.Count || (uint)c >= data.Points.Count)
                    throw new InvalidDataException("Triangolo non valido nel file 3MF.");
                result.Add(Vector3.Transform(data.Points[a], matrix));
                result.Add(Vector3.Transform(data.Points[b], matrix));
                result.Add(Vector3.Transform(data.Points[c], matrix));
            }
            foreach (var component in data.Components) Append(target, component, matrix, depth + 1);
        }
    }

    private static Part Parse(Stream stream, CancellationToken ct)
    {
        var part = new Part();
        ObjectData? current = null;
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreWhitespace = true, IgnoreComments = true };
        using var xml = XmlReader.Create(stream, settings);
        var nodes = 0;
        try
        {
            while (xml.Read())
            {
                if ((++nodes & 0xFFFF) == 0) ct.ThrowIfCancellationRequested();
                if (xml.NodeType != XmlNodeType.Element) continue;
                switch (xml.LocalName)
                {
                    case "model":
                        part.Unit = xml.GetAttribute("unit") switch
                        {
                            "micron" => 0.001f,
                            "centimeter" => 10f,
                            "inch" => 25.4f,
                            "foot" => 304.8f,
                            "meter" => 1000f,
                            _ => 1f,
                        };
                        break;
                    case "object":
                        part.Objects[xml.GetAttribute("id") ?? ""] = current = new ObjectData();
                        break;
                    case "vertex":
                        current?.Points.Add(new Vector3(Number("x"), Number("y"), Number("z")));
                        break;
                    case "triangle":
                        current?.Triangles.Add((Index("v1"), Index("v2"), Index("v3")));
                        break;
                    case "component":
                        current?.Components.Add(ReadReference());
                        break;
                    case "item":
                        part.Items.Add(ReadReference());
                        break;
                }
            }
        }
        catch (Exception e) when (e is XmlException or FormatException or OverflowException or ArgumentNullException)
        {
            throw new InvalidDataException("Contenuto 3MF non valido.", e);
        }
        return part;

        float Number(string name) => Finite(float.Parse(xml.GetAttribute(name)!, NumberStyles.Float, CultureInfo.InvariantCulture));
        int Index(string name) => int.Parse(xml.GetAttribute(name)!, CultureInfo.InvariantCulture);

        Reference ReadReference()
        {
            string? path = null;
            var id = xml.GetAttribute("objectid") ?? "";
            var transform = ParseTransform(xml.GetAttribute("transform"));
            while (xml.MoveToNextAttribute())
                if (xml.LocalName == "path") path = xml.Value;
            xml.MoveToElement();
            return new Reference(path, id, transform);
        }
    }

    private static Matrix4x4 ParseTransform(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return Matrix4x4.Identity;
        var m = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => Finite(float.Parse(x, NumberStyles.Float, CultureInfo.InvariantCulture))).ToArray();
        if (m.Length != 12) throw new InvalidDataException("Trasformazione 3MF non valida.");
        return new Matrix4x4(m[0], m[1], m[2], 0, m[3], m[4], m[5], 0, m[6], m[7], m[8], 0, m[9], m[10], m[11], 1);
    }

    private static float Finite(float value) => float.IsFinite(value) ? value : throw new InvalidDataException("Coordinata non valida nel modello.");

    private static string Normalize(string path) => path.Replace('\\', '/').TrimStart('/');
}
