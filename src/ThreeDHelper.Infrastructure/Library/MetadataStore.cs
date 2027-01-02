using System.Text.Json;
using ThreeDHelper.Core.Library;

namespace ThreeDHelper.Infrastructure.Library;

public static class MetadataStore
{
    public static string PathFor(string projectDirectory) => Path.Combine(projectDirectory, FileKinds.MetadataFolder, "project.json");

    private const int Attempts = 3;

    /// <summary>La scheda, o null se manca o è danneggiata. Se in questo momento non si può leggere, per esempio perché è aperta altrove, lancia l'errore:
    /// scambiarla per una scheda assente farebbe perdere i dati dell'utente al salvataggio successivo.</summary>
    public static ProjectMetadata? Load(string projectDirectory)
    {
        var path = PathFor(projectDirectory);
        for (var attempt = 1; ; attempt++)
            try
            {
                return File.Exists(path) ? JsonSerializer.Deserialize<ProjectMetadata>(File.ReadAllText(path), AtomicFile.Json) : null;
            }
            catch (Exception e) when (e is JsonException or FileNotFoundException or DirectoryNotFoundException) { return null; }
            // Antivirus e sincronizzazione tengono il file solo per un istante.
            catch (IOException) when (attempt < Attempts) { Thread.Sleep(50); }
    }

    /// <summary>Come <see cref="Load"/>, ma null anche se la scheda non si può leggere: solo per chi poi non la riscrive.</summary>
    public static ProjectMetadata? TryRead(string projectDirectory)
    {
        try { return Load(projectDirectory); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>I dati salvati adesso, completati con quelli ricavati dalla lettura della libreria.</summary>
    public static ProjectMetadata Current(string projectDirectory, ProjectMetadata scanned) =>
        Load(projectDirectory)?.FillFrom(scanned with { Notes = null, Favorite = false }) ?? scanned;

    public static string Serialize(ProjectMetadata metadata) => JsonSerializer.Serialize(metadata, AtomicFile.Json);

    public static void Write(string projectDirectory, ProjectMetadata metadata)
    {
        var path = PathFor(projectDirectory);
        // Un file danneggiato potrebbe contenere dati recuperabili: se ne conserva una copia. Uno che non si può leggere adesso non si sovrascrive.
        if (Load(projectDirectory) is null && File.Exists(path)) File.Copy(path, path + ".bak", overwrite: true);
        AtomicFile.WriteAllText(path, Serialize(metadata));
    }
}
