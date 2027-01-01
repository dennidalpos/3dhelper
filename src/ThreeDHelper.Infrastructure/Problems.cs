namespace ThreeDHelper.Infrastructure;

/// <summary>Testo degli errori di sistema più comuni, che .NET descrive solo in inglese.</summary>
public static class Problems
{
    public static string Describe(Exception e) => e.HResult switch
    {
        // ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION
        unchecked((int)0x80070020) or unchecked((int)0x80070021) => "Un file è aperto in un altro programma. Chiudilo e riprova.",
        // ERROR_HANDLE_DISK_FULL, ERROR_DISK_FULL
        unchecked((int)0x80070027) or unchecked((int)0x80070070) => "Lo spazio su disco è esaurito.",
        _ when e is UnauthorizedAccessException => "Accesso negato a un file o a una cartella.",
        _ => e.Message,
    };
}
