using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ThreeDHelper.Core.Library;

/// <summary>Contenuto di .3dhelper\project.json: l'unica fonte dei dati inseriti dall'utente.</summary>
public sealed partial record ProjectMetadata
{
    [GeneratedRegex(@"^https?://(?:www\.)?thingiverse\.com/thing:(\d{1,12})(?:\D|$)", RegexOptions.IgnoreCase)] private static partial Regex ThingUrl();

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

    /// <summary>Codice del progetto su Thingiverse, ricavato dall'origine; null se viene da altrove.</summary>
    [JsonIgnore] public string? ThingCode => SourceUrl is { } url && ThingUrl().Match(url) is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>Completa i campi vuoti con i dati di un'altra copia dello stesso progetto. Le note diverse si conservano entrambe.</summary>
    public ProjectMetadata FillFrom(ProjectMetadata other) => this with
    {
        Tags = [.. Tags.Union(other.Tags, StringComparer.OrdinalIgnoreCase)],
        Favorite = Favorite || other.Favorite,
        SourceUrl = SourceUrl ?? other.SourceUrl,
        SourceConfirmed = SourceUrl is null ? other.SourceConfirmed : SourceConfirmed,
        Author = Author ?? other.Author,
        License = License ?? other.License,
        Notes = Notes is null || Notes == other.Notes ? other.Notes : other.Notes is null ? Notes : $"{Notes}\n\n{other.Notes}",
    };

    public static string ThingAddress(string code) => $"https://www.thingiverse.com/thing:{code}";
}

/// <param name="RelativePath">Percorso relativo alla cartella del progetto.</param>
public sealed record ProjectFile(string RelativePath, FileKind Kind, long Size, DateTime ModifiedUtc);

public sealed record Project
{
    /// <summary>Cartella della libreria a cui appartiene: con più cartelle, due progetti possono avere lo stesso percorso relativo.</summary>
    public string Root { get; init; } = "";
    /// <summary>Percorso relativo alla cartella di lavoro; vuoto per i file sciolti nella radice.</summary>
    public required string RelativePath { get; init; }
    public required string Name { get; init; }
    /// <summary>Categoria assegnata o ricavata dalle cartelle; vuota se manca.</summary>
    public required string Category { get; init; }
    public required ProjectMetadata Metadata { get; init; }
    public required IReadOnlyList<ProjectFile> Files { get; init; }
    /// <summary>Vero per i file sciolti in una cartella che contiene altri progetti.</summary>
    public bool IsLoose { get; init; }
    /// <summary>Vero se la scheda esiste ma in quel momento non si poteva leggere: <see cref="Metadata"/> non contiene i dati dell'utente.</summary>
    public bool IsMetadataUnreadable { get; init; }

    public IEnumerable<ProjectFile> Models => Files.Where(f => f.Kind == FileKind.Model);
}
