using System.Text.Json;
using ThreeDHelper.Core.Library;

namespace ThreeDHelper.Infrastructure.Library;

public static class MetadataStore
{
    public static string PathFor(string projectDirectory) => Path.Combine(projectDirectory, FileKinds.MetadataFolder, "project.json");

    public static ProjectMetadata? TryRead(string projectDirectory)
    {
        var path = PathFor(projectDirectory);
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<ProjectMetadata>(File.ReadAllText(path), AtomicFile.Json) : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static string Serialize(ProjectMetadata metadata) => JsonSerializer.Serialize(metadata, AtomicFile.Json);

    public static void Write(string projectDirectory, ProjectMetadata metadata)
    {
        var path = PathFor(projectDirectory);
        // Un file illeggibile potrebbe contenere dati recuperabili: se ne conserva una copia.
        if (File.Exists(path) && TryRead(projectDirectory) is null) File.Copy(path, path + ".bak", overwrite: true);
        AtomicFile.WriteAllText(path, Serialize(metadata));
    }
}
