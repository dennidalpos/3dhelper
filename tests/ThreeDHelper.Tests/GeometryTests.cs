using System.IO.Compression;
using System.Numerics;
using System.Text;
using ThreeDHelper.Core.Geometry;

namespace ThreeDHelper.Tests;

public class GeometryTests
{
    private static Stream Text(string s) => new MemoryStream(Encoding.ASCII.GetBytes(s));

    [Fact]
    public void Binary_stl_round_trips()
    {
        var box = Shapes.Box(10, 20, 30);
        var mesh = StlFormat.Read(new MemoryStream(Shapes.BinaryStl(box)));
        Assert.Equal(box.Vertices, mesh.Vertices);
        Assert.Equal(new Vector3(10, 20, 30), mesh.Bounds.Size);
    }

    [Fact]
    public void Binary_stl_starting_with_solid_is_binary()
    {
        var bytes = Shapes.BinaryStl(Shapes.Box(1, 2, 3));
        "solid"u8.CopyTo(bytes);
        Assert.Equal(12, StlFormat.Read(new MemoryStream(bytes)).TriangleCount);
    }

    [Fact]
    public void Ascii_stl_is_read()
    {
        var mesh = StlFormat.Read(Text("solid a b\nfacet normal 0 0 1\nouter loop\nvertex 0 0 0\n  vertex 1.5e1 0 0\nvertex\t0 -2 0\nendloop\nendfacet\nendsolid"));
        Assert.Equal(1, mesh.TriangleCount);
        Assert.Equal(new Vector3(15, 2, 0), mesh.Bounds.Size);
    }

    [Fact]
    public void Corrupt_stl_is_rejected()
    {
        var bytes = Shapes.BinaryStl(Shapes.Box(1, 2, 3));
        Assert.Throws<InvalidDataException>(() => StlFormat.Read(new MemoryStream(bytes[..200])));
        Assert.Throws<InvalidDataException>(() => StlFormat.Read(new MemoryStream([])));
        Assert.Throws<InvalidDataException>(() => StlFormat.Read(Text("solid vuoto\nendsolid")));
        Assert.Throws<InvalidDataException>(() => StlFormat.Read(Text("solid a\nvertex 1 x 2")));
    }

    [Fact]
    public void Obj_supports_polygons_and_negative_indices()
    {
        var mesh = ObjFormat.Read(Text("v 0 0 0\nv 1 0 0\nv 1 1 0\nv 0 1 0\nf 1/1/1 2/2/2 3//3 4\nf -4 -3 -2\n"));
        Assert.Equal(3, mesh.TriangleCount);
        Assert.Throws<InvalidDataException>(() => ObjFormat.Read(Text("v 0 0 0\nf 1 2 3")));
    }

    [Fact]
    public void ThreeMf_applies_units_components_and_external_parts()
    {
        const string triangle = """<mesh><vertices><vertex x="0" y="0" z="0"/><vertex x="1" y="0" z="0"/><vertex x="0" y="1" z="0"/></vertices><triangles><triangle v1="0" v2="1" v3="2"/></triangles></mesh>""";
        const string ns = "xmlns=\"http://schemas.microsoft.com/3dmanufacturing/core/2015/02\" xmlns:p=\"http://schemas.microsoft.com/3dmanufacturing/production/2015/06\"";
        using var file = new MemoryStream();
        using (var zip = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "3D/3dmodel.model", $"""<model unit="inch" {ns}><resources><object id="2"><components><component p:path="/3D/Objects/a.model" objectid="1" transform="2 0 0 0 2 0 0 0 2 0 0 0"/></components></object></resources><build><item objectid="2" transform="1 0 0 0 1 0 0 0 1 5 0 0"/></build></model>""");
            Add(zip, "3D/Objects/a.model", $"""<model unit="inch" {ns}><resources><object id="1">{triangle}</object></resources></model>""");
        }
        file.Position = 0;
        var mesh = ThreeMfFormat.Read(file);
        Assert.Equal(1, mesh.TriangleCount);
        Assert.Equal(5 * 25.4f, mesh.Bounds.Min.X, 2);
        Assert.Equal(2 * 25.4f, mesh.Bounds.Size.X, 2);

        static void Add(ZipArchive zip, string name, string text)
        {
            using var writer = new StreamWriter(zip.CreateEntry(name).Open());
            writer.Write(text);
        }
    }

    [Fact]
    public void Edit_scales_rotates_centers_and_drops()
    {
        var box = Shapes.Box(10, 20, 30);
        var result = new MeshEdit { ScalePercent = 200, RotateX = 90, Center = true, DropToBed = true }.Apply(box).Bounds;
        Near(new Vector3(20, 60, 40), result.Size);
        Near(new Vector3(-10, -30, 0), result.Min);
        Near(new Vector3(254, 508, 762), new MeshEdit { Units = UnitConversion.InchesToMillimeters }.Apply(box).Bounds.Size);
        Assert.Throws<ArgumentException>(() => new MeshEdit { ScalePercent = 0 }.Apply(box));
        Assert.Equal(new Vector3(10, 20, 30), box.Bounds.Size);

        static void Near(Vector3 expected, Vector3 actual) => Assert.True((expected - actual).Length() < 0.01f, $"{expected} != {actual}");
    }

    [Theory]
    [InlineData(PreviewView.Front, 10f / 30)]
    [InlineData(PreviewView.Side, 20f / 30)]
    [InlineData(PreviewView.Top, 10f / 20)]
    public void Renderer_draws_the_expected_proportions(PreviewView view, float ratio)
    {
        const int size = 100;
        var pixels = PreviewRenderer.Render(Shapes.Box(10, 20, 30), view, size);
        var covered = Enumerable.Range(0, size * size).Where(i => pixels[i * 4 + 3] > 127).ToList();
        var width = covered.Max(i => i % size) - covered.Min(i => i % size) + 1;
        var height = covered.Max(i => i / size) - covered.Min(i => i / size) + 1;
        Assert.InRange(height, 90, 94);
        Assert.InRange((float)width / height, ratio - 0.03f, ratio + 0.03f);
        Assert.Equal(width * height, covered.Count);
    }

    [Fact]
    public void Renderer_shows_the_nearest_face()
    {
        // Due quadrati alla stessa posizione vista dall'alto: quello più alto è inclinato, quindi più scuro.
        var flat = new[] { new Vector3(0, 0, 0), new(10, 0, 0), new(0, 10, 0) };
        var tilted = new[] { new Vector3(0, 0, 5), new(10, 0, 25), new(0, 10, 5) };
        var both = PreviewRenderer.Render(new Mesh([.. tilted, .. flat]), PreviewView.Top, 50);
        var reversed = PreviewRenderer.Render(new Mesh([.. flat, .. tilted]), PreviewView.Top, 50);
        Assert.Equal(both, reversed);
    }
}
