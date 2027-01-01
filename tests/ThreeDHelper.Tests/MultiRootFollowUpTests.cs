using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Library;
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
    private static Dictionary<string, IReadOnlyList<Project>> Find(params Project[] projects) => DuplicateFinder.Find(projects, (_, f) => f.RelativePath == "?" ? null : f.RelativePath);

    [Fact]
    public void Same_source_matches_across_roots_only()
    {
        var (a, b, c) = (Make("A", "x", "https://www.thingiverse.com/thing:12", "1"), Make("B", "y", "http://thingiverse.com/thing:12/files", "2"), Make("A", "z", "https://www.thingiverse.com/thing:12", "3"));
        var found = Find(a, b, c);
        Assert.Equal([b], found[DuplicateFinder.Key(a)]);
        Assert.Equal([a, c], found[DuplicateFinder.Key(b)]);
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
        using var hooks = new DialogHooks(keepOpen);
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
        await Wpf.WaitUntilAsync(() => app.Library.Detail!.Duplicate is not null);
        var (kept, gone) = keepOpen ? (app.Temp.Library, app.Temp.Library2) : (app.Temp.Library2, app.Temp.Library);
        await app.Library.Detail!.UnifyCommand.ExecuteAsync(null);
        Assert.Contains("Unificare il progetto", hooks.Asks);
        Assert.Equal(["a.stl", "due.txt", "project.json", "uno.txt"], Directory.EnumerateFiles(Path.Combine(kept, @"casa\gancio"), "*", SearchOption.AllDirectories).Select(Path.GetFileName).Order());
        Assert.False(Directory.Exists(Path.Combine(gone, @"casa\gancio")));
        Assert.True(File.Exists(Path.Combine(app.Temp.Root, @"cestino\gancio\files\a.stl")));
        Assert.Equal(kept, app.Library.Detail!.Project.Root);
        Assert.Equal(kept, Assert.Single(app.Library.Cards).Project.Root);
    });

    [Fact]
    public Task Cancelled_unify_changes_nothing() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = await OpenTwoAsync(t => { t.AddModel(@"casa\gancio\a.stl"); t.AddModelIn(t.Library2, @"casa\gancio\a.stl"); });
        app.Library.SelectedCard = Card(app, app.Temp.Library);
        await Wpf.WaitUntilAsync(() => app.Library.Detail!.Duplicate is not null);
        await app.Library.Detail!.UnifyCommand.ExecuteAsync(null);
        Assert.Equal(2, app.Library.Cards.Count);
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(app.Temp.Root, "cestino")));
    });

    [Fact]
    public Task Failed_recycling_is_reported_and_keeps_the_other_copy() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(true);
        using var app = await OpenTwoAsync(t => { t.AddModel(@"casa\gancio\a.stl"); t.AddModelIn(t.Library2, @"casa\gancio\a.stl"); });
        app.Library.Recycle = _ => throw new IOException("Cestino non disponibile");
        await app.Library.UnifyAsync(Card(app, app.Temp.Library).Project, Card(app, app.Temp.Library2).Project);
        Assert.True(app.Status.IsProblem);
        Assert.Contains("Cestino non disponibile", app.Status.Message);
        Assert.Equal(2, app.Library.Cards.Count);
        await app.Library.DeleteProjectAsync(Card(app, app.Temp.Library).Project, permanent: false);
        Assert.Contains("Cestino non disponibile", app.Status.Message); // mai «Spostato nel Cestino» se non è vero
    });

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
        Assert.Empty(app.Library.Cards);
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
