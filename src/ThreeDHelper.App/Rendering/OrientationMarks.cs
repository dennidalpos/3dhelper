using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ThreeDHelper.Ui.Rendering;

/// <summary>Cubo di orientamento e assi.</summary>
internal static class OrientationMarks
{
    private const float Half = 0.48f;
    private const int Tile = 192;

    // Normale, destra e alto di ogni faccia vista da fuori, con il nome e il colore.
    private static readonly (Vector3 N, Vector3 R, Vector3 U, string Name, Color Color)[] Faces =
    [
        (-Vector3.UnitY, Vector3.UnitX, Vector3.UnitZ, "Fronte", Color.FromRgb(0x3F, 0x8F, 0x5B)),
        (Vector3.UnitY, -Vector3.UnitX, Vector3.UnitZ, "Retro", Color.FromRgb(0x3F, 0x8F, 0x5B)),
        (Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, "Destra", Color.FromRgb(0xB8, 0x4A, 0x4A)),
        (-Vector3.UnitX, -Vector3.UnitY, Vector3.UnitZ, "Sinistra", Color.FromRgb(0xB8, 0x4A, 0x4A)),
        (Vector3.UnitZ, Vector3.UnitX, Vector3.UnitY, "Sopra", Color.FromRgb(0x3E, 0x6F, 0xB5)),
        (-Vector3.UnitZ, Vector3.UnitX, -Vector3.UnitY, "Sotto", Color.FromRgb(0x3E, 0x6F, 0xB5)),
    ];

    public static OverlayVertex[] Cube()
    {
        var result = new List<OverlayVertex>();
        for (var i = 0; i < Faces.Length; i++)
        {
            var (n, r, u, _, _) = Faces[i];
            OverlayVertex At(int x, int y) => new((n + r * x + u * y) * Half, n, Vector3.One, new((i + (x + 1) / 2f) / Faces.Length, (1 - y) / 2f));
            result.AddRange([At(-1, -1), At(1, -1), At(1, 1), At(-1, -1), At(1, 1), At(-1, 1)]);
        }
        return [.. result];
    }

    public static (byte[] Pixels, int Width, int Height) Labels()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
            for (var i = 0; i < Faces.Length; i++)
            {
                dc.DrawRectangle(new SolidColorBrush(Faces[i].Color), null, new Rect(i * Tile, 0, Tile, Tile));
                dc.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromRgb(0xD8, 0xDC, 0xE2)), 6), new Rect(i * Tile + 3, 3, Tile - 6, Tile - 6));
                var text = new FormattedText(Faces[i].Name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 42, Brushes.White, 1);
                dc.DrawText(text, new Point(i * Tile + (Tile - text.Width) / 2, (Tile - text.Height) / 2));
            }
        var bitmap = new RenderTargetBitmap(Tile * Faces.Length, Tile, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        return (pixels, bitmap.PixelWidth, bitmap.PixelHeight);
    }

    public static OverlayVertex[] Axes()
    {
        var result = new List<OverlayVertex>();
        foreach (var (a, c) in new[] { (Vector3.UnitX, new Vector3(0.9f, 0.3f, 0.3f)), (Vector3.UnitY, new Vector3(0.35f, 0.8f, 0.4f)), (Vector3.UnitZ, new Vector3(0.35f, 0.55f, 1)) })
        {
            var s = a == Vector3.UnitZ ? Vector3.UnitX : Vector3.UnitZ;
            var t = Vector3.Cross(a, s);
            const int sides = 16;
            for (var i = 0; i < sides; i++)
            {
                Vector3 Ring(int k) => MathF.Cos(MathF.Tau * k / sides) * s + MathF.Sin(MathF.Tau * k / sides) * t;
                var (p, q) = (Ring(i), Ring(i + 1));
                OverlayVertex V(Vector3 position, Vector3 normal) => new(position, Vector3.Normalize(normal), c, new(-1, 0));
                var (b0, b1, e0, e1) = (p * 0.025f, q * 0.025f, p * 0.025f + a * 0.55f, q * 0.025f + a * 0.55f);
                result.AddRange([V(b0, p), V(b1, q), V(e1, q), V(b0, p), V(e1, q), V(e0, p)]);
                result.AddRange([V(p * 0.07f + a * 0.5f, p + a * 0.4f), V(q * 0.07f + a * 0.5f, q + a * 0.4f), V(a * 0.72f, p + q + a * 0.8f)]);
            }
        }
        return [.. result];
    }

    /// <summary>Normale della faccia del cubo colpita dal raggio, o null.</summary>
    public static Vector3? Hit(Vector3 start, Vector3 direction)
    {
        Vector3? hit = null;
        var nearest = float.MaxValue;
        foreach (var (n, r, u, _, _) in Faces)
        {
            var facing = Vector3.Dot(n, direction);
            if (facing >= -1e-5f) continue;
            var distance = (Half - Vector3.Dot(n, start)) / facing;
            var p = start + direction * distance;
            if (distance < nearest && Math.Abs(Vector3.Dot(p, r)) <= Half && Math.Abs(Vector3.Dot(p, u)) <= Half) (hit, nearest) = (n, distance);
        }
        return hit;
    }
}
