using System.ComponentModel;
using System.Runtime.InteropServices;

namespace ThreeDHelper.Infrastructure;

public static class RecycleBin
{
    private const uint Delete = 3;
    private const ushort Flags = 0x0040 | 0x0010 | 0x0004 | 0x0400 | 0x4000; // ALLOWUNDO, NOCONFIRMATION, SILENT, NOERRORUI, WANTNUKEWARNING

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileOperation
    {
        public IntPtr Window;
        public uint Function;
        public string From;
        public string? To;
        public ushort Flags;
        [MarshalAs(UnmanagedType.Bool)] public bool Aborted;
        public IntPtr NameMappings;
        public string? ProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperationW(ref FileOperation operation);

    /// <summary>Vero sui dischi interni. Chiavette e cartelle di rete di solito non hanno il Cestino: lì Windows elimina per sempre.</summary>
    public static bool IsAvailableFor(string path) =>
        Path.GetPathRoot(Path.GetFullPath(path)) is { Length: 3 } drive && new DriveInfo(drive).DriveType == DriveType.Fixed;

    /// <summary>Cerca nel Cestino l'elemento eliminato più di recente da questo percorso. Nullo se non c'è più.</summary>
    public static string? Find(string original)
    {
        original = Path.GetFullPath(original).TrimEnd('\\');
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
        if (Path.GetPathRoot(original) is not { Length: 3 } drive || identity.User is not { } user) return null;
        var bin = Path.Combine(drive, "$Recycle.Bin", user.Value);
        if (!Directory.Exists(bin)) return null;
        (long When, string Path)? best = null;
        // Ogni elemento ha un file $I con percorso e data e un $R con il contenuto.
        foreach (var info in new DirectoryInfo(bin).EnumerateFiles("$I*", new EnumerationOptions { AttributesToSkip = 0 }))
            try
            {
                using var reader = new BinaryReader(new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), System.Text.Encoding.Unicode);
                var version = reader.ReadInt64();
                reader.ReadInt64();
                var when = reader.ReadInt64();
                // La versione 2 (Windows 10 e successivi) scrive la lunghezza del percorso, la 1 ha un campo fisso.
                var length = version == 2 ? reader.ReadInt32() : 260;
                if (version is not (1 or 2) || length is < 1 or > 33_000) continue;
                var path = new string(reader.ReadChars(length));
                if (path.IndexOf('\0') is >= 0 and var end) path = path[..end];
                var content = Path.Combine(bin, "$R" + info.Name[2..]);
                if (path.TrimEnd('\\').Equals(original, StringComparison.OrdinalIgnoreCase) && Path.Exists(content) && (best is null || when > best.Value.When)) best = (when, content);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* voce rovinata o di un'altra operazione in corso */ }
        return best?.Path;
    }

    /// <summary>Riporta al suo posto una cartella trovata con <see cref="Find"/>.</summary>
    public static void Restore(string recycled, string original)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(original)!);
        Directory.Move(recycled, original);
        try { File.Delete(Path.Combine(Path.GetDirectoryName(recycled)!, "$I" + Path.GetFileName(recycled)[2..])); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* resta una voce vuota nel Cestino */ }
    }

    public static void Send(string path)
    {
        var operation = new FileOperation { Function = Delete, From = Path.GetFullPath(path) + "\0\0", Flags = Flags };
        var result = SHFileOperationW(ref operation);
        if (result != 0 || operation.Aborted)
            throw new IOException($"Impossibile spostare nel Cestino: {path}", new Win32Exception(result));
    }
}
