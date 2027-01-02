using System.Text.Json;

namespace ThreeDHelper.Infrastructure;

public sealed record WindowPlace(double Left, double Top, double Width, double Height, bool Maximized);

/// <summary>Rinomina di categoria da completare in una cartella che era scollegata.</summary>
public sealed record PendingRename(string Root, string From, string To);

public sealed record AppSettings
{
    public const double DefaultCardSize = 160;
    public const double DefaultModelSize = 92;

    /// <summary>Cartelle della libreria, indipendenti e mostrate insieme. La prima è la destinazione predefinita delle importazioni.</summary>
    public IReadOnlyList<string>? LibraryRoots { get; init; }
    public string? SlicerPath { get; init; }
    /// <summary>Cartelle in cui cercare nuovi download da proporre. Null finché non si è letta l'impostazione della 0.2.</summary>
    public IReadOnlyList<string>? WatchedFolders { get; init; }
    /// <summary>Larghezza delle anteprime nella libreria.</summary>
    public double CardSize { get; init; } = DefaultCardSize;
    /// <summary>Larghezza delle anteprime di modelli e foto nel pannello del progetto.</summary>
    public double ModelSize { get; init; } = DefaultModelSize;
    /// <summary>Ordine dei progetti nella libreria: name, author, category o date.</summary>
    public string SortBy { get; init; } = "name";
    /// <summary>Dopo una proposta confermata sposta gli originali nel Cestino.</summary>
    public bool RecycleOriginals { get; init; } = true;
    /// <summary>Ultimo stato letto sul sito: il badge lo mostra prima che il browser parta.</summary>
    public bool SiteSignedIn { get; init; }
    public WindowPlace? Window { get; init; }
    public IReadOnlyList<PendingRename> PendingRenames { get; init; } = [];

    /// <summary>Cartella singola delle versioni precedenti, letta solo per passare a <see cref="LibraryRoots"/>.</summary>
    public string? LibraryRoot { get; init; }
    /// <summary>Impostazioni della 0.2, lette solo per passare a <see cref="WatchedFolders"/>.</summary>
    public bool WatchDownloads { get; init; }
    public DateTime? WatchDownloadsSince { get; init; }
}

public sealed class SettingsStore
{
    private const int Attempts = 10;
    private readonly AppPaths paths;
    private readonly bool _isReadOnly;

    public SettingsStore(AppPaths paths)
    {
        this.paths = paths;
        (Current, Problem, _isReadOnly) = Load(paths.Settings);
    }

    public AppSettings Current { get; private set; }
    /// <summary>Che cosa dire all'utente se le impostazioni salvate non si sono potute leggere.</summary>
    public string? Problem { get; }

    public void Update(Func<AppSettings, AppSettings> change)
    {
        Current = change(Current);
        // Il file c'è ma non è stato letto: scriverlo cancellerebbe l'elenco delle cartelle.
        if (_isReadOnly) return;
        AtomicFile.WriteAllText(paths.Settings, JsonSerializer.Serialize(Current, AtomicFile.Json));
    }

    private static (AppSettings Settings, string? Problem, bool IsReadOnly) Load(string path)
    {
        const string Locked = "Impostazioni non leggibili: il file è aperto in un altro programma o non è accessibile. Chiudi 3dhelper e riaprilo; fino ad allora le modifiche alle impostazioni non si salvano.";
        for (var attempt = 1; ; attempt++)
            try
            {
                return (Complete(File.Exists(path) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), AtomicFile.Json) ?? new() : new()), null, false);
            }
            catch (JsonException)
            {
                try { File.Copy(path, path + ".bak", overwrite: true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (Complete(new()), Locked, true); }
                return (Complete(new()), $"Impostazioni danneggiate: aggiungi di nuovo le cartelle della libreria. Il vecchio file è in {path}.bak.", false);
            }
            catch (IOException) when (attempt < Attempts) { Thread.Sleep(50); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (Complete(new()), Locked, true); }
    }

    private static AppSettings Complete(AppSettings settings) => settings.LibraryRoots is null
        ? settings with { LibraryRoots = settings.LibraryRoot is { } root ? [root] : [], LibraryRoot = null }
        : settings;
}
