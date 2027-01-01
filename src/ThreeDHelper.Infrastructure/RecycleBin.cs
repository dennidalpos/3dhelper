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

    public static void Send(string path)
    {
        var operation = new FileOperation { Function = Delete, From = Path.GetFullPath(path) + "\0\0", Flags = Flags };
        var result = SHFileOperationW(ref operation);
        if (result != 0 || operation.Aborted)
            throw new IOException($"Impossibile spostare nel Cestino: {path}", new Win32Exception(result));
    }
}
