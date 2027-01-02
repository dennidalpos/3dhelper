using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Ui.Controls;
using ThreeDHelper.Ui.ViewModels;
using ThreeDHelper.Ui.Views;

namespace ThreeDHelper.Tests;

/// <summary>Regole con cui due progetti in cartelle diverse si considerano lo stesso.</summary>
public class DuplicateFinderTests
{
    private static Project Make(string root, string path, string? url, params string[] models) => new()
    {
        Root = root, RelativePath = path, Name = path, Category = "", Metadata = new ProjectMetadata { SourceUrl = url },
        Files = [.. models.Select(m => new ProjectFile(m, FileKind.Model, 1, default))],
    };

    // Nelle prove il nome del file fa da hash; "?" è un modello non ancora letto.
    private static Dictionary<string, IReadOnlyList<ProjectCopy>> Find(params Project[] projects) => DuplicateFinder.Find(projects, (_, f) => f.RelativePath == "?" ? null : f.RelativePath);

    [Fact]
    public void Same_source_matches_across_roots_only()
    {
        var (a, b, c) = (Make("A", "x", "https://www.thingiverse.com/thing:12", "1"), Make("B", "y", "http://thingiverse.com/thing:12/files", "2"), Make("A", "z", "https://www.thingiverse.com/thing:12", "3"));
        var found = Find(a, b, c);
        Assert.Equal([new(b)], found[DuplicateFinder.Key(a)]);
        Assert.Equal([new(a), new(c)], found[DuplicateFinder.Key(b)]);
        Assert.Empty(Find(a, c));
    }

    [Fact]
    public void Hashes_decide_only_when_a_source_is_missing()
    {
        Assert.Equal(2, Find(Make("A", "x", null, "1", "2"), Make("B", "y", "https://www.thingiverse.com/thing:12", "2", "1")).Count);
        Assert.Empty(Find(Make("A", "x", "https://www.thingiverse.com/thing:11", "1"), Make("B", "y", "https://www.thingiverse.com/thing:12", "1")));
    }

    [Fact]
    public void Partial_or_unknown_models_do_not_match()
    {
        Assert.Empty(Find(Make("A", "x", null, "1", "2"), Make("B", "y", null, "1")));
        Assert.Empty(Find(Make("A", "x", null, "?"), Make("B", "y", null, "?")));
        Assert.Empty(Find(Make("A", "x", null), Make("B", "y", null)));
    }

    [Fact]
    public void Incomplete_copies_are_only_a_hint_and_come_last()
    {
        var (full, part, same) = (Make("A", "x", null, "1", "2", "3"), Make("B", "y", null, "1", "3"), Make("C", "z", null, "3", "2", "1"));
        var found = Find(full, part, same);
        Assert.Equal([new(same), new(part, 2)], found[DuplicateFinder.Key(full)]);
        Assert.All(found[DuplicateFinder.Key(part)], c => Assert.Equal((2, false), (c.SharedModels, c.IsCertain)));
        // Due origini diverse non si confondono, e un solo modello generico in comune non basta.
        Assert.Empty(Find(Make("A", "x", "https://www.thingiverse.com/thing:1", "1", "2", "3"), Make("B", "y", "https://www.thingiverse.com/thing:2", "1", "3")));
        Assert.Empty(Find(Make("A", "x", null, "1", "2", "3"), Make("B", "y", null, "1", "9")));
    }

    [Fact]
    public void Filling_metadata_keeps_own_values_and_both_notes()
    {
        var merged = new ProjectMetadata { Author = "Ada", Notes = "mia" }.FillFrom(new ProjectMetadata { Author = "Bruno", License = "MIT", Notes = "sua", Favorite = true });
        Assert.Equal(("Ada", "MIT", "mia\n\nsua", true), (merged.Author, merged.License, merged.Notes, merged.Favorite));
    }
}

/// <summary>Residui del multi-cartella: ordine, cartelle scollegate, doppioni ed eliminazione di un file.</summary>
public class MultiRootFollowUpTests
{
    private const string Thing = """{"SourceUrl": "https://www.thingiverse.com/thing:12", "SourceConfirmed": true}""";

    /// <summary>Due cartelle aperte; il Cestino è sostituito da uno spostamento nella cartella di prova.</summary>
    private static async Task<AppHarness> OpenTwoAsync(Action<TempFolder> fill)
    {
        var app = new AppHarness();
        fill(app.Temp);
        var bin = Directory.CreateDirectory(Path.Combine(app.Temp.Root, "cestino")).FullName;
        app.Library.Recycle = path =>
        {
            var target = Path.Combine(bin, Path.GetFileName(path));
            if (Directory.Exists(path)) Directory.Move(path, target);
            else File.Move(path, target);
        };
        app.Library.FindRecycled = path => Path.Exists(Path.Combine(bin, Path.GetFileName(path))) ? Path.Combine(bin, Path.GetFileName(path)) : null;
        app.Library.RestoreRecycled = (from, to) => { Directory.CreateDirectory(Path.GetDirectoryName(to)!); Directory.Move(from, to); };
        app.Library.ReturnCheck = TimeSpan.FromMilliseconds(100);
        app.Settings.Update(s => s with { LibraryRoots = [app.Temp.Library, app.Temp.Library2] });
        await app.OpenAsync();
        return app;
    }

    private static ProjectCard Card(AppHarness app, string root) => app.Library.Cards.Single(c => c.Project.Root == root);

    [Fact]
    public Task Moving_a_folder_first_makes_it_the_default_destination() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = await OpenTwoAsync(t => { t.AddModel(@"casa\gancio\a.stl"); t.AddModelIn(t.Library2, @"casa\morsetto\b.stl"); });
        await app.Library.MoveRootUpCommand.ExecuteAsync(app.Temp.Library2);
        Assert.Equal([app.Temp.Library2, app.Temp.Library], app.Library.Roots);
        Assert.Equal([app.Temp.Library2, app.Temp.Library], app.Settings.Current.LibraryRoots!);
        Assert.Equal(["morsetto", "gancio"], app.Library.Cards.Select(c => c.Project.Name));
        string? destination = null;
        ImportDialog.ShowHook = d => { destination = d.Selected[0].Root; return false; };
        await app.Library.ImportAsync([app.Temp.AddModelIn(app.Temp.Root, @"esterno\pezzo.stl")]);
        Assert.Equal(app.Temp.Library2, destination);
        // Ai due estremi non succede nulla.
        await app.Library.MoveRootUpCommand.ExecuteAsync(app.Temp.Library2);
        await app.Library.MoveRootDownCommand.ExecuteAsync(app.Temp.Library);
        Assert.Equal([app.Temp.Library2, app.Temp.Library], app.Library.Roots);
    });

    [Fact]
    public Task New_category_goes_to_the_chosen_folder() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = await OpenTwoAsync(_ => { });
        CategoryDialog.ShowHook = d => { Assert.Equal(app.Temp.Library, d.Root); d.Input.Text = "regali"; d.Roots.SelectedItem = app.Temp.Library2; return true; };
        await app.Library.AddCategoryCommand.ExecuteAsync(null);
        Assert.True(Directory.Exists(Path.Combine(app.Temp.Library2, "regali")));
        Assert.False(Directory.Exists(Path.Combine(app.Temp.Library, "regali")));
    });

    [Fact]
    public Task Disconnected_folder_stays_visible_and_read_only_until_it_returns() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = await OpenTwoAsync(t => { t.AddModel(@"casa\gancio\a.stl"); t.AddModelIn(t.Library2, @"casa\morsetto\b.stl"); });
        app.Library.SelectedCard = Card(app, app.Temp.Library2);
        await Wpf.WaitUntilAsync(() => Card(app, app.Temp.Library2).Thumbnail is not null);
        var (root, away) = (app.Temp.Library2, Path.Combine(app.Temp.Root, "scollegata"));
        // Il sorvegliante tiene aperta la cartella: la si può spostare solo quando non è in lettura.
        await app.Library.RunExclusiveAsync(async () =>
        {
            for (var i = 0; ; i++)
                try { Directory.Move(root, away); break; }
                catch (IOException) when (i < 100) { await Task.Delay(50); }
        });
        await app.Library.RefreshAsync();
        var gone = app.Library.Cards.Single(c => c.Project.Name == "morsetto");
        Assert.False(gone.IsAvailable);
        Assert.Contains("cartella non disponibile", gone.FullName);
        Assert.Contains("non disponibili", app.Status.Message);
        Assert.False(app.Library.Detail!.IsAvailable);
        Assert.False(app.Library.Detail.DeleteCommand.CanExecute(null));
        Assert.False(app.Library.Detail.OpenSlicerCommand.CanExecute(null));
        await Wpf.WaitUntilAsync(() => app.Library.Detail.Tiles.Count == 4); // le viste già pronte
        app.Library.ReturnCheck = TimeSpan.FromHours(1); // qui la rilettura è a mano
        Assert.False(Directory.Exists(root)); // niente ricrea la cartella
        Assert.Single(app.Index.LoadProjects(root));
        // Anche un avvio senza la cartella la mostra dall'indice.
        using (var again = new LibraryViewModel(app.Settings, app.Index, app.Previews, new(), app.Inbox, app.Reorganizer, app.Temp.Paths, new SlicerViewModel(app.Settings, app.Status), app.Status))
        {
            await again.StartAsync();
            Assert.Equal([true, false], again.Cards.Select(c => c.IsAvailable));
        }
        Directory.Move(away, root);
        await app.Library.RefreshAsync();
        Assert.All(app.Library.Cards, c => Assert.True(c.IsAvailable));
        Assert.True(app.Library.Detail!.IsAvailable);
        Assert.True(app.Library.Detail.DeleteCommand.CanExecute(null));
    });

    [Fact]
    public Task Import_uses_a_connected_folder_when_the_first_is_missing() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = new AppHarness();
        app.Settings.Update(s => s with { LibraryRoots = [Path.Combine(app.Temp.Root, "manca"), app.Temp.Library2] });
        await app.OpenAsync();
        IReadOnlyList<string>? choices = null;
        ImportDialog.ShowHook = d => { choices = d.Selected[0].RootChoices; return true; };
        await app.Library.ImportAsync([app.Temp.AddModelIn(app.Temp.Root, @"esterno\pezzo.stl")]);
        Assert.Equal([app.Temp.Library2], choices!);
        Assert.Single(app.Library.Cards);
        Assert.False(Directory.Exists(Path.Combine(app.Temp.Root, "manca")));
    });

    [Fact]
    public Task Duplicates_are_flagged_by_source_and_by_model_content() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = await OpenTwoAsync(t =>
        {
            t.AddModel(@"casa\gancio\a.stl");
            t.AddModelIn(t.Library2, @"casa\uncino\altro_nome.stl"); // stesso contenuto, nome diverso
        });
        await Wpf.WaitUntilAsync(() => app.Library.Cards.All(c => c.Duplicates.Count == 1));
        Assert.Contains("già presente in «library2»", Card(app, app.Temp.Library).DuplicateLabel);
        // Con una sola cartella la segnalazione sparisce.
        await app.Library.RemoveRootCommand.ExecuteAsync(app.Temp.Library2);
        await Wpf.WaitUntilAsync(() => app.Library.Cards.Single().Duplicates.Count == 0);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Unify_adds_missing_files_to_the_kept_copy_and_recycles_the_other(bool keepOpen) => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks();
        UnifyDialog.ShowHook = d => { Assert.Equal(2, d.Choices.Count); d.Choices[0].Keep = keepOpen; d.Choices[1].Keep = !keepOpen; return true; };
        using var app = await OpenTwoAsync(t =>
        {
            foreach (var (root, extra) in new[] { (t.Library, "uno.txt"), (t.Library2, "due.txt") })
            {
                t.AddModelIn(root, @"casa\gancio\files\a.stl");
                t.AddTextIn(root, $@"casa\gancio\docs\{extra}", extra);
                t.AddTextIn(root, @"casa\gancio\.3dhelper\project.json", Thing);
            }
        });
        app.Library.SelectedCard = Card(app, app.Temp.Library);
        await Wpf.WaitUntilAsync(() => app.Library.Detail!.Copies.Count == 1);
        var before = Both(app);
        var (kept, gone) = keepOpen ? (app.Temp.Library, app.Temp.Library2) : (app.Temp.Library2, app.Temp.Library);
        await app.Library.Detail!.UnifyCommand.ExecuteAsync(null);
        Assert.Equal(["a.stl", "due.txt", "project.json", "uno.txt"], Directory.EnumerateFiles(Path.Combine(kept, @"casa\gancio"), "*", SearchOption.AllDirectories).Select(Path.GetFileName).Order());
        Assert.False(Directory.Exists(Path.Combine(gone, @"casa\gancio")));
        Assert.True(File.Exists(Path.Combine(app.Temp.Root, @"cestino\gancio\files\a.stl")));
        Assert.Equal(kept, app.Library.Detail!.Project.Root);
        Assert.Equal(kept, Assert.Single(app.Library.Cards).Project.Root);
        // Annullare riporta entrambe le cartelle com'erano, date e contenuti compresi.
        Assert.NotNull(app.Library.Detail.Unified);
        await app.Library.Detail.UndoUnifyCommand.ExecuteAsync(null);
        Assert.Contains("Annulla unificazione", hooks.Asks);
        Assert.False(app.Status.IsProblem, app.Status.Message);
        Assert.Equal(WithoutMetadataDate(before), WithoutMetadataDate(Both(app)));
        Assert.Equal(2, app.Library.Cards.Count);
        Assert.Null(app.Library.Detail!.Unified);
    });

    [Fact]
    public Task Cancelled_unify_changes_nothing() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = await OpenTwoAsync(t => { t.AddModel(@"casa\gancio\a.stl"); t.AddModelIn(t.Library2, @"casa\gancio\a.stl"); });
        app.Library.SelectedCard = Card(app, app.Temp.Library);
        await Wpf.WaitUntilAsync(() => app.Library.Detail!.Copies.Count == 1);
        UnifyDialog.ShowHook = _ => false;
        await app.Library.Detail!.UnifyCommand.ExecuteAsync(null);
        Assert.Equal(2, app.Library.Cards.Count);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(app.Temp.Root, "cestino")));
    });

    [Fact]
    public Task Failed_recycling_is_reported_and_keeps_the_other_copy() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(true);
        using var app = await OpenTwoAsync(t => { t.AddModel(@"casa\gancio\a.stl"); t.AddModelIn(t.Library2, @"casa\gancio\a.stl"); });
        app.Library.HasRecycleBin = _ => false;
        await app.Library.UnifyAsync(Card(app, app.Temp.Library).Project, [Card(app, app.Temp.Library2).Project]);
        Assert.Contains("senza Cestino", app.Status.Message);
        Assert.Equal(2, app.Library.Cards.Count);
        app.Library.HasRecycleBin = _ => true;
        app.Library.Recycle = _ => throw new IOException("Cestino non disponibile");
        await app.Library.UnifyAsync(Card(app, app.Temp.Library).Project, [Card(app, app.Temp.Library2).Project]);
        Assert.True(app.Status.IsProblem);
        Assert.Contains("Cestino non disponibile", app.Status.Message);
        Assert.Equal(2, app.Library.Cards.Count);
        await app.Library.DeleteProjectAsync(Card(app, app.Temp.Library).Project, permanent: false);
        Assert.Contains("Cestino non disponibile", app.Status.Message); // mai «Spostato nel Cestino» se non è vero
    });

    private static string[] Both(AppHarness app) => [.. TempFolder.Snapshot(app.Temp.Library), .. TempFolder.Snapshot(app.Temp.Library2)];

    private static string[] WithoutMetadataDate(IEnumerable<string> lines) =>
        [.. lines.Select(l => l.Contains("project.json") ? string.Join(' ', l.Split(' ').Where((_, i) => i != 3)) : l)];

    [Fact]
    public Task Three_copies_are_unified_and_restored_together() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks();
        using var app = await OpenTwoAsync(t =>
        {
            t.AddModelIn(t.Library, @"uno\a.stl");
            t.AddModelIn(t.Library2, @"due\a.stl");
            t.AddTextIn(t.Library2, @"due\due.txt", "due");
            t.AddModelIn(Path.Combine(t.Root, "library3"), @"tre\a.stl");
            t.AddTextIn(Path.Combine(t.Root, "library3"), @"tre\tre.txt", "tre");
        });
        hooks.AnswerFor = title => title == "Metti in ordine la cartella" ? null : true;
        await app.Library.AdoptRootAsync(Path.Combine(app.Temp.Root, "library3"));
        app.Library.SelectedCard = Card(app, app.Temp.Library);
        await Wpf.WaitUntilAsync(() => app.Library.Detail!.Copies.Count == 2);
        Assert.Contains("1 altra copia", app.Library.Detail!.DuplicateText);
        UnifyDialog.ShowHook = d => { Assert.Equal(2, d.Others.Count); return true; };
        await app.Library.Detail.UnifyCommand.ExecuteAsync(null);
        Assert.Single(app.Library.Cards);
        var texts = () => Directory.EnumerateFiles(Path.Combine(app.Temp.Library, "uno"), "*.txt", SearchOption.AllDirectories).Select(Path.GetFileName).Order();
        Assert.Equal(["due.txt", "tre.txt"], texts());
        await app.Library.Detail!.UndoUnifyCommand.ExecuteAsync(null);
        Assert.Equal(3, app.Library.Cards.Count);
        Assert.Empty(texts());
    });

    [Fact]
    public Task Undo_changes_nothing_when_the_copy_left_the_bin_and_keeps_edited_files() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks();
        using var app = await OpenTwoAsync(t => { t.AddModel(@"uno\a.stl"); t.AddModelIn(t.Library2, @"due\a.stl"); t.AddTextIn(t.Library2, @"due\due.txt"); });
        await app.Library.UnifyAsync(Card(app, app.Temp.Library).Project, [Card(app, app.Temp.Library2).Project]);
        app.Library.SelectedCard = app.Library.Cards.Single();
        var added = Directory.EnumerateFiles(Path.Combine(app.Temp.Library, "uno"), "due.txt", SearchOption.AllDirectories).Single();
        var find = app.Library.FindRecycled;
        app.Library.FindRecycled = _ => null;
        await app.Library.Detail!.UndoUnifyCommand.ExecuteAsync(null);
        Assert.Contains("non è più nel Cestino", app.Status.Message);
        Assert.True(File.Exists(added));
        app.Library.FindRecycled = find;
        File.WriteAllText(added, "modificato a mano");
        await app.Library.Detail!.UndoUnifyCommand.ExecuteAsync(null);
        Assert.Equal("modificato a mano", File.ReadAllText(added));
        Assert.Contains("Elementi lasciati com'erano", hooks.Problems);
        Assert.Equal(2, app.Library.Cards.Count);
    });

    private static async Task ImportAsync(AppHarness app, string source)
    {
        ImportDialog.ShowHook = d => { d.Recycle.IsChecked = true; return true; };
        await app.Library.ImportAsync([source]);
        Assert.False(app.Status.IsProblem, app.Status.Message);
        app.Library.SelectedCard = app.Library.Cards.Single(c => c.Project.Name.StartsWith("gancio", StringComparison.OrdinalIgnoreCase));
    }

    private static string MakeZip(AppHarness app, string name, string entry, byte[] data)
    {
        var path = Path.Combine(app.Temp.Root, name);
        using var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create);
        using var stream = zip.CreateEntry(entry).Open();
        stream.Write(data);
        return path;
    }

    [Fact]
    public Task An_import_is_undone_and_the_original_comes_back() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks();
        using var app = await OpenTwoAsync(_ => { });
        var zip = MakeZip(app, "gancio.zip", "a.stl", Shapes.BinaryStl(Shapes.Box(1, 2, 3)));
        await ImportAsync(app, zip);
        Assert.False(File.Exists(zip));
        Assert.Equal("Annulla importazione…", app.Library.Detail!.UndoLabel);
        // Senza l'originale nel Cestino non cambia nulla.
        var find = app.Library.FindRecycled;
        app.Library.FindRecycled = _ => null;
        await app.Library.Detail.UndoUnifyCommand.ExecuteAsync(null);
        Assert.Contains("L'originale non è più nel Cestino", app.Status.Message);
        Assert.Single(app.Library.Cards);
        app.Library.FindRecycled = find;
        app.Library.HasRecycleBin = _ => false;
        await app.Library.Detail!.UndoUnifyCommand.ExecuteAsync(null);
        Assert.Contains("senza Cestino", app.Status.Message);
        app.Library.HasRecycleBin = _ => true;
        await app.Library.Detail!.UndoUnifyCommand.ExecuteAsync(null);
        Assert.Contains("Annulla importazione", hooks.Asks);
        Assert.Contains("Importazione annullata", app.Status.Message);
        Assert.Empty(app.Library.Cards);
        Assert.Null(app.Library.Detail);
        Assert.True(File.Exists(zip));
    });

    [Fact]
    public Task Undoing_an_import_keeps_what_changed_later() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks();
        using var app = await OpenTwoAsync(_ => { });
        await ImportAsync(app, MakeZip(app, "gancio.zip", "a.stl", Shapes.BinaryStl(Shapes.Box(1, 2, 3))));
        var folder = app.Library.Detail!.Folder;
        File.WriteAllText(Path.Combine(folder, "appunti.txt"), "miei");
        await app.Library.Detail.UndoUnifyCommand.ExecuteAsync(null);
        Assert.Contains("Elementi lasciati com'erano", hooks.Problems);
        Assert.Equal("miei", File.ReadAllText(Path.Combine(folder, "appunti.txt")));
        Assert.Empty(Directory.EnumerateFiles(folder, "*.stl", SearchOption.AllDirectories));
    });

    [Fact]
    public Task Undoing_an_addition_removes_only_the_added_files() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks();
        using var app = await OpenTwoAsync(_ => { });
        await ImportAsync(app, MakeZip(app, "gancio - 1234567.zip", "a.stl", Shapes.BinaryStl(Shapes.Box(1, 2, 3))));
        var before = TempFolder.Snapshot(app.Temp.Library);
        var more = MakeZip(app, "gancio - 1234567 (1).zip", "b.stl", Shapes.BinaryStl(Shapes.Box(4, 5, 6)));
        await ImportAsync(app, more);
        Assert.Equal(2, app.Library.Detail!.Models.Count);
        Assert.StartsWith("File aggiunti", app.Library.Detail.UnifiedText);
        await app.Library.Detail.UndoUnifyCommand.ExecuteAsync(null);
        Assert.Equal(before, TempFolder.Snapshot(app.Temp.Library));
        Assert.True(File.Exists(more));
        // Resta annullabile anche la prima importazione.
        Assert.StartsWith("Importato", app.Library.Detail!.UnifiedText);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task A_returning_folder_is_read_by_itself_and_offers_the_missed_rename(bool accept) => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(accept);
        using var app = await OpenTwoAsync(t => { t.AddModel(@"mie\gancio\a.stl"); t.AddModelIn(t.Library2, @"mie\morsetto\b.stl"); });
        var (root, away) = (app.Temp.Library2, Path.Combine(app.Temp.Root, "scollegata"));
        app.Library.StopPreviews();
        await app.Library.RunExclusiveAsync(async () =>
        {
            for (var i = 0; ; i++)
                try { Directory.Move(root, away); break; }
                catch (IOException) when (i < 100) { await Task.Delay(50); }
        });
        await app.Library.RefreshAsync();
        app.Library.SelectNode(Wpf.CategoryNode(app.Library, "mie"));
        CategoryDialog.ShowHook = d => { d.Input.Text = "nuove"; return true; };
        await app.Library.RenameCategoryCommand.ExecuteAsync(null);
        Assert.Contains("verrà proposta al suo ritorno", app.Status.Message);
        Assert.Equal(new PendingRename(root, "mie", "nuove"), Assert.Single(app.Settings.Current.PendingRenames));
        Directory.Move(away, root);
        await Wpf.WaitUntilAsync(() => app.Library.Cards.All(c => c.IsAvailable) && app.Settings.Current.PendingRenames.Count == 0); // nessuna rilettura a mano
        Assert.Contains("Completare la rinomina", hooks.Asks);
        await Wpf.WaitUntilAsync(() => Directory.Exists(Path.Combine(root, accept ? "nuove" : "mie", "morsetto")));
        Assert.Equal(!accept, Directory.Exists(Path.Combine(root, "mie")));
        if (accept) await Wpf.WaitUntilAsync(() => Wpf.CategoryNode(app.Library, "nuove").Count == 2);
    });

    /// <summary>L'unica prova col Cestino vero: una cartella piccola che torna subito al suo posto.</summary>
    [Fact]
    public void A_recycled_folder_is_found_and_restored()
    {
        using var temp = new TempFolder();
        temp.AddText(@"prova\dentro\a.txt", "contenuto");
        var folder = Path.Combine(temp.Library, "prova");
        Assert.Null(RecycleBin.Find(folder));
        RecycleBin.Send(folder);
        Assert.False(Directory.Exists(folder));
        var found = RecycleBin.Find(folder);
        Assert.NotNull(found);
        RecycleBin.Restore(found, folder);
        Assert.Equal("contenuto", File.ReadAllText(Path.Combine(folder, @"dentro\a.txt")));
        Assert.Null(RecycleBin.Find(folder));
    }

    [Fact]
    public Task Deleting_the_last_model_keeps_the_project_with_its_other_files() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(true);
        using var app = await OpenTwoAsync(t => { t.AddModel(@"casa\gancio\a.stl"); t.AddText(@"casa\gancio\foto.jpg"); });
        app.Library.SelectedCard = app.Library.Cards[0];
        await app.Library.Detail!.DeleteFileCommand.ExecuteAsync(app.Library.Detail.Models[0]);
        Assert.Equal(["Eliminare il file"], hooks.Asks);
        Assert.True(File.Exists(Path.Combine(app.Temp.Root, @"cestino\a.stl")));
        var project = Assert.Single(app.Library.Cards).Project;
        Assert.Equal(("gancio", "casa", "foto.jpg"), (project.Name, project.Category, Assert.Single(project.Files).RelativePath));
        Assert.Contains("Spostato nel Cestino: a.stl", app.Status.Message);
        // Resta un solo file: eliminarlo riguarda il progetto, e lo chiede.
        await app.Library.Detail!.DeleteFileCommand.ExecuteAsync(project.Files[0]);
        Assert.Equal("Eliminare il progetto", hooks.Asks[^1]);
        Assert.False(app.Status.IsProblem, app.Status.Message);
        Assert.Empty(app.Library.Cards);
    });

    [Fact]
    public Task File_changes_wait_for_the_reads_of_the_open_project() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks();
        using var app = await OpenTwoAsync(t => t.AddModel(@"casa\gancio\a.stl"));
        app.Library.SelectedCard = app.Library.Cards[0];
        var reading = app.Library.Detail!.Reading;
        Assert.False(reading.IsCompleted);
        await app.Library.RunExclusiveAsync(() => { Assert.True(reading.IsCompleted); return Task.CompletedTask; });
    });

    [Fact]
    public Task Permanent_file_delete_needs_the_second_confirmation() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks();
        using var app = await OpenTwoAsync(t => { t.AddModel(@"casa\gancio\a.stl"); t.AddModel(@"casa\gancio\b.stl"); });
        app.Library.SelectedCard = app.Library.Cards[0];
        bool? confirm = null;
        hooks.AnswerFor = title => title == "Eliminare il file" ? false : confirm;
        await app.Library.Detail!.DeleteFileCommand.ExecuteAsync(app.Library.Detail.Models[0]);
        Assert.Equal(2, app.Library.Cards[0].ModelCount);
        confirm = true;
        await app.Library.Detail!.DeleteFileCommand.ExecuteAsync(app.Library.Detail.Models[0]);
        Assert.Equal(["b"], app.Library.Detail!.Variants.Select(v => v.Name));
        Assert.False(File.Exists(Path.Combine(app.Temp.Library, @"casa\gancio\a.stl")));
    });

    [Fact]
    public Task Without_a_recycle_bin_deletion_is_only_permanent() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks();
        using var app = await OpenTwoAsync(t => { t.AddModel(@"casa\gancio\a.stl"); t.AddModel(@"casa\gancio\b.stl"); });
        app.Library.HasRecycleBin = _ => false;
        app.Library.Recycle = _ => Assert.Fail("Il Cestino non va usato");
        var asked = new List<(string Title, string Yes, string? No)>();
        bool? second = null;
        MessageDialog.AskHook = (title, _, yes, no) => { asked.Add((title, yes, no)); return title == "Elimina definitivamente" ? second : true; };
        app.Library.SelectedCard = app.Library.Cards[0];
        // Senza la seconda conferma non cambia nulla.
        await app.Library.Detail!.DeleteFileCommand.ExecuteAsync(app.Library.Detail.Models[0]);
        await app.Library.Detail!.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(["Eliminare il file", "Elimina definitivamente", "Eliminare il progetto", "Elimina definitivamente"], asked.Select(a => a.Title));
        Assert.All(asked, a => Assert.Equal(("Elimina definitivamente", null), (a.Yes, a.No)));
        Assert.Equal(2, app.Library.Cards[0].ModelCount);
        second = true;
        await app.Library.Detail!.DeleteFileCommand.ExecuteAsync(app.Library.Detail.Models[0]);
        Assert.Contains("Eliminato definitivamente: a.stl", app.Status.Message);
        // Anche se qualcuno chiedesse il Cestino, il file resta.
        await app.Library.DeleteProjectAsync(app.Library.Cards[0].Project, permanent: false);
        Assert.Contains("non ha il Cestino", app.Status.Message);
        Assert.True(File.Exists(Path.Combine(app.Temp.Library, @"casa\gancio\b.stl")));
        app.Library.SelectedCard = app.Library.Cards[0];
        await app.Library.Detail!.DeleteCommand.ExecuteAsync(null);
        Assert.Empty(app.Library.Cards);
    });

    [Fact]
    public Task Without_a_recycle_bin_an_import_leaves_the_original() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks();
        using var app = await OpenTwoAsync(_ => { });
        var zip = MakeZip(app, "gancio.zip", "a.stl", Shapes.BinaryStl(Shapes.Box(1, 2, 3)));
        app.Library.HasRecycleBin = path => path != zip;
        app.Library.Recycle = _ => Assert.Fail("Il Cestino non va usato");
        await ImportAsync(app, zip);
        Assert.True(File.Exists(zip));
        Assert.Contains("Importato: ", app.Status.Message);
        Assert.Contains("L'originale resta al suo posto", app.Status.Message);
        Assert.Empty(app.Library.Detail!.Unified!.Recycled);
    });

    [Fact]
    public Task Deleting_a_project_keeps_the_projects_inside_it() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks();
        hooks.AnswerFor = title => title != "Eliminare il progetto";
        using var app = await OpenTwoAsync(t =>
        {
            t.AddModel(@"kit\a.stl");
            t.AddText(@"kit\.3dhelper\project.json", """{"Name": "Kit"}""");
            t.AddModel(@"kit\pezzo\b.stl");
            t.AddText(@"kit\pezzo\.3dhelper\project.json", """{"Name": "Pezzo"}""");
        });
        app.Library.SelectedCard = app.Library.Cards.Single(c => c.Project.Name == "Kit");
        await app.Library.Detail!.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(["Pezzo"], app.Library.Cards.Select(c => c.Project.Name));
        Assert.True(File.Exists(Path.Combine(app.Temp.Library, @"kit\pezzo\b.stl")));
    });
}
