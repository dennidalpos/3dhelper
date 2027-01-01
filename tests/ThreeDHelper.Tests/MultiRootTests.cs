using ThreeDHelper.Infrastructure;
using ThreeDHelper.Ui.ViewModels;
using ThreeDHelper.Ui.Views;

namespace ThreeDHelper.Tests;

/// <summary>Più cartelle indipendenti, unificate nella libreria: identità, adozione, filtro, riordino e import.</summary>
public class MultiRootTests
{
    [Fact]
    public void Old_single_folder_setting_migrates()
    {
        using var temp = new TempFolder();
        File.WriteAllText(temp.Paths.Settings, $$"""{"LibraryRoot": {{System.Text.Json.JsonSerializer.Serialize(temp.Library)}}}""");
        var settings = new SettingsStore(temp.Paths);
        Assert.Equal([temp.Library], settings.Current.LibraryRoots);
        Assert.Null(settings.Current.LibraryRoot);
    }

    [Fact]
    public Task Two_roots_are_shown_together() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(null);
        app.Temp.AddModel(@"casa\gancio\a.stl");
        app.Temp.AddModelIn(app.Temp.Library2, @"casa\morsetto\b.stl");
        await app.OpenAsync();
        await app.Library.AdoptRootAsync(app.Temp.Library2);
        Assert.Equal(2, app.Library.Roots.Count);
        Assert.Equal(2, app.Library.Cards.Count);
        Assert.Equal(2, Wpf.CategoryNode(app.Library, "casa").Count);
        Assert.Contains(app.Temp.Library2, app.Settings.Current.LibraryRoots!);
        Assert.True(app.Library.HasManyRoots);
    });

    [Fact]
    public Task Same_relative_path_in_two_roots_stays_distinct() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(null);
        app.Temp.AddModel(@"casa\gancio\a.stl");
        app.Temp.AddModelIn(app.Temp.Library2, @"casa\gancio\a.stl");
        await app.OpenAsync();
        await app.Library.AdoptRootAsync(app.Temp.Library2);
        Assert.Equal(2, app.Library.Cards.Count);
        var second = app.Library.Cards.First(c => c.Project.Root == app.Temp.Library2);
        app.Library.SelectedCard = second;
        Assert.Equal(Path.Combine(app.Temp.Library2, @"casa\gancio"), app.Library.Detail!.Folder);
        // Anche dall'albero: due nodi progetto con lo stesso nome sotto la stessa categoria.
        var nodes = Wpf.CategoryNode(app.Library, "casa").Children.Where(n => n.Kind == NodeKind.Project).ToList();
        Assert.Equal(2, nodes.Count);
        app.Library.SelectNode(nodes.First(n => n.Root == app.Temp.Library));
        await Wpf.WaitUntilAsync(() => app.Library.Detail?.Folder == Path.Combine(app.Temp.Library, @"casa\gancio"));
    });

    [Fact]
    public Task Removing_a_root_keeps_files_and_the_other_cards() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(null);
        app.Temp.AddModel(@"casa\gancio\a.stl");
        app.Temp.AddModelIn(app.Temp.Library2, @"casa\morsetto\b.stl");
        await app.OpenAsync();
        await app.Library.AdoptRootAsync(app.Temp.Library2);
        await app.Library.RemoveRootCommand.ExecuteAsync(app.Temp.Library2);
        Assert.Equal([app.Temp.Library], app.Library.Roots);
        Assert.Equal(["gancio"], app.Library.Cards.Select(c => c.Project.Name));
        Assert.True(File.Exists(Path.Combine(app.Temp.Library2, @"casa\morsetto\b.stl")));
        Assert.Equal([app.Temp.Library], app.Settings.Current.LibraryRoots!);
    });

    [Fact]
    public Task Adoption_proposes_normalization_without_touching_files() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(true);
        app.Temp.AddModelIn(app.Temp.Library2, @"Gancio\a.stl");
        await app.OpenAsync();
        string? handed = null;
        app.Library.ShowReorganize = r => handed = r;
        await app.Library.AdoptRootAsync(app.Temp.Library2);
        Assert.Contains("Metti in ordine la cartella", hooks.Asks);
        Assert.Equal(app.Temp.Library2, handed);
        Assert.True(Directory.Exists(Path.Combine(app.Temp.Library2, "Gancio")));
    });

    [Fact]
    public Task Nested_folders_are_rejected() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(null);
        app.Temp.AddModel(@"casa\gancio\a.stl");
        await app.OpenAsync();
        await app.Library.AdoptRootAsync(app.Temp.Root);
        Assert.Contains("contiene già", app.Status.Message);
        await app.Library.AdoptRootAsync(Path.Combine(app.Temp.Library, "casa"));
        Assert.Contains("già dentro", app.Status.Message);
        await app.Library.AdoptRootAsync(app.Temp.Library);
        Assert.Contains("già parte", app.Status.Message);
        Assert.Single(app.Library.Roots);
    });

    [Fact]
    public Task Import_goes_to_the_chosen_root() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(null);
        await app.OpenAsync();
        await app.Library.AdoptRootAsync(app.Temp.Library2);
        var source = app.Temp.AddModelIn(app.Temp.Root, @"esterno\pezzo.stl");
        ImportDialog.ShowHook = d =>
        {
            Assert.True(d.Selected.All(i => i.CanChooseRoot));
            foreach (var item in d.Selected) item.Root = app.Temp.Library2;
            return true;
        };
        await app.Library.ImportAsync([source]);
        await Wpf.WaitUntilAsync(() => app.Library.Cards.Any(c => c.Project.Root == app.Temp.Library2));
        Assert.True(Directory.EnumerateFiles(app.Temp.Library2, "*.stl", SearchOption.AllDirectories).Any());
        Assert.Empty(Directory.EnumerateFiles(app.Temp.Library, "*.stl", SearchOption.AllDirectories));
        Assert.True(File.Exists(source)); // l'originale scelto a mano resta
    });

    [Fact]
    public Task Root_filter_shows_only_that_folder() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(null);
        app.Temp.AddModel(@"casa\gancio\a.stl");
        app.Temp.AddModelIn(app.Temp.Library2, @"casa\morsetto\b.stl");
        await app.OpenAsync();
        await app.Library.AdoptRootAsync(app.Temp.Library2);
        app.Library.RootFilter = app.Temp.Library2;
        Assert.Equal(["morsetto"], app.Library.View.Cast<ProjectCard>().Select(c => c.Project.Name));
        app.Library.RootFilter = "";
        Assert.Equal(2, app.Library.View.Cast<object>().Count());
    });

    [Fact]
    public Task Reorganize_is_scoped_to_the_selected_root() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(null);
        app.Temp.AddModel(@"Gancio\a.stl");
        app.Temp.AddModelIn(app.Temp.Library2, @"Morsetto\b.stl");
        await app.OpenAsync();
        await app.Library.AdoptRootAsync(app.Temp.Library2);
        app.Reorganize.SelectedRoot = app.Temp.Library2;
        await app.Reorganize.ComputeCommand.ExecuteAsync(null);
        Assert.True(app.Reorganize.HasRows);
        Assert.All(app.Reorganize.Rows, r => Assert.StartsWith("Morsetto", r.From));
        hooks.Answer = true;
        await app.Reorganize.ApplyCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => !Directory.Exists(Path.Combine(app.Temp.Library2, "Morsetto")));
        Assert.True(Directory.Exists(Path.Combine(app.Temp.Library, "Gancio")));
    });

    [Fact]
    public Task Unavailable_root_does_not_block_the_others() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(null);
        var missing = Path.Combine(app.Temp.Root, "non-esiste");
        app.Settings.Update(s => s with { LibraryRoots = [app.Temp.Library, missing] });
        app.Temp.AddModel(@"casa\gancio\a.stl");
        await app.OpenAsync();
        Assert.Single(app.Library.Cards);
        Assert.True(app.Status.IsProblem);
        Assert.Contains("non disponibili", app.Status.Message);
    });

    [Fact]
    public Task Category_rename_applies_to_every_root() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(true);
        app.Temp.AddModel(@"mie\gancio\a.stl");
        app.Temp.AddModelIn(app.Temp.Library2, @"mie\morsetto\b.stl");
        await app.OpenAsync();
        await app.Library.AdoptRootAsync(app.Temp.Library2);
        app.Library.SelectNode(Wpf.CategoryNode(app.Library, "mie"));
        CategoryDialog.ShowHook = d => { d.Input.Text = "nuove"; return true; };
        await app.Library.RenameCategoryCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => Directory.Exists(Path.Combine(app.Temp.Library2, "nuove")));
        Assert.True(Directory.Exists(Path.Combine(app.Temp.Library, "nuove")));
        Assert.False(Directory.Exists(Path.Combine(app.Temp.Library, "mie")));
        Assert.False(Directory.Exists(Path.Combine(app.Temp.Library2, "mie")));
        Assert.Equal(2, Wpf.CategoryNode(app.Library, "nuove").Count);
    });
}

/// <summary>Eliminazione di progetti: Cestino o definitiva, sempre con conferma esplicita.</summary>
public class DeleteTests
{
    private static void AnswerDelete(DialogHooks hooks, bool? choice, bool? confirm) =>
        hooks.AnswerFor = title => title == "Eliminare il progetto" ? choice : confirm;

    [Fact]
    public Task Permanent_delete_removes_the_folder_and_the_card() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        AnswerDelete(hooks, choice: false, confirm: true);
        app.Temp.AddModel(@"casa\gancio\a.stl");
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards[0];
        await app.Library.Detail!.DeleteCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => app.Library.Cards.Count == 0);
        Assert.False(Directory.Exists(Path.Combine(app.Temp.Library, @"casa\gancio")));
        Assert.True(Directory.Exists(Path.Combine(app.Temp.Library, "casa"))); // la categoria resta
        Assert.Null(app.Library.Detail);
        Assert.Contains("Eliminato definitivamente", app.Status.Message);
        Assert.Equal(["Eliminare il progetto", "Elimina definitivamente"], hooks.Asks);
    });

    [Fact]
    public Task Cancelled_delete_keeps_everything() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        AnswerDelete(hooks, choice: null, confirm: true);
        app.Temp.AddModel(@"casa\gancio\a.stl");
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards[0];
        await app.Library.Detail!.DeleteCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(app.Temp.Library, @"casa\gancio\a.stl")));
        Assert.Single(app.Library.Cards);
        Assert.Single(hooks.Asks);
    });

    [Fact]
    public Task The_second_confirmation_can_be_cancelled() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        AnswerDelete(hooks, choice: false, confirm: null);
        app.Temp.AddModel(@"casa\gancio\a.stl");
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards[0];
        await app.Library.Detail!.DeleteCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(app.Temp.Library, @"casa\gancio\a.stl")));
        Assert.Equal(["Eliminare il progetto", "Elimina definitivamente"], hooks.Asks);
    });

    [Fact]
    public Task Deleting_loose_files_keeps_the_folder_and_other_projects() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        AnswerDelete(hooks, choice: false, confirm: true);
        app.Temp.AddModel(@"gancio\a.stl");
        app.Temp.AddModel("sciolto.stl");
        await app.OpenAsync();
        var loose = app.Library.Cards.First(c => c.Project.IsLoose);
        app.Library.SelectedCard = loose;
        await app.Library.Detail!.DeleteCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => !File.Exists(Path.Combine(app.Temp.Library, "sciolto.stl")));
        Assert.True(Directory.Exists(app.Temp.Library));
        Assert.True(File.Exists(Path.Combine(app.Temp.Library, @"gancio\a.stl")));
        Assert.Equal(["gancio"], app.Library.Cards.Select(c => c.Project.Name));
    });

    [Fact]
    public Task Deleting_varie_keeps_child_projects() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        AnswerDelete(hooks, choice: false, confirm: true);
        app.Temp.AddModel(@"misc\sciolto.stl");
        app.Temp.AddModel(@"misc\sub\b.stl");
        await app.OpenAsync();
        var varie = app.Library.Cards.First(c => c.Project is { IsLoose: true, RelativePath.Length: > 0 });
        app.Library.SelectedCard = varie;
        await app.Library.Detail!.DeleteCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => !File.Exists(Path.Combine(app.Temp.Library, @"misc\sciolto.stl")));
        Assert.True(File.Exists(Path.Combine(app.Temp.Library, @"misc\sub\b.stl")));
        Assert.Equal(["sub"], app.Library.Cards.Select(c => c.Project.Name));
    });
}
