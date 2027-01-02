using System.Numerics;

namespace ThreeDHelper.Core.Geometry;

public enum PreviewView { Isometric, Front, Side, Top }

/// <summary>Renderer su CPU: z-buffer, ombreggiatura piatta, sfondo trasparente.</summary>
public static class PreviewRenderer
{
    /// <summary>Da aumentare quando cambia l'aspetto delle immagini, così la cache si rinnova.</summary>
    public const int Version = 2;

    private const int Supersample = 2;
    private static readonly Vector3 BaseColor = new(92, 160, 222);

    /// <summary>Restituisce pixel RGBA, dall'alto verso il basso.</summary>
    public static byte[] Render(Mesh mesh, PreviewView view, int size, CancellationToken ct = default)
    {
        var (right, up, toViewer) = Camera(view);
        var n = size * Supersample;
        var depth = new float[n * n];
        Array.Fill(depth, float.NegativeInfinity);
        var shade = new float[n * n];

        // Inquadra la sagoma reale, non il parallelepipedo che la contiene.
        var v = mesh.Vertices;
        var low = new Vector2(float.MaxValue);
        var high = new Vector2(float.MinValue);
        foreach (var p in v)
        {
            var q = new Vector2(Vector3.Dot(p, right), Vector3.Dot(p, up));
            low = Vector2.Min(low, q);
            high = Vector2.Max(high, q);
        }
        var middle = (low + high) / 2;
        var scale = n * 0.92f / MathF.Max(1e-6f, MathF.Max(high.X - low.X, high.Y - low.Y));
        var light = Vector3.Normalize(toViewer + up * 0.7f - right * 0.45f);
        var mid = n / 2f;

        for (var i = 0; i < v.Length; i += 3)
        {
            if (i % 300_000 == 0) ct.ThrowIfCancellationRequested();
            var normal = Vector3.Cross(v[i + 1] - v[i], v[i + 2] - v[i]);
            var lengthSquared = normal.LengthSquared();
            if (lengthSquared == 0) continue;
            normal /= MathF.Sqrt(lengthSquared);
            // I file scaricati hanno spesso normali invertite: si illumina sempre il lato visibile.
            if (Vector3.Dot(normal, toViewer) < 0) normal = -normal;
            var s = 0.28f + 0.72f * MathF.Max(0, Vector3.Dot(normal, light));
            FillTriangle(Project(v[i]), Project(v[i + 1]), Project(v[i + 2]), s);
        }
        return Downsample(depth, shade, n, size);

        Vector3 Project(Vector3 p) =>
            new(mid + (Vector3.Dot(p, right) - middle.X) * scale, mid - (Vector3.Dot(p, up) - middle.Y) * scale, Vector3.Dot(p, toViewer));

        void FillTriangle(Vector3 a, Vector3 b, Vector3 d, float s)
        {
            var area = (b.X - a.X) * (d.Y - a.Y) - (b.Y - a.Y) * (d.X - a.X);
            if (MathF.Abs(area) < 1e-9f) return;
            var x0 = Math.Max(0, (int)MathF.Ceiling(MathF.Min(a.X, MathF.Min(b.X, d.X)) - 0.5f));
            var x1 = Math.Min(n - 1, (int)MathF.Floor(MathF.Max(a.X, MathF.Max(b.X, d.X)) - 0.5f));
            var y0 = Math.Max(0, (int)MathF.Ceiling(MathF.Min(a.Y, MathF.Min(b.Y, d.Y)) - 0.5f));
            var y1 = Math.Min(n - 1, (int)MathF.Floor(MathF.Max(a.Y, MathF.Max(b.Y, d.Y)) - 0.5f));
            var inv = 1 / area;
            for (var y = y0; y <= y1; y++)
            {
                var py = y + 0.5f;
                for (var x = x0; x <= x1; x++)
                {
                    var px = x + 0.5f;
                    var w1 = ((px - a.X) * (d.Y - a.Y) - (py - a.Y) * (d.X - a.X)) * inv;
                    var w2 = ((b.X - a.X) * (py - a.Y) - (b.Y - a.Y) * (px - a.X)) * inv;
                    if (w1 < 0 || w2 < 0 || w1 + w2 > 1) continue;
                    var z = a.Z + w1 * (b.Z - a.Z) + w2 * (d.Z - a.Z);
                    var index = y * n + x;
                    if (z <= depth[index]) continue;
                    depth[index] = z;
                    shade[index] = s;
                }
            }
        }
    }

    private static byte[] Downsample(float[] depth, float[] shade, int n, int size)
    {
        var pixels = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                float sum = 0;
                var covered = 0;
                for (var j = 0; j < Supersample; j++)
                    for (var i = 0; i < Supersample; i++)
                    {
                        var index = (y * Supersample + j) * n + x * Supersample + i;
                        if (float.IsNegativeInfinity(depth[index])) continue;
                        sum += shade[index];
                        covered++;
                    }
                if (covered == 0) continue;
                var color = BaseColor * (sum / covered);
                var o = (y * size + x) * 4;
                pixels[o] = (byte)color.X;
                pixels[o + 1] = (byte)color.Y;
                pixels[o + 2] = (byte)color.Z;
                pixels[o + 3] = (byte)(255 * covered / (Supersample * Supersample));
            }
        return pixels;
    }

    private static (Vector3 Right, Vector3 Up, Vector3 ToViewer) Camera(PreviewView view)
    {
        switch (view)
        {
            case PreviewView.Front: return (Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitY);
            case PreviewView.Side: return (Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX);
            case PreviewView.Top: return (Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ);
            default:
                var toViewer = Vector3.Normalize(new Vector3(1, -1, 0.8f));
                var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitZ, toViewer));
                return (right, Vector3.Cross(toViewer, right), toViewer);
        }
    }
}
