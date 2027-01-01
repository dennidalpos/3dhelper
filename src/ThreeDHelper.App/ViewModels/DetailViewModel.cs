using System.Collections.ObjectModel;
using System.IO;
using System.Numerics;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ThreeDHelper.Core.Geometry;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Previews;

namespace ThreeDHelper.Ui.ViewModels;

public sealed record PreviewTile(string Label, ImageSource? Image);

/// <summary>Un modello del progetto nella striscia di miniature.</summary>
public sealed partial class VariantTile(ProjectFile file) : ObservableObject
{
    public ProjectFile File { get; } = file;
    public string Name { get; } = Path.GetFileNameWithoutExtension(file.RelativePath);
    /// <summary>Sottocartella, senza quella standard "files" comune a tutti.</summary>
    public string Group { get; } = (Path.GetDirectoryName(file.RelativePath) ?? "") switch
    {
        var d when d.Equals("files", StringComparison.OrdinalIgnoreCase) => "",
        var d when d.StartsWith("files\\", StringComparison.OrdinalIgnoreCase) => d[6..],
        var d => d,
    };
    public string ToolTip => File.RelativePath;
    [ObservableProperty] public partial ImageSource? Thumbnail { get; set; }
    [ObservableProperty] public partial string? Problem { get; set; }
}

public sealed record UnitChoice(string Label, UnitConversion Value);

public sealed partial class DetailViewModel : ObservableObject, IDisposable
{
    private const int MaxViewerTriangles = 6_000_000;
    private static readonly string[] ViewLabels = ["3D", "Fronte", "Lato", "Alto"];

    private readonly string _root;
    private readonly LibraryViewModel _library;
    private readonly PreviewService _previews;
    private readonly SettingsStore _settings;
    private readonly StatusViewModel _status;
    private CancellationTokenSource _load = new();
    private readonly CancellationTokenSource _lifetime = new();
    private int _editVersion;
    private readonly bool _ready;

    public DetailViewModel(string root, Project project, string? file, LibraryViewModel library, PreviewService previews, SettingsStore settings, StatusViewModel status)
    {
        (_root, Project, _library, _previews, _settings, _status) = (root, project, library, previews, settings, status);
        var m = project.Metadata;
        Name = project.Name;
        Category = project.Category;
        Tags = string.Join(", ", m.Tags);
        Author = m.Author ?? "";
        License = m.License ?? "";
        SourceUrl = m.SourceUrl ?? "";
        Notes = m.Notes ?? "";
        Favorite = m.Favorite;
        IncludeSubfolders = m.IncludeSubfolders;
        Models = [.. project.Models];
        Variants = [.. Models.Select(f => new VariantTile(f))];
        _ready = true;
        SelectedFile = Models.FirstOrDefault(f => f.RelativePath == file) ?? Models.FirstOrDefault();
        _ = LoadThumbnailsAsync(_lifetime.Token);
    }

    public Project Project { get; }
    public string Folder => Path.Combine(_root, Project.RelativePath);
    public IReadOnlyList<ProjectFile> Models { get; }
    public IReadOnlyList<VariantTile> Variants { get; }
    public string VariantsLabel => Models.Count == 1 ? "1 modello" : $"{Models.Count} modelli";
    public IReadOnlyList<ProjectFile> OtherFiles => [.. Project.Files.Where(f => f.Kind != FileKind.Model)];
    public string OtherFilesLabel => $"Altri file ({OtherFiles.Count})";
    public IReadOnlyList<string> Categories => _library.Categories;
    public bool IsSourceGuessed => SourceUrl.Length > 0 && !Project.Metadata.SourceConfirmed && SourceUrl == Project.Metadata.SourceUrl;
    public IReadOnlyList<UnitChoice> Units { get; } =
    [
        new("Nessuna conversione", UnitConversion.None), new("Da pollici a mm", UnitConversion.InchesToMillimeters), new("Da mm a pollici", UnitConversion.MillimetersToInches),
    ];

    public bool IsDirty { get; private set; }

    [ObservableProperty] public partial string Name { get; set; }
    [ObservableProperty] public partial string Category { get; set; }
    [ObservableProperty] public partial string Tags { get; set; }
    [ObservableProperty] public partial string Author { get; set; }
    [ObservableProperty] public partial string License { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(IsSourceGuessed))] public partial string SourceUrl { get; set; }
    [ObservableProperty] public partial string Notes { get; set; }
    [ObservableProperty] public partial bool Favorite { get; set; }
    [ObservableProperty] public partial bool IncludeSubfolders { get; set; }

    [ObservableProperty] public partial ProjectFile? SelectedFile { get; set; }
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
            case nameof(Name) or nameof(Category) or nameof(Tags) or nameof(Author) or nameof(License) or nameof(SourceUrl) or nameof(Notes) or nameof(Favorite) or nameof(IncludeSubfolders):
                IsDirty = true;
                break;
            case nameof(RotateX) or nameof(RotateY) or nameof(RotateZ) or nameof(ScalePercent) or nameof(Unit) or nameof(Center) or nameof(DropToBed):
                _ = UpdateTransformAsync();
                break;
            case nameof(SelectedFile):
                _ = LoadAsync(SelectedFile);
                break;
        }
    }

    private MeshEdit Edit => new()
    {
        RotateX = (float)RotateX, RotateY = (float)RotateY, RotateZ = (float)RotateZ, ScalePercent = (float)ScalePercent, Units = Unit, Center = Center, DropToBed = DropToBed,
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
                    var info = await _previews.GetAsync(Path.Combine(Folder, tile.File.RelativePath), ct);
                    return (info.Hash is null ? null : Shell.LoadImage(_previews.PathFor(info.Hash, PreviewView.Isometric), 176), info.Error);
                }, ct);
                if (ct.IsCancellationRequested) return;
                (tile.Thumbnail, tile.Problem) = (image, problem);
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task LoadAsync(ProjectFile? file)
    {
        _load.Cancel();
        _load = new CancellationTokenSource();
        var ct = _load.Token;
        Mesh = null;
        Tiles = [];
        Dimensions = "";
        if (file is null)
        {
            ViewerMessage = "Questo progetto non contiene modelli con anteprima.";
            return;
        }
        ViewerMessage = "Caricamento…";
        var path = Path.Combine(Folder, file.RelativePath);
        try
        {
            var info = await _previews.GetAsync(path, ct);
            if (ct.IsCancellationRequested) return;
            if (info.Error is not null)
            {
                ViewerMessage = info.Error;
                return;
            }
            Tiles = [.. Enum.GetValues<PreviewView>().Select(v => new PreviewTile(ViewLabels[(int)v], Shell.LoadImage(_previews.PathFor(info.Hash!, v), 160)))];
            Dimensions = $"{info.SizeX:0.##} × {info.SizeY:0.##} × {info.SizeZ:0.##} mm · {info.Triangles:N0} triangoli";
            if (info.Triangles > MaxViewerTriangles)
            {
                ViewerMessage = "Modello troppo pesante per il viewer: usa le anteprime.";
                return;
            }
            var mesh = await Task.Run(() => MeshLoader.Load(path, ct), ct);
            if (ct.IsCancellationRequested) return;
            Mesh = mesh;
            ViewerMessage = null;
            await UpdateTransformAsync();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            ViewerMessage = e.Message;
        }
    }

    private async Task UpdateTransformAsync()
    {
        if (Mesh is not { } mesh) return;
        var version = ++_editVersion;
        var edit = Edit;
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
            _status.Message = e.Message;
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
        var (mesh, edit, file) = (Mesh!, Edit, SelectedFile!);
        var path = Path.Combine(Folder, file.RelativePath);
        var stem = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path) + " modificato");
        var target = stem + ".stl";
        for (var n = 2; File.Exists(target); n++) target = $"{stem} ({n}).stl";
        await Task.Run(() =>
        {
            var temp = target + ".tmp";
            using (var output = File.Create(temp)) StlFormat.WriteBinary(edit.Apply(mesh), output);
            File.Move(temp, target);
        });
        _status.Message = $"Creato {Path.GetFileName(target)}. L'originale non è cambiato.";
    });

    [RelayCommand]
    private Task SaveAsync() => _status.RunAsync("Salvataggio…", async () =>
    {
        var category = NameNormalizer.CleanCategory(Category ?? "");
        var url = SourceUrl.Trim();
        var metadata = Project.Metadata with
        {
            Name = Name.Trim().Length == 0 || (Name == Project.Name && Project.Metadata.Name is null) ? Project.Metadata.Name : Name.Trim(),
            Category = category.Equals(Project.Category, StringComparison.Ordinal) ? Project.Metadata.Category : category,
            Tags = [.. Tags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase)],
            Author = Empty(Author),
            License = Empty(License),
            SourceUrl = Empty(url),
            SourceConfirmed = url.Length > 0,
            Notes = Empty(Notes),
            Favorite = Favorite,
            IncludeSubfolders = IncludeSubfolders,
        };
        await Task.Run(() => MetadataStore.Write(Folder, metadata));
        IsDirty = false;
        await _library.RefreshAsync();
        _status.Message = "Dati del progetto salvati.";

        static string? Empty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    });

    [RelayCommand]
    private void OpenFolder() => Shell.OpenFolder(Folder);

    [RelayCommand]
    private void OpenSource()
    {
        if (!Shell.OpenWeb(SourceUrl)) _status.Message = "L'origine non è un indirizzo web valido.";
    }

    [RelayCommand]
    private Task OpenSlicerAsync() => _status.RunAsync("Apertura…", () =>
    {
        if (SelectedFile is { } file)
        {
            Shell.OpenWith(_settings.Current.SlicerPath, Path.Combine(Folder, file.RelativePath));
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
