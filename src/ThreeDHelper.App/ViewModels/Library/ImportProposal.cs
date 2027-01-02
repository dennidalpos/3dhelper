using CommunityToolkit.Mvvm.ComponentModel;
using ThreeDHelper.Core.Library;

namespace ThreeDHelper.Ui.ViewModels;

/// <summary>Un elemento trovato o scelto dall'utente, con la categoria proposta. Niente si muove finché non viene confermato.</summary>
public sealed partial class ImportProposal : ObservableObject
{
    public required string Source { get; init; }
    public required string Name { get; init; }
    public required string Note { get; init; }
    public string Author { get; init; } = "";
    /// <summary>Dati letti dalla pagina del sito.</summary>
    public ProjectMetadata? Extra { get; init; }
    /// <summary>Cartella di progetto già nella libreria: si sposta, non si copia.</summary>
    public Project? InLibrary { get; init; }
    /// <summary>Scaricato dal browser dell'app in un'area temporanea.</summary>
    public bool IsTemporary { get; init; }
    /// <summary>Cartella della libreria in cui importare. Per un progetto già presente è la sua e non si cambia.</summary>
    public string Root { get; set; } = "";
    public IReadOnlyList<string> RootChoices { get; set; } = [];
    public bool CanChooseRoot => InLibrary is null;
    public IReadOnlyList<string> Categories { get; set; } = [];
    public string Origin => IsTemporary ? "Browser dell'app" : System.IO.Path.GetDirectoryName(Source) ?? "";
    [ObservableProperty] public partial string Category { get; set; } = "";
    [ObservableProperty] public partial bool IsSelected { get; set; } = true;
}
