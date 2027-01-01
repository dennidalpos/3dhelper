namespace ThreeDHelper.Core.Geometry;

public static class MeshLoader
{
    public static Mesh Load(string path, CancellationToken ct = default)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16, FileOptions.SequentialScan);
        try
        {
            return Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".stl" => StlFormat.Read(stream, ct),
                ".obj" => ObjFormat.Read(stream, ct),
                ".3mf" => ThreeMfFormat.Read(stream, ct),
                var e => throw new NotSupportedException($"Formato senza anteprima: {e}"),
            };
        }
        catch (EndOfStreamException e)
        {
            throw new InvalidDataException("Il file è incompleto.", e);
        }
    }
}
