using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace ThreeDHelper.Core.Geometry;

public static class StlFormat
{
    private const int HeaderSize = 84;
    private const int RecordSize = 50;
    private const int RecordsPerChunk = 20_000;

    /// <summary>Legge un STL binario o ASCII. Lo stream deve permettere il riposizionamento.</summary>
    public static Mesh Read(Stream stream, CancellationToken ct = default)
    {
        var length = stream.Length;
        var header = new byte[HeaderSize];
        var read = stream.ReadAtLeast(header, HeaderSize, throwOnEndOfStream: false);
        var startsWithSolid = read >= 5 && Encoding.ASCII.GetString(header, 0, 5).Equals("solid", StringComparison.OrdinalIgnoreCase);

        if (read == HeaderSize)
        {
            long count = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(80));
            var expected = HeaderSize + count * RecordSize;
            // Molti STL binari iniziano comunque con "solid": decide la lunghezza esatta.
            if (length == expected || (!startsWithSolid && length > expected && count > 0))
                return ReadBinary(stream, count, ct);
        }

        if (!startsWithSolid)
            throw new InvalidDataException("File STL non valido o incompleto.");
        stream.Position = 0;
        return ReadAscii(stream, ct);
    }

    private static Mesh ReadBinary(Stream stream, long count, CancellationToken ct)
    {
        if (count * 3 > Array.MaxLength)
            throw new InvalidDataException("Il file STL contiene troppi triangoli.");
        var vertices = new Vector3[count * 3];
        var buffer = new byte[RecordSize * RecordsPerChunk];
        var used = 0;
        for (long done = 0; done < count;)
        {
            ct.ThrowIfCancellationRequested();
            var n = (int)Math.Min(RecordsPerChunk, count - done);
            stream.ReadExactly(buffer, 0, n * RecordSize);
            for (var i = 0; i < n; i++)
            {
                // Record: normale (12 byte), tre vertici (36), attributi (2). La normale si ricalcola.
                var t = MemoryMarshal.Cast<byte, Vector3>(buffer.AsSpan(i * RecordSize + 12, 36));
                if (!Mesh.IsFinite(t[0]) || !Mesh.IsFinite(t[1]) || !Mesh.IsFinite(t[2])) continue;
                t.CopyTo(vertices.AsSpan(used));
                used += 3;
            }
            done += n;
        }
        if (used != vertices.Length) Array.Resize(ref vertices, used);
        return new Mesh(vertices);
    }

    private static Mesh ReadAscii(Stream stream, CancellationToken ct)
    {
        using var reader = new StreamReader(stream, Encoding.ASCII, false, 1 << 16, leaveOpen: true);
        var vertices = new List<Vector3>();
        var lines = 0;
        while (reader.ReadLine() is { } line)
        {
            if ((++lines & 0xFFFF) == 0) ct.ThrowIfCancellationRequested();
            var s = line.AsSpan().Trim();
            if (!s.StartsWith("vertex", StringComparison.OrdinalIgnoreCase)) continue;
            vertices.Add(ParseVector(s[6..]));
        }
        return new Mesh([.. vertices]);
    }

    internal static Vector3 ParseVector(ReadOnlySpan<char> s)
    {
        Span<float> v = stackalloc float[3];
        for (var i = 0; i < 3; i++)
        {
            s = s.TrimStart();
            var end = s.IndexOfAny(' ', '\t');
            var token = end < 0 ? s : s[..end];
            if (!float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) || !float.IsFinite(v[i]))
                throw new InvalidDataException("Coordinata non valida nel modello.");
            s = end < 0 ? default : s[end..];
        }
        return new Vector3(v[0], v[1], v[2]);
    }

    public static void WriteBinary(Mesh mesh, Stream stream)
    {
        var header = new byte[HeaderSize];
        Encoding.ASCII.GetBytes("3dhelper binary STL").CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(80), (uint)mesh.TriangleCount);
        stream.Write(header);
        var buffer = new byte[RecordSize * RecordsPerChunk];
        var v = mesh.Vertices;
        for (var start = 0; start < v.Length;)
        {
            var n = Math.Min(RecordsPerChunk, (v.Length - start) / 3);
            for (var i = 0; i < n; i++, start += 3)
            {
                var normal = Vector3.Cross(v[start + 1] - v[start], v[start + 2] - v[start]);
                normal = normal.LengthSquared() > 0 ? Vector3.Normalize(normal) : Vector3.Zero;
                var target = MemoryMarshal.Cast<byte, Vector3>(buffer.AsSpan(i * RecordSize, 48));
                target[0] = normal;
                v.AsSpan(start, 3).CopyTo(target[1..]);
            }
            stream.Write(buffer, 0, n * RecordSize);
        }
    }
}
