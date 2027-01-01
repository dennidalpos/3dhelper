using System.Numerics;
using System.Security.Cryptography;
using ThreeDHelper.Core.Geometry;
using ThreeDHelper.Infrastructure;

namespace ThreeDHelper.Tests;

public sealed class TempFolder : IDisposable
{
    public TempFolder() => Directory.CreateDirectory(Root);

    public string Root { get; } = Path.Combine(Path.GetTempPath(), "3dhelper-tests", Guid.NewGuid().ToString("N"));
    public string Library => Directory.CreateDirectory(Path.Combine(Root, "library")).FullName;
    /// <summary>Seconda cartella della libreria, per le prove con più cartelle.</summary>
    public string Library2 => Directory.CreateDirectory(Path.Combine(Root, "library2")).FullName;
    public AppPaths Paths => new(Path.Combine(Root, "data"));

    public string AddModel(string relative) => AddModelIn(Library, relative);
    public string AddText(string relative, string text = "x") => AddTextIn(Library, relative, text);
    public string AddModelIn(string folder, string relative) => AddFile(folder, relative, Shapes.BinaryStl(Shapes.Box(10, 20, 30)));
    public string AddTextIn(string folder, string relative, string text = "x") => AddFile(folder, relative, System.Text.Encoding.UTF8.GetBytes(text));

    private string AddFile(string folder, string relative, byte[] content)
    {
        var path = Path.Combine(folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    public void Dispose() => Directory.Delete(Root, recursive: true);

    /// <summary>Cartelle e file con data e hash: due stati uguali producono la stessa lista.</summary>
    public static string[] Snapshot(string root)
    {
        var directories = Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).Select(d => "D " + Path.GetRelativePath(root, d));
        var files = new DirectoryInfo(root).EnumerateFiles("*", SearchOption.AllDirectories).AsParallel().WithDegreeOfParallelism(4).Select(f =>
        {
            using var stream = f.OpenRead();
            return $"F {Path.GetRelativePath(root, f.FullName)} {f.Length} {f.LastWriteTimeUtc.Ticks} {Convert.ToHexString(SHA256.HashData(stream))}";
        });
        return [.. directories.Concat(files).Order(StringComparer.Ordinal)];
    }
}

public static class Shapes
{
    /// <summary>Parallelepipedo da (0,0,0) a (x,y,z).</summary>
    public static Mesh Box(float x, float y, float z)
    {
        Vector3 P(int i) => new((i & 1) * x, (i >> 1 & 1) * y, (i >> 2 & 1) * z);
        int[] i = [0, 2, 1, 1, 2, 3, 4, 5, 6, 5, 7, 6, 0, 1, 4, 1, 5, 4, 2, 6, 3, 3, 6, 7, 0, 4, 2, 2, 4, 6, 1, 3, 5, 3, 7, 5];
        return new Mesh([.. i.Select(P)]);
    }

    public static byte[] BinaryStl(Mesh mesh)
    {
        using var stream = new MemoryStream();
        StlFormat.WriteBinary(mesh, stream);
        return stream.ToArray();
    }
}
