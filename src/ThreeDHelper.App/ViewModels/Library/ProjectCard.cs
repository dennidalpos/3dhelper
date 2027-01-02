using System.IO;
using System.Text.Json;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Library;

namespace ThreeDHelper.Ui.ViewModels;

public sealed partial class ProjectCard(Project project, bool isAvailable = true) : ObservableObject
{
    public Project Project { get; } = project;
    /// <summary>Falso se la sua cartella è scollegata: la scheda viene dall'indice e non si può modificare.</summary>
    public bool IsAvailable { get; } = isAvailable;
    public double Opacity => IsAvailable ? 1 : 0.55;
    public string Signature { get; } = Sign(project, isAvailable);
    public int ModelCount { get; } = project.Models.Count();
    public string Author => Labels.Author(Project.Metadata.Author);
    /// <summary>Nome sul disco; i file sciolti nella radice non hanno una cartella propria.</summary>
    public string FileName { get; } = Path.GetFileName(project.RelativePath) is { Length: > 0 } name ? name : project.Name;
    /// <summary>File di cui è composto il progetto: modelli e sorgenti, non testi, foto o archivi.</summary>
    public int PartCount { get; } = project.Files.Count(IsPart);
    /// <summary>Numero di file mostrato sull'anteprima; nullo se è uno solo.</summary>
    public string? PartsBadge => PartCount > 1 ? $"{PartCount}" : null;
    public string Models => Labels.Models(ModelCount);
    /// <summary>Nell'elenco, dove l'anteprima è troppo piccola per il numero.</summary>
    public string Size => PartCount > 1 ? $"{PartCount} file" : Models;
    /// <summary>Numero e tipi dei file, dal più numeroso. Con un solo file basta il numero di modelli.</summary>
    public string Parts { get; } = project.Files.Count(IsPart) is > 1 and var count
        ? $"{count} file: " + string.Join(", ", project.Files.Where(IsPart).GroupBy(f => Path.GetExtension(f.RelativePath).TrimStart('.').ToUpperInvariant()).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Count()} {g.Key}"))
        : Labels.Models(project.Models.Count());
    public string Code => Labels.Code(Project.Metadata.ThingCode);
    /// <summary>Categoria in formato leggibile, mostrata sulla scheda.</summary>
    public string CategoryTitle => Labels.Category(Project.Category);
    /// <summary>Nome della cartella della libreria da cui viene il progetto.</summary>
    public string Origin => Labels.RootLabel(Project.Root);
    public string FullName => $"{Project.Name}, {Author}, {Parts}, {Code}, {CategoryTitle}{(IsAvailable ? "" : ", cartella non disponibile")}{(DuplicateLabel is { } label ? $", {label}" : "")}";
    /// <summary>Lo stesso progetto in altre cartelle della libreria.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DuplicateLabel), nameof(DuplicateBadge), nameof(FullName))] public partial IReadOnlyList<ProjectCopy> Duplicates { get; set; } = [];
    /// <summary>Sull'anteprima solo lo stesso progetto; i modelli in comune stanno nell'elenco e nel pannello.</summary>
    public string? DuplicateBadge => Duplicates.Count > 0 && Duplicates[0].IsCertain ? "In più cartelle" : null;
    public string? DuplicateLabel => Duplicates.Count == 0 ? null : Labels.Duplicate(Duplicates[0]);
    /// <summary>Categoria in snake_case, uguale anche per le cartelle non ancora riordinate.</summary>
    public string Category { get; } = NameNormalizer.SnakePath(project.Category);
    /// <summary>Larghezza in pixel con cui è stata letta l'anteprima.</summary>
    public int ThumbnailWidth { get; set; }
    [ObservableProperty] public partial ImageSource? Thumbnail { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PreviewMessage))] public partial string? Problem { get; set; }
    /// <summary>Titolo leggibile, lo stesso dell'albero e del pannello.</summary>
    public string Title => Project.Name;
    /// <summary>Dati completi più il nome sul disco, che può essere diverso dal titolo.</summary>
    public string Tip => $"{FullName}\nCartella: {FileName}";
    public DateTime Modified { get; } = project.Files.Count == 0 ? default : project.Files.Max(f => f.ModifiedUtc);
    public string? PreviewMessage => Problem is not null ? "Anteprima non disponibile" : ModelCount == 0 ? "Nessun modello" : null;

    private static bool IsPart(ProjectFile file) => file.Kind is FileKind.Model or FileKind.Source;

    public static string Sign(Project project, bool isAvailable = true) => JsonSerializer.Serialize(project) + (isAvailable ? "" : "!");
}

/// <summary>Ordine dei progetti nella libreria; il nome decide a parità di valore.</summary>
public sealed record SortChoice(string Key, string Label, Func<ProjectCard, ProjectCard, int> Order) : System.Collections.IComparer
{
    private static int ByName(ProjectCard a, ProjectCard b) => string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
    private static int ByText(string a, string b) => (a.Length == 0).CompareTo(b.Length == 0) is var empty and not 0 ? empty : string.Compare(a, b, StringComparison.CurrentCultureIgnoreCase); // i vuoti in fondo

    public static IReadOnlyList<SortChoice> All { get; } =
    [
        new("name", "Per nome", ByName),
        new("author", "Per autore", (a, b) => ByText(a.Project.Metadata.Author?.Trim() ?? "", b.Project.Metadata.Author?.Trim() ?? "")),
        new("category", "Per categoria", (a, b) => ByText(a.Project.Category.Length == 0 ? "" : a.CategoryTitle, b.Project.Category.Length == 0 ? "" : b.CategoryTitle)),
        new("date", "Per data dei file", (a, b) => b.Modified.CompareTo(a.Modified)),
    ];

    public int Compare(object? x, object? y)
    {
        var (a, b) = ((ProjectCard)x!, (ProjectCard)y!);
        if (Order(a, b) is var order and not 0) return order;
        if (ByName(a, b) is var name and not 0) return name;
        return string.Compare(a.Project.Root + a.Project.RelativePath, b.Project.Root + b.Project.RelativePath, StringComparison.OrdinalIgnoreCase);
    }
}
