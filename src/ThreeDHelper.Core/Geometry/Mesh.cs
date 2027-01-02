using System.Numerics;

namespace ThreeDHelper.Core.Geometry;

public readonly record struct Bounds(Vector3 Min, Vector3 Max)
{
    public Vector3 Size => Max - Min;
    public Vector3 Center => (Min + Max) * 0.5f;
}

/// <summary>Insieme di triangoli, tre vertici consecutivi ciascuno. Coordinate in mm, asse Z verso l'alto.</summary>
public sealed class Mesh
{
    public Mesh(Vector3[] vertices)
    {
        if (vertices.Length == 0 || vertices.Length % 3 != 0)
            throw new InvalidDataException("Il modello non contiene triangoli validi.");
        Vertices = vertices;
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var v in vertices)
        {
            min = Vector3.Min(min, v);
            max = Vector3.Max(max, v);
        }
        Bounds = new Bounds(min, max);
        if (!IsFinite(Bounds.Size)) throw new InvalidDataException("Il modello contiene coordinate non valide.");
    }

    public Vector3[] Vertices { get; }
    public int TriangleCount => Vertices.Length / 3;
    public Bounds Bounds { get; }

    internal static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
