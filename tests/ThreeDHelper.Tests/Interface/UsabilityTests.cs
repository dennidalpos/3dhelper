using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using ThreeDHelper.Ui.Controls;
using ThreeDHelper.Ui.ViewModels;
using ThreeDHelper.Ui.Views;

namespace ThreeDHelper.Tests;

/// <summary>Correzioni dell'audit dell'interfaccia del 2027-01-02.</summary>
public class UsabilityTests
{
    private sealed class Number { public double Value { get; set; } = 100; }

    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var inner in All<T>(child)) yield return inner;
        }
    }

    private static Window Show(FrameworkElement view, double width, double height)
    {
        var window = new Window { Content = view, Width = width, Height = height, Left = -10000, Top = -10000, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    private static string[] Shown(AppHarness app) => [.. app.Library.View.Cast<ProjectCard>().Select(c => c.Title)];

    [Theory]
    [InlineData("12,5", 12.5)]
    [InlineData("12.5", 12.5)]
    [InlineData("0,5", 0.5)]
    [InlineData("-90", -90)]
    [InlineData("12,", 12)]
    public Task Numbers_accept_comma_and_point_and_keep_the_typed_text(string text, double expected) => Wpf.RunAsync(() =>
    {
        var source = new Number();
        var box = new NumberBox();
        box.SetBinding(NumberBox.ValueProperty, new Binding(nameof(Number.Value)) { Source = source });
        Assert.Equal("100", box.Text);
        box.Text = text;
        Assert.Equal((expected, text, false), (source.Value, box.Text, Validation.GetHasError(box)));
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("1.234,5")]
    public Task Invalid_numbers_are_marked_and_not_used(string text) => Wpf.RunAsync(() =>
    {
        var source = new Number();
        var box = new NumberBox();
        box.SetBinding(NumberBox.ValueProperty, new Binding(nameof(Number.Value)) { Source = source });
        box.Text = text;
        Assert.Equal((100.0, true), (source.Value, Validation.GetHasError(box)));
        box.Text = "50";
        Assert.Equal((50.0, false), (source.Value, Validation.GetHasError(box)));
        return Task.CompletedTask;
    });

    [Fact]
    public Task Permanent_deletion_defaults_to_cancel() => Wpf.RunAsync(() =>
    {
        foreach (var danger in new[] { true, false })
        {
            var dialog = new MessageDialog("Titolo", "Testo", "Elimina", null, "Annulla", danger);
            Assert.Equal((!danger, danger, true), (dialog.Yes.IsDefault, dialog.Cancel.IsDefault, dialog.Cancel.IsCancel));
            dialog.Close();
        }
        return Task.CompletedTask;
    });

    [Fact]
    public Task Search_and_panel_fit_the_smallest_window() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = new AppHarness();
        app.Temp.AddModel(@"casa\gancio\a.stl");
        app.Temp.AddModelIn(app.Temp.Library2, @"casa\vite\b.stl");
        await app.OpenAsync();
        await app.Library.AdoptRootAsync(app.Temp.Library2);
        app.Library.SelectedCard = app.Library.Cards[0];
        var view = new LibraryView { DataContext = app.Library };
        var window = Show(view, 980, 480);
        try
        {
            Assert.True(view.Search.ActualWidth > 250, $"ricerca larga {view.Search.ActualWidth}");
            var save = All<Button>(view).Single(b => b.Content as string == "Salva dati");
            var layout = All<DetailView>(view).Single().Layout;
            var bottom = save.TransformToAncestor(layout).Transform(new Point(0, save.ActualHeight)).Y;
            Assert.True(bottom <= layout.ActualHeight, $"Salva dati finisce a {bottom} su {layout.ActualHeight}");
            window.Width = 1600;
            window.UpdateLayout();
            Assert.True(view.Search.ActualWidth > 250);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task Reorganize_always_names_its_folder() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = new AppHarness();
        app.Temp.AddModel(@"casa\gancio\a.stl");
        app.Temp.AddModelIn(app.Temp.Library2, @"casa\vite\b.stl");
        await app.OpenAsync();
        Assert.Equal(app.Temp.Library, app.Reorganize.SelectedRoot);
        await app.Library.AdoptRootAsync(app.Temp.Library2);
        app.Reorganize.SelectedRoot = app.Temp.Library2;
        await app.Library.RemoveRootCommand.ExecuteAsync(app.Temp.Library2);
        Assert.Equal(app.Temp.Library, app.Reorganize.SelectedRoot);
        app.Reorganize.SelectedRoot = null; // come fa la casella quando la voce sparisce
        Assert.Equal(app.Temp.Library, app.Reorganize.SelectedRoot);
    });

    [Fact]
    public Task Show_all_also_clears_the_folder_filter() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = new AppHarness();
        app.Temp.AddModel(@"casa\gancio\a.stl");
        await app.OpenAsync();
        await app.Library.AdoptRootAsync(Directory.CreateDirectory(app.Temp.Library2).FullName);
        app.Library.RootFilter = app.Temp.Library2;
        Assert.True(app.Library.IsFilteredEmpty);
        app.Library.ClearFiltersCommand.Execute(null);
        Assert.Equal(("", false, 1), (app.Library.RootFilter, app.Library.IsFilteredEmpty, Shown(app).Length));
    });

    [Fact]
    public Task Tree_project_shows_its_category_and_is_selected() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = new AppHarness();
        foreach (var name in new[] { @"casa\gancio", @"casa\vite", @"regali\vaso" }) app.Temp.AddModel(name + @"\a.stl");
        await app.OpenAsync();
        app.Library.SearchText = "vaso";
        app.Library.SelectNode(Wpf.CategoryNode(app.Library, "casa").Children.Single(n => n.Kind == NodeKind.Project && n.Path.EndsWith("vite", StringComparison.Ordinal)));
        Assert.Equal(2, Shown(app).Length);
        Assert.Equal(("", @"casa\vite"), (app.Library.SearchText, app.Library.SelectedCard!.Project.RelativePath));
    });

    [Fact]
    public Task Projects_can_be_sorted_and_the_choice_is_kept() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = new AppHarness();
        foreach (var name in new[] { @"casa\zeta", @"regali\alfa", @"casa\media" }) app.Temp.AddModel(name + @"\a.stl");
        File.SetLastWriteTimeUtc(Path.Combine(app.Temp.Library, @"casa\media\a.stl"), DateTime.UtcNow.AddDays(1));
        await app.OpenAsync();
        var byName = Shown(app);
        Assert.Equal(byName.Order(StringComparer.CurrentCultureIgnoreCase), byName);
        app.Library.SelectedCard = app.Library.Cards[0];
        var open = app.Library.Detail;
        app.Library.Sort = app.Library.SortChoices.Single(s => s.Key == "date");
        Assert.Equal(@"casa\media", app.Library.View.Cast<ProjectCard>().First().Project.RelativePath);
        Assert.Same(open, app.Library.Detail);
        app.Library.Sort = app.Library.SortChoices.Single(s => s.Key == "category");
        Assert.Equal(@"regali\alfa", app.Library.View.Cast<ProjectCard>().Last().Project.RelativePath);
        Assert.Equal("category", app.Settings.Current.SortBy);
    });

    [Fact]
    public Task Shortcuts_search_save_and_refresh() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = new AppHarness();
        app.Temp.AddModel(@"casa\gancio\a.stl");
        var online = new OnlineViewModel(app.Library, app.Status, app.Settings, app.Temp.Paths);
        var model = new MainViewModel(app.Status, app.Library, app.Reorganize, online, new SettingsViewModel(app.Temp.Paths, app.Library, new SlicerViewModel(app.Settings, app.Status)));
        var window = new MainWindow(model, app.Settings) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -10000, Top = -10000, ShowInTaskbar = false, ShowActivated = false };
        window.Show();
        try
        {
            await Wpf.WaitUntilAsync(() => app.Library.Cards.Count == 1 && !app.Status.IsBusy);
            app.Library.SelectedCard = app.Library.Cards[0];
            window.ReorganizeTab.IsSelected = true;
            Assert.False(window.RunShortcut(Key.S, ModifierKeys.Control)); // vale solo nella Libreria
            Assert.True(window.RunShortcut(Key.F, ModifierKeys.Control));
            var input = (TextBox)window.LibraryPage.Search.Template.FindName("Input", window.LibraryPage.Search);
            await Wpf.WaitUntilAsync(() => input.IsFocused);
            Assert.True(window.LibraryTab.IsSelected);
            Assert.False(window.RunShortcut(Key.S, ModifierKeys.Control)); // niente da salvare
            app.Library.Detail!.Notes = "nota";
            Assert.True(window.RunShortcut(Key.S, ModifierKeys.Control));
            await Wpf.WaitUntilAsync(() => app.Status.Message == "Dati del progetto salvati.");
            Assert.True(window.RunShortcut(Key.F5, ModifierKeys.None));
            await Wpf.WaitUntilAsync(() => app.Status.Message == "Libreria aggiornata.");
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task Every_unreadable_file_is_reported() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = new AppHarness();
        app.Temp.AddModel(@"casa\gancio\a.stl");
        await app.OpenAsync();
        string Broken(string name) { var f = Path.Combine(app.Temp.Library2, name); Directory.CreateDirectory(app.Temp.Library2); File.WriteAllText(f, "non è uno zip"); return f; }
        await app.Library.ImportAsync([Broken("uno.zip")]);
        Assert.True(app.Status.IsProblem);
        Assert.Empty(hooks.Problems);
        await app.Library.ImportAsync([Broken("uno.zip"), Broken("due.zip")]);
        Assert.True(app.Status.IsProblem);
        Assert.Equal(["Elementi non importati"], hooks.Problems);
    });

    [Fact]
    public Task Stopped_import_keeps_what_is_done_and_leaves_the_rest() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = new AppHarness();
        app.Temp.AddModel(@"casa\gancio\a.stl");
        await app.OpenAsync();
        ImportDialog.ShowHook = _ => true;
        foreach (var name in new[] { "uno", "due", "tre" }) app.Temp.AddModelIn(app.Temp.Library2, name + @"\" + name + ".stl");
        app.Status.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StatusViewModel.Message) && app.Status is { CanStop: true, IsStopping: false } && app.Status.Message.StartsWith("Importazione di", StringComparison.Ordinal)) app.Status.StopCommand.Execute(null);
        };
        var before = app.Library.Cards.Count;
        await app.Library.ImportAsync([.. new[] { "uno", "due", "tre" }.Select(n => Path.Combine(app.Temp.Library2, n))]);
        Assert.Equal(before + 1, app.Library.Cards.Count);
        Assert.StartsWith("Importazione interrotta.", app.Status.Message);
        Assert.Contains("2 elementi non sono stati importati", app.Status.Message);
        Assert.False(app.Status.CanStop);
    });

    [Fact]
    public Task Stopped_reorganization_leaves_the_rest_in_place() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks();
        using var app = new AppHarness();
        foreach (var name in new[] { "Uno Due", "Tre Quattro", "Cinque Sei" }) app.Temp.AddModel(@"Casa Mia\" + name + @"\a.stl");
        await app.OpenAsync();
        await app.Reorganize.ComputeCommand.ExecuteAsync(null);
        Assert.Equal(3, app.Reorganize.Rows.Count);
        app.Status.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(StatusViewModel.IsBusy) && app.Status is { IsBusy: true, CanStop: true, IsStopping: false }) app.Status.StopCommand.Execute(null); };
        await app.Reorganize.ApplyCommand.ExecuteAsync(null);
        Assert.StartsWith("Riordino interrotto: 0 di 3 progetti.", app.Status.Message);
        Assert.True(Directory.Exists(Path.Combine(app.Temp.Library, @"Casa Mia\Uno Due")));
        Assert.False(app.Status.CanStop);
    });

    [Fact]
    public async Task Identical_models_get_their_preview_at_the_same_time()
    {
        using var temp = new TempFolder();
        using var index = new ThreeDHelper.Infrastructure.Library.LibraryIndex(temp.Paths);
        var previews = new ThreeDHelper.Infrastructure.Previews.PreviewService(temp.Paths, index);
        for (var i = 0; i < 15; i++)
        {
            // Contenuto nuovo a ogni giro, uguale nei due file: la cache non deve rispondere al posto del disegno.
            var model = Shapes.BinaryStl(Shapes.Box(10 + i, 20, 30));
            var files = new[] { "a", "b" }.Select(n => Path.Combine(temp.Library, $"{n}{i}.stl")).ToList();
            foreach (var file in files) File.WriteAllBytes(file, model);
            var results = await Task.WhenAll(files.Select(f => previews.GetAsync(f, TestContext.Current.CancellationToken)));
            Assert.All(results, r => Assert.Null(r.Error));
        }
    }

    private static ThreeDHelper.Core.Library.Project Made(string root, string files) => new()
    {
        Root = root,
        RelativePath = "gancio",
        Name = "gancio",
        Category = "",
        Metadata = new(),
        Files = [.. files.Split('|').Select(f => new ThreeDHelper.Core.Library.ProjectFile(f, ThreeDHelper.Core.Library.FileKinds.Of(f), 1, default))],
    };

    [Theory]
    [InlineData("a.stl|foto.jpg|note.txt|extra.zip", null, "1 modello", "1 modello")]
    [InlineData("a.stl|b.STL|c.step|foto.jpg|leggimi.pdf", "3", "3 file", "3 file: 2 STL, 1 STEP")]
    [InlineData("a.scad|b.3mf", "2", "2 file", "2 file: 1 3MF, 1 SCAD")]
    public void A_card_counts_only_the_files_the_project_is_made_of(string files, string? badge, string size, string parts)
    {
        var card = new ProjectCard(Made(@"C:\libreria", files));
        Assert.Equal((badge, size, parts), (card.PartsBadge, card.Size, card.Parts));
        Assert.Contains(parts, card.FullName);
    }

    [Fact]
    public void Copies_are_described_with_facts_only()
    {
        var card = new ProjectCard(Made(@"C:\libreria", "a.stl|b.stl|c.stl"));
        var other = Made(@"D:\officina", "a.stl|b.stl");
        card.Duplicates = [new(other, 2)];
        Assert.Equal((null, "2 modelli uguali in «officina»"), (card.DuplicateBadge, card.DuplicateLabel));
        card.Duplicates = [new(other)];
        Assert.Equal(("In più cartelle", "già presente in «officina»"), (card.DuplicateBadge, card.DuplicateLabel));
    }
}
