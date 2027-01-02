using ThreeDHelper.Ui.ViewModels;
using ThreeDHelper.Ui.Views;

namespace ThreeDHelper.Tests;

/// <summary>Più cartelle indipendenti, unificate nella libreria: identità, adozione, filtro, riordino e import.</summary>
public class MultiRootTests
{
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
        Assert.Contains(app.Temp.Library2, app.Settings.Current.LibraryRoots);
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
        Assert.Equal([app.Temp.Library], app.Settings.Current.LibraryRoots);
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
