using CommunityToolkit.Mvvm.ComponentModel;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Online;

namespace ThreeDHelper.Ui.ViewModels;

/// <summary>Stato del browser di Thingiverse. La navigazione vera sta nella vista, che possiede il controllo WebView2.</summary>
public sealed partial class OnlineViewModel(LibraryViewModel library, StatusViewModel status, ThreeDHelper.Infrastructure.AppPaths paths) : ObservableObject
{
    public static readonly CatalogCategory AnyCategory = new("All", "Tutte le categorie");

    public LibraryViewModel Library => library;
    public StatusViewModel Status => status;
    public string ProfileFolder { get; } = System.IO.Path.Combine(paths.Root, "browser");
    public IReadOnlyList<CatalogCategory> Categories { get; } = [AnyCategory, .. CategoryCatalog.Top];

    [ObservableProperty] public partial string Query { get; set; } = "";
    [ObservableProperty] public partial CatalogCategory Category { get; set; } = AnyCategory;
    [ObservableProperty] public partial string Address { get; set; } = "";
    /// <summary>Perché il browser non si può usare, per esempio se manca WebView2.</summary>
    [ObservableProperty] public partial string? Problem { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(SessionText), nameof(IsSignedIn), nameof(IsSignedOut), nameof(SessionHint))] public partial SiteSession Session { get; set; }

    public bool IsSignedIn => Session == SiteSession.SignedIn;
    public bool IsSignedOut => Session == SiteSession.SignedOut;

    public string SessionText => Session switch
    {
        SiteSession.SignedIn => "Thingiverse: connesso",
        SiteSession.SignedOut => "Thingiverse: non connesso",
        SiteSession.Check => "Thingiverse: verifica richiesta",
        _ => "Thingiverse: da verificare",
    };

    public string SessionHint => Session switch
    {
        SiteSession.SignedIn => "Hai effettuato l'accesso nel browser dell'app.",
        SiteSession.SignedOut => "Puoi cercare anche senza accesso. Apri la scheda Thingiverse per accedere.",
        SiteSession.Check => "Il sito chiede di confermare che sei una persona: completa la verifica nella scheda Thingiverse.",
        _ => "Lo stato si legge quando apri la scheda Thingiverse.",
    };

    public string SearchUrl => ThingiverseSite.SearchUrl(Query, Category.SiteId);
}
