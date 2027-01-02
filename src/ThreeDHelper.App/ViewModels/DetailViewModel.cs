using System.IO;
using System.Numerics;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ThreeDHelper.Core.Geometry;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Previews;
using ThreeDHelper.Infrastructure.Reorganize;
using ThreeDHelper.Ui.Controls;

namespace ThreeDHelper.Ui.ViewModels;

public sealed record PreviewTile(string Label, ImageSource? Image);

/// <summary>Un modello o una foto del progetto nella striscia di miniature.</summary>
public sealed partial class VariantTile(ProjectFile file) : ObservableObject
{
    public ProjectFile File { get; } = file;
    public string Name { get; } = Path.GetFileNameWithoutExtension(file.RelativePath);
    /// <summary>Sottocartella, senza quella standard "files" comune a tutti.</summary>
    public string Group { get; } = (Path.GetDirectoryName(file.RelativePath) ?? "") switch
    {
        _ when file.Kind == FileKind.Image => "Foto",
        var d when d.Equals("files", StringComparison.OrdinalIgnoreCase) => "",
        var d when d.StartsWith("files\\", StringComparison.OrdinalIgnoreCase) => d[6..],
        var d => d,
    };
    public string ToolTip => File.RelativePath;
    [ObservableProperty] public partial ImageSource? Thumbnail { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PreviewMessage))] public partial string? Problem { get; set; }
    public string? PreviewMessage => Problem is null ? null : "Nessuna anteprima";
}

public sealed record UnitChoice(string Label, UnitConversion Value);

public sealed partial class DetailViewModel : ObservableObject, IDisposable
{
    private const int MaxViewerTriangles = 6_000_000;
    private static readonly string[] ViewLabels = ["3D", "Fronte", "Lato", "Alto"];

    private readonly string _root;
    private readonly LibraryViewModel _library;
    private readonly PreviewService _previews;
    private readonly SlicerViewModel _slicer;
    private readonly StatusViewModel _status;
    private CancellationTokenSource _load = new();
    private readonly CancellationTokenSource _lifetime = new();
    private int _editVersion;
    private readonly bool _ready;
    private string _saved;
    private (string Name, string Category, string Author, string License, string Code, string Notes) _shown;

    public DetailViewModel(string root, Project project, string? file, LibraryViewModel library, PreviewService previews, SlicerViewModel slicer, StatusViewModel status, bool isAvailable = true)
    {
        (_root, Project, _library, _previews, _slicer, _status) = (root, project, library, previews, slicer, status);
        IsAvailable = isAvailable;
        var m = project.Metadata;
        Name = project.Name;
        Category = CategoryCatalog.TitleOf(project.Category);
        Author = m.Author ?? "";
        License = m.License ?? "";
        Code = m.ThingCode ?? m.SourceUrl ?? "";
        Notes = m.Notes ?? "";
        Favorite = m.Favorite;
        Models = [.. project.Models];
        Photos = [.. project.Files.Where(f => f.Kind == FileKind.Image)];
        Variants = [.. Models.Concat(Photos).Select(f => new VariantTile(f))];
        _saved = Snapshot;
        _shown = Fields;
        _ready = true;
        SelectedFile = Variants.FirstOrDefault(v => v.File.RelativePath == file)?.File ?? (Variants.Count > 0 ? Variants[0].File : null);
        Reading = Task.WhenAll(Reading, LoadThumbnailsAsync(_lifetime.Token));
    }

    /// <summary>Letture dei file del progetto ancora in corso.</summary>
    public Task Reading { get; private set; } = Task.CompletedTask;

    public Project Project { get; }
    /// <summary>Falso se la cartella è scollegata: i dati si leggono ma niente si può modificare.</summary>
    public bool IsAvailable { get; }
    /// <summary>Lo stesso progetto nelle altre cartelle della libreria.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(DuplicateText)), NotifyCanExecuteChangedFor(nameof(UnifyCommand))] public partial IReadOnlyList<ProjectCopy> Copies { get; set; } = [];
    public string? DuplicateText => Copies.Count == 0 ? null : $"{(Copies[0].IsCertain ? "Progetto " : "")}{Labels.Duplicate(Copies[0])}{(Copies.Count == 1 ? "" : $" e {Labels.Count(Copies.Count - 1, "altra copia", "altre copie")}")}";
    /// <summary>L'ultima unificazione o importazione di questo progetto, se si può ancora annullare.</summary>
    [ObservableProperty, NotifyPropertyChangedFor(nameof(UnifiedText), nameof(UndoLabel), nameof(UndoHint)), NotifyCanExecuteChangedFor(nameof(UndoUnifyCommand))] public partial Unification? Unified { get; set; }
    public string UndoLabel => Unified is { IsImport: true } ? "Annulla importazione…" : "Annulla unificazione…";
    public string UndoHint => Unified is { IsImport: true } ? "Manda nel Cestino i file importati e riporta l'originale" : "Riporta le altre copie dal Cestino e toglie i file aggiunti";
    public string? UnifiedText => Unified is null ? null : Unified.IsImport ? $"{(Unified.Created ? "Importato" : "File aggiunti")} il {Unified.When.ToLocalTime():d}" : $"Unificato il {Unified.When.ToLocalTime():d} con {Labels.Count(Unified.Recycled.Count, "altra copia", "altre copie")}";
    public string Folder => Path.Combine(_root, Project.RelativePath);
    /// <summary>Categoria salvata del progetto, in formato leggibile.</summary>
    public string CategoryLabel => Labels.Category(Project.Category);
    /// <summary>Cartella della libreria da cui viene il progetto.</summary>
    public string OriginLabel => Labels.RootLabel(_root);
    public IReadOnlyList<ProjectFile> Models { get; }
    public IReadOnlyList<ProjectFile> Photos { get; }
    public IReadOnlyList<VariantTile> Variants { get; }
    public bool HasChoice => Variants.Count > 1;
    public LibraryViewModel Library => _library;
    public string VariantsLabel => string.Join(" · ", new[]
    {
        Labels.Author(Project.Metadata.Author),
        Labels.Models(Models.Count),
        Photos.Count == 0 ? "" : $"{Photos.Count} foto",
    }.Where(t => t.Length > 0));
    public IReadOnlyList<ProjectFile> OtherFiles => [.. Project.Files.Where(f => f.Kind != FileKind.Model)];
    public string OtherFilesLabel => $"Foto e file ({OtherFiles.Count})";
    public IReadOnlyList<string> Categories => _library.Categories;
    public bool IsSourceGuessed => Code.Length > 0 && !Project.Metadata.SourceConfirmed && Address == Project.Metadata.SourceUrl;
    /// <summary>Indirizzo del progetto: il codice basta per Thingiverse, per gli altri siti si conserva l'indirizzo scritto.</summary>
    private string Address => Code.Trim() is { Length: > 0 } code && code.All(char.IsAsciiDigit) ? ProjectMetadata.ThingAddress(code) : Code.Trim();
    public IReadOnlyList<UnitChoice> Units { get; } =
    [
        new("Nessuna conversione", UnitConversion.None), new("Da pollici a mm", UnitConversion.InchesToMillimeters), new("Da mm a pollici", UnitConversion.MillimetersToInches),
    ];

    /// <summary>I campi che si salvano con il pulsante. Preferito si salva da solo.</summary>
    private (string Name, string Category, string Author, string License, string Code, string Notes) Fields => (Name, Category ?? "", Author, License, Code, Notes);
    private string Snapshot => string.Join('\0', Name, Category, Author, License, Code, Notes);
    public bool IsDirty => Snapshot != _saved;

    /// <summary>La scheda riletta differisce solo per Preferito: ricaricarla farebbe perdere vista e modifiche al modello.</summary>
    public bool IsSameProject(ProjectCard card) => card.IsAvailable == IsAvailable && card.Signature == ProjectCard.Sign(Project with { Metadata = Project.Metadata with { Favorite = card.Project.Metadata.Favorite } }, IsAvailable);

    [ObservableProperty] public partial string Name { get; set; }
    [ObservableProperty] public partial string Category { get; set; }
    [ObservableProperty] public partial string Author { get; set; }
    [ObservableProperty] public partial string License { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsSourceGuessed))] public partial string Code { get; set; }
    [ObservableProperty] public partial string Notes { get; set; }
    [ObservableProperty] public partial bool Favorite { get; set; }

    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(OpenSlicerCommand), nameof(DeleteFileCommand))] public partial ProjectFile? SelectedFile { get; set; }
    [ObservableProperty] public partial ImageSource? Photo { get; set; }
    [ObservableProperty] public partial IReadOnlyList<PreviewTile> Tiles { get; set; } = [];
    [ObservableProperty] public partial string Dimensions { get; set; } = "";
    [ObservableProperty] public partial string? ViewerMessage { get; set; }
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(SaveCopyCommand))] public partial Mesh? Mesh { get; set; }
    [ObservableProperty] public partial Matrix4x4 Transform { get; set; } = Matrix4x4.Identity;

    [ObservableProperty] public partial double RotateX { get; set; }
    [ObservableProperty] public partial double RotateY { get; set; }
    [ObservableProperty] public partial double RotateZ { get; set; }
    [ObservableProperty] public partial double ScalePercent { get; set; } = 100;
    [ObservableProperty] public partial UnitConversion Unit { get; set; }
    [ObservableProperty] public partial bool Center { get; set; }
    [ObservableProperty] public partial bool DropToBed { get; set; }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_ready) return;
        switch (e.PropertyName)
        {
            case nameof(Name) or nameof(Category) or nameof(Author) or nameof(License) or nameof(Code) or nameof(Notes):
                DirtyChanged();
                break;
            case nameof(Favorite):
                _ = SaveFavoriteAsync();
                break;
            case nameof(RotateX) or nameof(RotateY) or nameof(RotateZ) or nameof(ScalePercent) or nameof(Unit) or nameof(Center) or nameof(DropToBed):
                _ = UpdateTransformAsync();
                break;
            case nameof(SelectedFile):
                Reading = Task.WhenAll(Reading, LoadAsync(SelectedFile));
                break;
        }
    }

    private void DirtyChanged()
    {
        OnPropertyChanged(nameof(IsDirty));
        SaveCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Scrive solo Preferito: le altre modifiche in corso restano da salvare.</summary>
    private Task SaveFavoriteAsync() => _status.RunAsync(null, async () =>
    {
        var favorite = Favorite;
        EnsureFolder();
        await Task.Run(() => MetadataStore.Write(Folder, (MetadataStore.Load(Folder) ?? new ProjectMetadata()) with { Favorite = favorite }));
        await _library.RescanAsync();
        _status.Message = favorite ? "Aggiunto ai preferiti." : "Tolto dai preferiti.";
    });

    /// <summary>Scrivere in una cartella scollegata la ricreerebbe vuota altrove: meglio fermarsi.</summary>
    private void EnsureFolder()
    {
        if (!Directory.Exists(Folder)) throw new IOException("La cartella del progetto non è disponibile: ricollegala e riprova.");
    }

    private PreviewInfo? Cached(ProjectFile file) => _previews.FindCached(Path.Combine(Folder, file.RelativePath), file.Size, file.ModifiedUtc);

    private IReadOnlyList<PreviewTile> TilesFor(string hash) =>
        [.. Enum.GetValues<PreviewView>().Select(v => new PreviewTile(ViewLabels[(int)v], Shell.LoadImage(_previews.PathFor(hash, v), PreviewService.Size)))];

    private MeshEdit CurrentEdit() => new()
    {
        RotateX = (float)RotateX,
        RotateY = (float)RotateY,
        RotateZ = (float)RotateZ,
        ScalePercent = (float)ScalePercent,
        Units = Unit,
        Center = Center,
        DropToBed = DropToBed,
    };

    private async Task LoadThumbnailsAsync(CancellationToken ct)
    {
        try
        {
            foreach (var tile in Variants)
            {
                // Fuori dal thread dell'interfaccia: un progetto può avere decine di modelli.
                var (image, problem) = await Task.Run(async () =>
                {
                    var full = Path.Combine(Folder, tile.File.RelativePath);
                    if (!IsAvailable)
                        return Cached(tile.File) is { Hash: { } known } ? (Shell.LoadImage(_previews.PathFor(known, PreviewView.Isometric), 256), null) : ((ImageSource?)null, "La cartella non è disponibile.");
                    if (tile.File.Kind == FileKind.Image) return Shell.LoadPhoto(full, 256) is { } photo ? (photo, null) : ((ImageSource?)null, "Immagine non leggibile.");
                    var info = await _previews.GetAsync(full, ct);
                    return (info.Hash is null ? null : Shell.LoadImage(_previews.PathFor(info.Hash, PreviewView.Isometric), 256), info.Error);
                }, ct);
                if (ct.IsCancellationRequested) return;
                (tile.Thumbnail, tile.Problem) = (image, problem);
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task LoadAsync(ProjectFile? file)
    {
#pragma warning disable VSTHRD103 // Il caricamento di prima va fermato subito: un'attesa qui lascerebbe a video il modello vecchio.
        _load.Cancel();
#pragma warning restore VSTHRD103
        _load = new CancellationTokenSource();
        var ct = _load.Token;
        Mesh = null;
        Photo = null;
        Tiles = [];
        Dimensions = "";
        if (file is null)
        {
            ViewerMessage = "Questo progetto non contiene modelli o foto da mostrare.";
            return;
        }
        if (!IsAvailable)
        {
            // Cartella scollegata: si mostrano solo le viste già pronte.
            var known = file.Kind == FileKind.Model ? Cached(file) : null;
            if (known is not null) (Tiles, Dimensions) = (TilesFor(known.Hash!), Describe(known));
            ViewerMessage = known is null ? "La cartella non è disponibile: ricollegala per vedere questo file." : null;
            return;
        }
        ViewerMessage = "Caricamento…";
        var path = Path.Combine(Folder, file.RelativePath);
        try
        {
            if (file.Kind == FileKind.Image)
            {
                var photo = await Task.Run(() => Shell.LoadPhoto(path, 1600), ct);
                if (ct.IsCancellationRequested) return;
                Photo = photo;
                ViewerMessage = photo is null ? "Immagine non leggibile." : null;
                Dimensions = Path.GetFileName(path);
                return;
            }
            var info = await _previews.GetAsync(path, ct);
            if (ct.IsCancellationRequested) return;
            if (info.Error is not null)
            {
                ViewerMessage = info.Error;
                return;
            }
            Dimensions = Describe(info);
            if (info.Triangles > MaxViewerTriangles)
            {
                // Troppo pesante per il viewer: restano le quattro viste già pronte.
                ViewerMessage = null;
                Tiles = TilesFor(info.Hash!);
                return;
            }
            var mesh = await Task.Run(() => MeshLoader.Load(path, ct), ct);
            if (ct.IsCancellationRequested) return;
            Mesh = mesh;
            ViewerMessage = null;
            await UpdateTransformAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or OutOfMemoryException)
        {
            ViewerMessage = Infrastructure.Problems.Describe(e);
        }
    }

    private static string Describe(PreviewInfo info) => $"{info.SizeX:0.##} × {info.SizeY:0.##} × {info.SizeZ:0.##} mm · {info.Triangles:N0} triangoli";

    private async Task UpdateTransformAsync()
    {
        if (Mesh is not { } mesh) return;
        var version = ++_editVersion;
        var edit = CurrentEdit();
        try
        {
            var (matrix, size) = await Task.Run(() =>
            {
                var m = edit.ToMatrix(mesh);
                var min = new Vector3(float.MaxValue);
                var max = new Vector3(float.MinValue);
                foreach (var v in mesh.Vertices)
                {
                    var p = Vector3.Transform(v, m);
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }
                return (m, max - min);
            });
            if (version != _editVersion || !ReferenceEquals(mesh, Mesh)) return;
            Transform = matrix;
            Dimensions = $"{size.X:0.##} × {size.Y:0.##} × {size.Z:0.##} mm · {mesh.TriangleCount:N0} triangoli";
        }
        catch (ArgumentException e)
        {
            _status.ShowProblem(e.Message);
        }
    }

    [RelayCommand]
    private void ResetEdit()
    {
        RotateX = RotateY = RotateZ = 0;
        ScalePercent = 100;
        Unit = UnitConversion.None;
        Center = DropToBed = false;
    }

    private bool CanSaveCopy => Mesh is not null;

    [RelayCommand(CanExecute = nameof(CanSaveCopy))]
    private Task SaveCopyAsync() => _status.RunAsync("Salvataggio della copia…", async () =>
    {
        var (mesh, edit, file) = (Mesh!, CurrentEdit(), SelectedFile!);
        var path = Path.Combine(Folder, file.RelativePath);
        var stem = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + "_modificato");
        var target = stem + ".stl";
        for (var n = 2; Path.Exists(target); n++) target = $"{stem}_{n}.stl";
        await Task.Run(() =>
        {
            var temp = target + ".tmp";
            try
            {
                using (var output = File.Create(temp)) StlFormat.WriteBinary(edit.Apply(mesh), output);
                File.Move(temp, target);
            }
            catch
            {
                try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                throw;
            }
        });
        _status.Message = $"Creato {Path.GetFileName(target)}. L'originale non è cambiato.";
    });

    // Salvare conferma anche un'origine dedotta, senza altre modifiche.
    private bool CanSave => IsAvailable && (IsDirty || IsSourceGuessed);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private Task SaveAsync() => _status.RunAsync("Salvataggio…", async () =>
    {
        EnsureFolder();
        var saved = Snapshot;
        var category = NameNormalizer.SnakePath(Category ?? "");
        var url = Address;
        var (shown, form) = (_shown, Fields);
        var favorite = Favorite;
        await Task.Run(() =>
        {
            // Un campo non toccato conserva il valore salvato adesso: quello mostrato può essere vecchio, o vuoto se la scheda non si poteva leggere.
            var current = MetadataStore.Current(Folder, Project.Metadata);
            var keepsSource = form.Code == shown.Code && (url.Length == 0 || current.SourceUrl != Project.Metadata.SourceUrl);
            MetadataStore.Write(Folder, current with
            {
                Name = form.Name == shown.Name || form.Name.Trim().Length == 0 ? current.Name : form.Name.Trim(),
                Category = form.Category == shown.Category || category == NameNormalizer.SnakePath(Project.Category) ? current.Category : category,
                Author = form.Author == shown.Author ? current.Author : Empty(form.Author),
                License = form.License == shown.License ? current.License : Empty(form.License),
                SourceUrl = keepsSource ? current.SourceUrl : Empty(url),
                SourceConfirmed = keepsSource ? current.SourceConfirmed : url.Length > 0,
                Notes = form.Notes == shown.Notes ? current.Notes : Empty(form.Notes),
                Favorite = favorite == Project.Metadata.Favorite ? current.Favorite : favorite,
            });
        });
        (_saved, _shown) = (saved, form);
        DirtyChanged();
        await _library.RefreshAsync();
        _status.Message = "Dati del progetto salvati.";

        static string? Empty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    });

    [RelayCommand(CanExecute = nameof(IsAvailable))]
    private void OpenFolder() => Shell.OpenFolder(Folder);

    /// <summary>Chiede dove eliminare: Cestino (recuperabile) o disco (definitivo, con una seconda conferma).</summary>
    [RelayCommand(CanExecute = nameof(IsAvailable))]
    private Task DeleteAsync() => _status.RunAsync(null, async () =>
    {
        var files = Labels.Count(Project.Files.Count, "file", "file");
        var what = Project.RelativePath.Length == 0 ? $"I file sciolti nella cartella principale ({files})" : $"«{Project.Name}» ({files})";
        if (AskPermanent("Eliminare il progetto", $"{what}.", what) is { } permanent) await _library.DeleteProjectAsync(Project, permanent);
    });

    /// <summary>Dove il Cestino manca non lo propone: resta solo l'eliminazione definitiva, sempre con la seconda conferma.</summary>
    /// <returns>Vero se definitiva, falso se nel Cestino, null se l'utente rinuncia.</returns>
    private bool? AskPermanent(string title, string intro, string what)
    {
        const string forever = "Elimina definitivamente";
        bool permanent;
        if (_library.HasRecycleBin(Project.Root))
        {
            if (MessageDialog.Ask(title, $"{intro}\nSpostare nel Cestino, dove resta recuperabile, oppure eliminare definitivamente dal disco?", "Sposta nel Cestino", forever) is not { } recycle) return null;
            permanent = !recycle;
        }
        else
        {
            if (MessageDialog.Ask(title, $"{intro}\nQuesto disco non ha il Cestino: si può solo eliminare definitivamente.", forever, danger: true) != true) return null;
            permanent = true;
        }
        if (permanent && MessageDialog.Ask(forever, $"{what} verrà cancellato dal disco senza passare dal Cestino.\nL'operazione non può essere annullata.", forever, danger: true) != true) return null;
        return permanent;
    }

    private bool CanDeleteFile(ProjectFile? file) => IsAvailable && file is not null;

    /// <summary>Elimina un solo modello, foto o file, con la stessa scelta e le stesse conferme del progetto intero.</summary>
    [RelayCommand(CanExecute = nameof(CanDeleteFile))]
    private async Task DeleteFileAsync(ProjectFile? file)
    {
        if (file is null) return;
        if (Project.Files.Count == 1)
        {
            // Senza file non resterebbe un progetto: si elimina quello, con la sua domanda.
            await DeleteAsync();
            return;
        }
        var name = $"«{file.RelativePath}»";
        var last = file.Kind == FileKind.Model && Models.Count == 1 ? "\nÈ l'ultimo modello: il progetto resta con gli altri file." : "";
        if (AskPermanent("Eliminare il file", $"{name} di «{Project.Name}».{last}", name) is not { } permanent) return;
        // La rilettura ricarica il pannello: prima si decide delle modifiche in corso.
        if (await _library.ConfirmLeaveAsync()) await _library.DeleteFileAsync(Project, file, permanent);
    }

    private bool CanUnify => IsAvailable && Copies.Any(c => _library.IsAvailable(c.Project));

    /// <summary>Chiede quale copia tenere: le altre vanno nel Cestino dopo aver aggiunto i file mancanti.</summary>
    [RelayCommand(CanExecute = nameof(CanUnify))]
    private async Task UnifyAsync()
    {
        var choices = new List<Views.UnifyChoice> { new(Project, 0, true) { Keep = true } };
        choices.AddRange(Copies.Select(c => new Views.UnifyChoice(c.Project, c.SharedModels, _library.IsAvailable(c.Project))));
        var dialog = new Views.UnifyDialog(choices) { Owner = System.Windows.Application.Current.MainWindow };
        if ((Views.UnifyDialog.ShowHook is { } hook ? hook(dialog) : dialog.ShowDialog()) != true || dialog.Keep is not { } keep || !await _library.ConfirmLeaveAsync()) return;
        await _library.UnifyAsync(keep, dialog.Others);
    }

    private bool CanUndoUnify => IsAvailable && Unified is not null;

    [RelayCommand(CanExecute = nameof(CanUndoUnify))]
    private async Task UndoUnifyAsync()
    {
        if (Unified is not { } last) return;
        if (last.IsImport)
        {
            var back = last.Recycled.Count > 0 ? $"\n\nL'originale torna dal Cestino al suo posto:\n{string.Join("\n", last.Recycled)}" : "\n\nL'originale non è nel Cestino: questa operazione non lo tocca.";
            var gone = last.Created ? $"«{Project.Name}» va nel Cestino con la sua scheda." : $"Da «{Project.Name}» vanno nel Cestino i file aggiunti ({last.Added.Count}).";
            if (MessageDialog.Ask("Annulla importazione", $"{gone} I file modificati o aggiunti dopo restano.{back}", "Annulla importazione") != true || !await _library.ConfirmLeaveAsync()) return;
            await _library.UndoUnifyAsync(Project);
            return;
        }
        if (MessageDialog.Ask("Annulla unificazione",
            $"Queste copie tornano dal Cestino al loro posto:\n{string.Join("\n", last.Recycled)}\n\nDa «{Project.Name}» si tolgono i file aggiunti ({last.Added.Count}) e la scheda torna com'era.", "Annulla unificazione") != true
            || !await _library.ConfirmLeaveAsync()) return;
        await _library.UndoUnifyAsync(Project);
    }

    [RelayCommand]
    private void OpenSource()
    {
        if (!Shell.OpenWeb(Address)) _status.ShowProblem("Scrivi il codice numerico di Thingiverse o un indirizzo web.");
    }

    /// <summary>Apre foto e testi in una finestra dell'app, gli altri file con il loro programma.</summary>
    [RelayCommand(CanExecute = nameof(IsAvailable))]
    private Task OpenFileAsync(ProjectFile? file) => _status.RunAsync(null, () =>
    {
        if (file is null) return Task.CompletedTask;
        var path = Path.Combine(Folder, file.RelativePath);
        if (Views.FileViewer.CanShow(file)) Views.FileViewer.Show(Project.Name, Folder, [.. OtherFiles.Where(Views.FileViewer.CanShow)], file);
        else if (!Shell.OpenProjectFile(path)) _status.Message = $"{Path.GetFileName(path)}: per sicurezza l'app non apre questo tipo di file, te lo mostra nella cartella.";
        return Task.CompletedTask;
    });

    private bool CanOpenSlicer => IsAvailable && SelectedFile is { Kind: FileKind.Model };

    [RelayCommand(CanExecute = nameof(CanOpenSlicer))]
    private Task OpenSlicerAsync() => _status.RunAsync("Apertura…", () =>
    {
        if (SelectedFile is { } file && (_slicer.HasProgram || new Views.SlicerDialog(_slicer).ShowDialog() == true))
        {
            Shell.OpenWith(_slicer.Program, Path.Combine(Folder, file.RelativePath));
            _status.Message = "";
        }
        return Task.CompletedTask;
    });

    public void Dispose()
    {
        _lifetime.Cancel();
        _load.Cancel();
        Mesh = null;
    }
}
