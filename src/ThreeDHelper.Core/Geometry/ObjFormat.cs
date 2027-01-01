using System.Globalization;
using System.Numerics;

namespace ThreeDHelper.Core.Geometry;

public static class ObjFormat
{
    public static Mesh Read(Stream stream, CancellationToken ct = default)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        var points = new List<Vector3>();
        var triangles = new List<Vector3>();
        var face = new List<Vector3>();
        var lines = 0;
        while (reader.ReadLine() is { } line)
        {
            if ((++lines & 0xFFFF) == 0) ct.ThrowIfCancellationRequested();
            var s = line.AsSpan().Trim();
            if (s.StartsWith("v ") || s.StartsWith("v\t"))
            {
                points.Add(StlFormat.ParseVector(s[2..]));
            }
            else if (s.StartsWith("f ") || s.StartsWith("f\t"))
            {
                face.Clear();
                foreach (var token in s[2..].ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                {
                    var slash = token.IndexOf('/');
                    if (!int.TryParse(slash < 0 ? token : token[..slash], CultureInfo.InvariantCulture, out var index))
                        throw new InvalidDataException("Faccia non valida nel file OBJ.");
                    // Gli indici negativi sono relativi all'ultimo vertice letto.
                    index = index < 0 ? points.Count + index : index - 1;
                    if (index < 0 || index >= points.Count)
                        throw new InvalidDataException("Il file OBJ fa riferimento a un vertice inesistente.");
                    face.Add(points[index]);
                }
                for (var i = 2; i < face.Count; i++)
                {
                    triangles.Add(face[0]);
                    triangles.Add(face[i - 1]);
                    triangles.Add(face[i]);
                }
            }
        }
        return new Mesh([.. triangles]);
    }
}
