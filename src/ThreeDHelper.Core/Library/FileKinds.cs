namespace ThreeDHelper.Core.Library;

public enum FileKind { Model, Source, Image, Document, Archive, Other }

public static class FileKinds
{
    /// <summary>Cartella con i metadati di 3dhelper dentro ogni progetto.</summary>
    public const string MetadataFolder = ".3dhelper";

    private static readonly HashSet<string> StandardFolders = new(StringComparer.OrdinalIgnoreCase) { "files", "images", "docs", "source" };

    public static FileKind Of(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".stl" or ".3mf" or ".obj" => FileKind.Model,
        ".step" or ".stp" or ".f3d" or ".scad" or ".dwg" or ".dxf" or ".3dm" or ".123dx" or ".ipt" or ".iam" or ".fcstd"
            or ".blend" or ".skp" or ".sldprt" or ".igs" or ".iges" or ".gcode" or ".bgcode" => FileKind.Source,
        ".jpg" or ".jpeg" or ".png" or ".gif" or ".bmp" or ".tif" or ".tiff" or ".webp" => FileKind.Image,
        ".txt" or ".md" or ".pdf" or ".html" or ".htm" or ".url" or ".doc" or ".docx" or ".rtf" => FileKind.Document,
        ".zip" or ".7z" or ".rar" => FileKind.Archive,
        _ => FileKind.Other,
    };

    public static string FolderFor(FileKind kind) => kind switch
    {
        FileKind.Model => "files",
        FileKind.Image => "images",
        FileKind.Document => "docs",
        _ => "source",
    };

    public static bool IsStandardFolder(string name) => StandardFolders.Contains(name);
}
