namespace ThreeDHelper.Core.Library;

/// <summary>Contenuto di .3dhelper\project.json: l'unica fonte dei dati inseriti dall'utente.</summary>
public sealed record ProjectMetadata
{
    public int Version { get; init; } = 1;
    public string? Name { get; init; }
    public string? Category { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = [];
    public bool Favorite { get; init; }
    public string? SourceUrl { get; init; }
    /// <summary>Falso se l'origine è dedotta dal nome della cartella.</summary>
    public bool SourceConfirmed { get; init; }
    public string? Author { get; init; }
    public string? License { get; init; }
    public string? Notes { get; init; }
    /// <summary>Vero se le sottocartelle fanno parte di questo progetto invece di essere progetti propri.</summary>
    public bool IncludeSubfolders { get; init; }
}

/// <param name="RelativePath">Percorso relativo alla cartella del progetto.</param>
public sealed record ProjectFile(string RelativePath, FileKind Kind, long Size, DateTime ModifiedUtc);

public sealed record Project
{
    /// <summary>Percorso relativo alla cartella di lavoro; vuoto per i file sciolti nella radice.</summary>
    public required string RelativePath { get; init; }
    public required string Name { get; init; }
    /// <summary>Categoria assegnata o ricavata dalle cartelle; vuota se manca.</summary>
    public required string Category { get; init; }
    public required ProjectMetadata Metadata { get; init; }
    public required IReadOnlyList<ProjectFile> Files { get; init; }
    /// <summary>Vero per i file sciolti in una cartella che contiene altri progetti.</summary>
    public bool IsLoose { get; init; }

    public IEnumerable<ProjectFile> Models => Files.Where(f => f.Kind == FileKind.Model);
}
