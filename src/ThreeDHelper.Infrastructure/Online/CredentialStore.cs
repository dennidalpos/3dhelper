using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace ThreeDHelper.Infrastructure.Online;

public interface ITokenStore
{
    string? Read();
    void Save(string token);
    void Delete();
}

/// <summary>Conserva il token in Gestione credenziali di Windows, legato all'utente corrente.</summary>
public sealed class CredentialStore(string target = "3dhelper/thingiverse") : ITokenStore
{
    private const int Generic = 1;
    private const int LocalMachine = 2;
    private const int NotFound = 1168;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public int Flags;
        public int Type;
        public string TargetName;
        public string? Comment;
        public long LastWritten;
        public int BlobSize;
        public IntPtr Blob;
        public int Persist;
        public int AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string? UserName;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWriteW(ref Credential credential, int flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredReadW(string target, int type, int flags, out IntPtr credential);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDeleteW(string target, int type, int flags);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr credential);

    public string? Read()
    {
        if (!CredReadW(target, Generic, 0, out var pointer)) return null;
        try
        {
            var credential = Marshal.PtrToStructure<Credential>(pointer);
            return credential.BlobSize == 0 ? null : Marshal.PtrToStringUni(credential.Blob, credential.BlobSize / 2);
        }
        finally
        {
            CredFree(pointer);
        }
    }

    public void Save(string token)
    {
        var blob = Encoding.Unicode.GetBytes(token);
        var handle = GCHandle.Alloc(blob, GCHandleType.Pinned);
        try
        {
            var credential = new Credential { Type = Generic, TargetName = target, BlobSize = blob.Length, Blob = handle.AddrOfPinnedObject(), Persist = LocalMachine, UserName = "3dhelper" };
            if (!CredWriteW(ref credential, 0)) throw new Win32Exception();
        }
        finally
        {
            handle.Free();
            CryptographicClear(blob);
        }
    }

    public void Delete()
    {
        if (!CredDeleteW(target, Generic, 0) && Marshal.GetLastWin32Error() is var error and not NotFound) throw new Win32Exception(error);
    }

    private static void CryptographicClear(byte[] data) => System.Security.Cryptography.CryptographicOperations.ZeroMemory(data);
}
