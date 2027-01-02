using System.IO.Compression;
using System.Text;
using Microsoft.Data.Sqlite;
using ThreeDHelper.Core.Geometry;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure;
using ThreeDHelper.Infrastructure.Import;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Reorganize;

namespace ThreeDHelper.Tests;

/// <summary>File bloccati o danneggiati e operazioni che si fermano a metà (issue GitHub 23-31): niente dati persi, niente lavori lasciati a metà.</summary>
public class RobustnessTests
{
    private static readonly ProjectMetadata Card = new() { Name = "Gancio bello", Author = "Ada", License = "MIT", Tags = ["x"] };

    private static FileStream LockFile(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.None);

    private static string AddSaved(TempFolder temp, string relative, ProjectMetadata metadata)
    {
        temp.AddModel($@"{relative}\a.stl");
        var folder = Path.Combine(temp.Library, relative);
        MetadataStore.Write(folder, metadata);
        return folder;
    }

    private static string[] TempFiles(string folder) => Directory.GetFiles(folder, "*.tmp", SearchOption.AllDirectories);

    // ---- schede dei progetti (23)

    [Fact]
    public Task Saving_after_a_locked_read_keeps_the_saved_data() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        var folder = AddSaved(app.Temp, @"casa\gancio", Card);
        using (LockFile(MetadataStore.PathFor(folder))) await app.OpenAsync();
        Assert.Contains("1 progetto con la scheda non leggibile", app.Status.Message);
        Assert.True(app.Status.IsProblem);
        app.Library.SelectedCard = Assert.Single(app.Library.Cards);
        app.Library.Detail!.Notes = "nuova nota";
        await app.Library.Detail.SaveCommand.ExecuteAsync(null);
        var saved = MetadataStore.Load(folder)!;
        Assert.Equal(("Gancio bello", "Ada", "MIT", "nuova nota"), (saved.Name, saved.Author, saved.License, saved.Notes));
        Assert.Equal(["x"], saved.Tags);
    });

    [Fact]
    public Task A_card_locked_while_saving_is_not_overwritten() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        var folder = AddSaved(app.Temp, @"casa\gancio", Card);
        var before = File.ReadAllText(MetadataStore.PathFor(folder));
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards[0];
        var detail = app.Library.Detail!;
        detail.Notes = "nota";
        using (LockFile(MetadataStore.PathFor(folder))) await detail.SaveCommand.ExecuteAsync(null);
        Assert.True(app.Status.IsProblem);
        Assert.True(detail.IsDirty);
        Assert.Equal(before, File.ReadAllText(MetadataStore.PathFor(folder)));
        await detail.SaveCommand.ExecuteAsync(null);
        Assert.Equal("nota", MetadataStore.Load(folder)!.Notes);
    });

    [Fact]
    public Task Saving_changes_only_the_edited_fields() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        var folder = AddSaved(app.Temp, @"casa\gancio", Card);
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards[0];
        var detail = app.Library.Detail!;
        detail.License = "";
        MetadataStore.Write(folder, Card with { Author = "Bruno" }); // da un altro PC, sulla stessa cartella
        await detail.SaveCommand.ExecuteAsync(null);
        var saved = MetadataStore.Load(folder)!;
        Assert.Equal(("Bruno", null), (saved.Author, saved.License));
    });

    [Fact]
    public void Reorganize_uses_the_card_as_it_is_now()
    {
        using var temp = new TempFolder();
        var folder = AddSaved(temp, @"casa\Gancio Bello", Card);
        using (LockFile(MetadataStore.PathFor(folder))) Assert.Empty(ReorganizePlanner.Plan(temp.Library, LibraryScanner.Scan(temp.Library).Projects));
        var plan = ReorganizePlanner.Plan(temp.Library, LibraryScanner.Scan(temp.Library).Projects);
        MetadataStore.Write(folder, Card with { Notes = "scritta dopo la proposta" });
        using (LockFile(MetadataStore.PathFor(folder))) Assert.Single(new Reorganizer(temp.Paths).Apply(temp.Library, plan).Failures);
        Assert.True(File.Exists(Path.Combine(folder, "a.stl")));
        Assert.Empty(new Reorganizer(temp.Paths).Apply(temp.Library, plan).Failures);
        var moved = Assert.Single(LibraryScanner.Scan(temp.Library).Projects);
        Assert.Equal(("scritta dopo la proposta", "Ada"), (moved.Metadata.Notes, moved.Metadata.Author));
    }

    // ---- impostazioni (24)

    [Fact]
    public void Locked_settings_are_never_overwritten()
    {
        using var temp = new TempFolder();
        new SettingsStore(temp.Paths).Update(s => s with { LibraryRoots = [@"D:\uno", @"D:\due"] });
        SettingsStore locked;
        using (LockFile(temp.Paths.Settings)) locked = new SettingsStore(temp.Paths);
        Assert.NotNull(locked.Problem);
        locked.Update(s => s with { CardSize = 210 });
        Assert.Equal(210, locked.Current.CardSize);
        var next = new SettingsStore(temp.Paths);
        Assert.Null(next.Problem);
        Assert.Equal([@"D:\uno", @"D:\due"], next.Current.LibraryRoots);
    }

    [Fact]
    public Task Damaged_settings_are_kept_aside_and_reported() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        File.WriteAllText(app.Temp.Paths.Settings, "{\"libraryRoots\": [\"D:");
        var store = new SettingsStore(app.Temp.Paths);
        store.Update(s => s with { CardSize = 210 });
        Assert.Equal("{\"libraryRoots\": [\"D:", File.ReadAllText(app.Temp.Paths.Settings + ".bak"));
        Assert.Equal(210, new SettingsStore(app.Temp.Paths).Current.CardSize);
        var status = new Ui.ViewModels.StatusViewModel();
        using var library = new Ui.ViewModels.LibraryViewModel(store, app.Index, app.Previews, new ProjectImporter(), app.Inbox, app.Reorganizer, app.Temp.Paths, new Ui.ViewModels.SlicerViewModel(store, status), status);
        await library.StartAsync();
        Assert.True(status.IsProblem);
        Assert.Contains("Impostazioni danneggiate", status.Message);
    });

    // ---- indice (25, 30)

    [Fact]
    public Task An_index_damaged_inside_is_rebuilt() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        for (var i = 0; i < 300; i++) AddSaved(app.Temp, $@"casa\p{i}", new ProjectMetadata { Name = $"p{i}", Notes = new string('n', 300) });
        app.Index.ReplaceProjects(app.Temp.Library, LibraryScanner.Scan(app.Temp.Library).Projects);
        app.Index.Dispose();
        var bytes = File.ReadAllBytes(app.Temp.Paths.Database);
        bytes.AsSpan(4096 * 2).Fill(0x5A); // le pagine dei dati, non l'intestazione
        File.WriteAllBytes(app.Temp.Paths.Database, bytes);
        using var index = new LibraryIndex(app.Temp.Paths);
        // Più letture insieme: lo ricrea una sola.
        var reads = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => index.LoadProjects(app.Temp.Library).Count)));
        Assert.All(reads, n => Assert.Equal(0, n));
        index.ReplaceProjects(app.Temp.Library, LibraryScanner.Scan(app.Temp.Library).Projects);
        Assert.Equal(300, index.LoadProjects(app.Temp.Library).Count);
    });

    /// <summary>Tiene occupato l'indice come farebbe un altro programma, finché non viene rilasciato.</summary>
    private static SqliteConnection Occupy(TempFolder temp)
    {
        var db = new SqliteConnection($"Data Source={temp.Paths.Database};Pooling=False");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "BEGIN IMMEDIATE";
        command.ExecuteNonQuery();
        return db;
    }

    [Fact]
    public Task A_busy_index_does_not_hide_the_library() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        app.Temp.AddModel(@"casa\gancio\a.stl");
        using (Occupy(app.Temp)) await app.OpenAsync();
        Assert.Single(app.Library.Cards);
        Assert.True(app.Library.Cards[0].IsAvailable);
        Assert.True(app.Status.IsProblem);
        Assert.Contains("L'indice della libreria è occupato", app.Status.Message);
    });

    [Fact]
    public Task Adding_a_folder_never_waits_for_the_index_on_the_ui_thread() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(false);
        await app.OpenAsync();
        app.Temp.AddModelIn(app.Temp.Library2, @"casa\gancio\a.stl");
        var db = Occupy(app.Temp);
        var ui = Environment.CurrentManagedThreadId;
        var adopting = app.Library.AdoptRootAsync(app.Temp.Library2);
        // L'indice si libera solo da qui: se l'interfaccia lo aspettasse, arriverebbe il limite di 5 secondi e l'indice resterebbe senza la cartella.
        await Task.Delay(300);
        Assert.Equal(ui, Environment.CurrentManagedThreadId);
        Assert.False(adopting.IsCompleted);
        db.Dispose();
        await adopting;
        Assert.Single(app.Index.LoadProjects(app.Temp.Library2));
    });

    // ---- lettore 3MF (26, 27)

    private static string AddThreeMf(TempFolder temp, string relative, string model)
    {
        var path = Path.Combine(temp.Library, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using var writer = new StreamWriter(zip.CreateEntry("3D/3dmodel.model").Open());
        writer.Write(model);
        return path;
    }

    private const string Triangle = "<vertex x=\"1\" y=\"0\" z=\"0\"/><vertex x=\"0\" y=\"1\" z=\"1\"/></vertices><triangles><triangle v1=\"0\" v2=\"1\" v3=\"2\"/></triangles></mesh></object>";

    private static string OneTriangle(string x, string transform = "1 0 0 0 1 0 0 0 1 0 0 0") =>
        $"<model><resources><object id=\"0\"><mesh><vertices><vertex x=\"{x}\" y=\"0\" z=\"0\"/>{Triangle}</resources><build><item objectid=\"0\" transform=\"{transform}\"/></build></model>";

    /// <summary>Ogni livello ripete dieci volte quello sotto.</summary>
    private static string Repeated(int levels, bool isEmpty = false)
    {
        var text = new StringBuilder(isEmpty ? "<model><resources><object id=\"0\"/>" : $"<model><resources><object id=\"0\"><mesh><vertices><vertex x=\"0\" y=\"0\" z=\"0\"/>{Triangle}");
        for (var level = 1; level <= levels; level++) text.Append($"<object id=\"{level}\"><components>{string.Concat(Enumerable.Repeat($"<component objectid=\"{level - 1}\"/>", 10))}</components></object>");
        return text.Append($"</resources><build><item objectid=\"{levels}\"/></build></model>").ToString();
    }

    [Theory]
    [InlineData("NaN", "1 0 0 0 1 0 0 0 1 0 0 0")]
    [InlineData("Infinity", "1 0 0 0 1 0 0 0 1 0 0 0")]
    [InlineData("0", "NaN 0 0 0 1 0 0 0 1 0 0 0")]
    [InlineData("3e38", "9 0 0 0 1 0 0 0 1 0 0 0")]
    public void Invalid_3mf_coordinates_are_refused(string x, string transform)
    {
        using var temp = new TempFolder();
        Assert.Throws<InvalidDataException>(() => MeshLoader.Load(AddThreeMf(temp, "m.3mf", OneTriangle(x, transform))));
    }

    [Fact]
    public void A_mesh_with_infinite_size_is_refused()
    {
        using var temp = new TempFolder();
        Assert.Throws<InvalidDataException>(() => MeshLoader.Load(temp.AddText("m.obj", "v 3e38 0 0\nv -3e38 1 0\nv 0 0 1\nf 1 2 3\n")));
    }

    [Fact]
    public void Repeated_3mf_components_have_a_limit()
    {
        using var temp = new TempFolder();
        Assert.Equal(10_000, MeshLoader.Load(AddThreeMf(temp, "ok.3mf", Repeated(4))).TriangleCount);
        var (huge, empty) = (AddThreeMf(temp, "troppi.3mf", Repeated(15)), AddThreeMf(temp, "vuoto.3mf", Repeated(15, isEmpty: true)));
        var before = GC.GetAllocatedBytesForCurrentThread();
        Assert.Contains("milioni di triangoli", Assert.Throws<InvalidDataException>(() => MeshLoader.Load(huge)).Message);
        Assert.Throws<InvalidDataException>(() => MeshLoader.Load(empty));
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 20 << 20);
    }

    [Fact]
    public Task A_bad_model_does_not_stop_the_other_previews() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        AddThreeMf(app.Temp, @"casa\aaa\m.3mf", OneTriangle("NaN"));
        for (var i = 0; i < 8; i++) app.Temp.AddModel($@"casa\b{i}\m.stl");
        await app.OpenAsync();
        await Wpf.WaitUntilAsync(() => app.Library.Cards.Count(c => c.Thumbnail is not null) == 8);
        var bad = app.Library.Cards.Single(c => c.Project.Name == "aaa");
        await Wpf.WaitUntilAsync(() => bad.Problem is not null);
        app.Library.SelectedCard = bad;
        await app.Library.Detail!.Reading;
        Assert.Equal("Coordinata non valida nel modello.", app.Library.Detail.ViewerMessage);
    });

    // ---- operazioni a metà (28, 29, 31)

    [Fact]
    public void A_failed_category_rename_restores_every_folder()
    {
        using var temp = new TempFolder();
        foreach (var name in new[] { "a", "b", "c" }) AddSaved(temp, $@"vasi\{name}", new ProjectMetadata { Name = name, Category = "vasi" });
        temp.AddModelIn(temp.Library2, @"vasi\d\a.stl");
        MetadataStore.Write(Path.Combine(temp.Library2, @"vasi\d"), new ProjectMetadata { Name = "d", Category = "vasi" });
        var locked = MetadataStore.PathFor(Path.Combine(temp.Library, @"vasi\b"));
        File.SetAttributes(locked, FileAttributes.ReadOnly);
        var (one, two) = (TempFolder.Snapshot(temp.Library).Where(l => !l.Contains("project.json")).ToList(), TempFolder.Snapshot(temp.Library2).Where(l => !l.Contains("project.json")).ToList());
        (string, IReadOnlyList<Project>)[] Places() => [(temp.Library2, LibraryScanner.Scan(temp.Library2).Projects), (temp.Library, LibraryScanner.Scan(temp.Library).Projects)];
        var problem = Assert.Throws<IOException>(() => CategoryFolders.Rename(temp.Paths, "vasi", @"nuove\piante", Places()));
        Assert.Contains("«b»", problem.Message);
        Assert.Contains("La categoria non è stata cambiata.", problem.Message);
        Assert.Equal(one, TempFolder.Snapshot(temp.Library).Where(l => !l.Contains("project.json")));
        Assert.Equal(two, TempFolder.Snapshot(temp.Library2).Where(l => !l.Contains("project.json")));
        Assert.All(Places().SelectMany(p => p.Item2), p => Assert.Equal("vasi", p.Metadata.Category));
        Assert.Empty(Directory.GetFiles(temp.Paths.Journal));

        File.SetAttributes(locked, FileAttributes.Normal);
        Assert.Equal(@"nuove\piante", CategoryFolders.Rename(temp.Paths, "vasi", @"nuove\piante", Places()));
        Assert.All(Places().SelectMany(p => p.Item2), p => Assert.Equal(@"nuove\piante", p.Category));
        // Non è un riordino: «Annulla ultimo riordino…» non deve proporla.
        Assert.False(new Reorganizer(temp.Paths).CanUndo(temp.Library));
    }

    [Fact]
    public Task A_unify_that_stops_halfway_leaves_no_files() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        var library = app.Temp.Library;
        app.Temp.AddModel(@"casa\gancio\a.stl");
        File.AppendAllText(app.Temp.AddModel(@"casa\copia\b.stl"), "altro");
        app.Temp.AddText(@"casa\copia\foto.jpg", "foto");
        app.Temp.AddText(@"casa\gancio\images", "un file al posto della cartella"); // ferma la copia al secondo file
        await app.OpenAsync();
        var before = TempFolder.Snapshot(library);
        Project Named(string name) => app.Library.Cards.Single(c => c.Project.Name == name).Project;
        app.Library.Recycle = _ => throw new InvalidOperationException("Non deve arrivare al Cestino.");
        await app.Library.UnifyAsync(Named("gancio"), [Named("copia")]);
        Assert.True(app.Status.IsProblem);
        Assert.Equal(before, TempFolder.Snapshot(library));
    });

    [Fact]
    public Task A_unify_without_its_log_changes_nothing() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        AddSaved(app.Temp, @"casa\gancio", Card);
        File.AppendAllText(app.Temp.AddModel(@"casa\copia\b.stl"), "altro");
        await app.OpenAsync();
        var card = File.ReadAllText(MetadataStore.PathFor(Path.Combine(app.Temp.Library, @"casa\gancio")));
        File.WriteAllText(app.Temp.Paths.Journal, "un file al posto della cartella");
        Project Named(string name) => app.Library.Cards.Single(c => c.Project.Name == name).Project;
        app.Library.Recycle = _ => throw new InvalidOperationException("Non deve arrivare al Cestino.");
        await app.Library.UnifyAsync(Named("Gancio bello"), [Named("copia")]);
        Assert.True(app.Status.IsProblem);
        Assert.Equal(card, File.ReadAllText(MetadataStore.PathFor(Path.Combine(app.Temp.Library, @"casa\gancio"))));
        Assert.Equal(2, Directory.GetFiles(app.Temp.Library, "*.stl", SearchOption.AllDirectories).Length);
    });

    [Fact]
    public void A_failed_write_leaves_no_temporary_file()
    {
        using var temp = new TempFolder();
        var folder = AddSaved(temp, @"casa\gancio", Card);
        File.SetAttributes(MetadataStore.PathFor(folder), FileAttributes.ReadOnly);
        Assert.ThrowsAny<UnauthorizedAccessException>(() => MetadataStore.Write(folder, Card with { Notes = "n" }));
        File.SetAttributes(MetadataStore.PathFor(folder), FileAttributes.Normal);
        Assert.Empty(TempFiles(temp.Library));
    }

    [Fact]
    public Task A_modified_copy_avoids_a_folder_with_its_name() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        app.Temp.AddModel(@"casa\gancio\a.stl");
        var folder = Path.Combine(app.Temp.Library, @"casa\gancio");
        Directory.CreateDirectory(Path.Combine(folder, "a_modificato.stl"));
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards[0];
        await Wpf.WaitUntilAsync(() => app.Library.Detail?.Mesh is not null);
        await app.Library.Detail!.SaveCopyCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(folder, "a_modificato_2.stl")), app.Status.Message);
        Assert.Empty(TempFiles(folder));
    });
}
