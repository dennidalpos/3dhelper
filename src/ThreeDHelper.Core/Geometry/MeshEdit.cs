using System.Numerics;

namespace ThreeDHelper.Core.Geometry;

public enum UnitConversion { None, InchesToMillimeters, MillimetersToInches }

/// <summary>Modifiche di base. Ordine: unità, scala, rotazione X-Y-Z, centratura, appoggio sul piano.</summary>
public sealed record MeshEdit
{
    public float RotateX { get; init; }
    public float RotateY { get; init; }
    public float RotateZ { get; init; }
    public float ScalePercent { get; init; } = 100;
    public UnitConversion Units { get; init; }
    public bool Center { get; init; }
    public bool DropToBed { get; init; }

    /// <summary>Matrice equivalente alle modifiche, calcolata sui vertici reali.</summary>
    public Matrix4x4 ToMatrix(Mesh mesh)
    {
        if (!float.IsFinite(ScalePercent) || ScalePercent <= 0)
            throw new ArgumentException("La scala deve essere maggiore di zero.");
        var factor = ScalePercent / 100f * Units switch
        {
            UnitConversion.InchesToMillimeters => 25.4f,
            UnitConversion.MillimetersToInches => 1 / 25.4f,
            _ => 1f,
        };
        var m = Matrix4x4.CreateScale(factor)
            * Matrix4x4.CreateRotationX(Radians(RotateX))
            * Matrix4x4.CreateRotationY(Radians(RotateY))
            * Matrix4x4.CreateRotationZ(Radians(RotateZ));
        if (!Center && !DropToBed) return m;

        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var v in mesh.Vertices)
        {
            var p = Vector3.Transform(v, m);
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        return m * Matrix4x4.CreateTranslation(
            Center ? -(min.X + max.X) / 2 : 0,
            Center ? -(min.Y + max.Y) / 2 : 0,
            DropToBed ? -min.Z : 0);
    }

    public Mesh Apply(Mesh mesh)
    {
        var matrix = ToMatrix(mesh);
        return new Mesh(Array.ConvertAll(mesh.Vertices, v => Vector3.Transform(v, matrix)));
    }

    private static float Radians(float degrees) => degrees * MathF.PI / 180f;
}
