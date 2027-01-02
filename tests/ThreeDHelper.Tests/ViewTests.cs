using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ThreeDHelper.Core.Geometry;
using ThreeDHelper.Infrastructure;
using ThreeDHelper.Ui.Controls;
using ThreeDHelper.Ui.ViewModels;
using ThreeDHelper.Ui.Views;

namespace ThreeDHelper.Tests;

/// <summary>Tasti, valori e nomi accessibili nelle viste vere, in una finestra fuori schermo che non prende il focus.</summary>
public class ViewTests
{
    private static Window Show(FrameworkElement view, object data)
    {
        view.DataContext = data;
        var window = new Window { Content = view, Width = 1200, Height = 900, Left = -10000, Top = -10000, ShowInTaskbar = false, ShowActivated = false };
        window.Show();
        window.UpdateLayout();
        return window;
    }

    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var inner in All<T>(child)) yield return inner;
        }
    }

    private static void Press(UIElement target, Key key) =>
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });

    private static async Task<AppHarness> OpenAsync()
    {
        var app = new AppHarness();
        app.Temp.AddModel(@"casa\gancio\files\a.stl");
        app.Temp.AddModel(@"casa\gancio\files\b.stl");
        app.Temp.AddText(@"casa\gancio\docs\note.txt");
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards[0];
        await Wpf.WaitUntilAsync(() => app.Library.Detail!.Mesh is not null);
        return app;
    }

    [Fact]
    public Task Delete_key_asks_for_the_selected_file_in_both_lists() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = await OpenAsync();
        var view = new DetailView();
        var window = Show(view, app.Library.Detail!);
        try
        {
            var strip = All<ListBox>(view).Single(l => l.Items.Count == 2);
            strip.SelectedIndex = 1;
            Press(strip, Key.Delete);
            Assert.Equal(["Eliminare il file"], hooks.Asks);
            var tab = All<TabControl>(view).Single();
            tab.SelectedIndex = 1;
            window.UpdateLayout();
            view.Files.SelectedIndex = 0;
            Press(view.Files, Key.Delete);
            Assert.Equal(["Eliminare il file", "Eliminare il file"], hooks.Asks);
            Assert.Equal(3, app.Library.Detail!.Project.Files.Count); // annullato: non cambia nulla
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task Splitters_move_with_the_keyboard() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = await OpenAsync();
        var view = new LibraryView();
        var window = Show(view, app.Library);
        try
        {
            var splitter = All<GridSplitter>(view).First(s => s.ResizeDirection != GridResizeDirection.Rows);
            Assert.True(splitter.Focusable);
            var column = ((Grid)splitter.Parent).ColumnDefinitions[0];
            var before = column.ActualWidth;
            for (var i = 0; i < 3; i++) Press(splitter, Key.Right);
            window.UpdateLayout();
            Assert.True(column.ActualWidth > before, $"{before} -> {column.ActualWidth}");
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task Every_control_has_an_accessible_name() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = await OpenAsync();
        var view = new LibraryView();
        var window = Show(view, app.Library);
        try
        {
            var unnamed = new List<string>();
            var tabs = All<TabControl>(view).Single();
            for (var i = 0; i < tabs.Items.Count; i++)
            {
                tabs.SelectedIndex = i;
                window.UpdateLayout();
                unnamed.AddRange(All<Control>(view)
                    // Le parti interne di un controllo (frecce, campo della casella combinata) hanno il nome del controllo.
                    .Where(c => c is ButtonBase or TextBoxBase or Selector or Slider or TreeView or GridSplitter && c is not RepeatButton && c.TemplatedParent is null && c.IsVisible)
                    .Where(c => string.IsNullOrWhiteSpace(UIElementAutomationPeer.CreatePeerForElement(c)?.GetName()) && c != tabs)
                    .Select(c => $"{c.GetType().Name} {c.Name} nella scheda {i}"));
            }
            Assert.Empty(unnamed.Distinct());
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData("Vuoto", "Trascina un file.", "Importa…", "Vuoto. Trascina un file.", AutomationControlType.Group)]
    [InlineData(null, "Seleziona un progetto.", null, "Seleziona un progetto.", AutomationControlType.Text)]
    public Task Empty_pages_are_read_by_screen_readers(string? title, string text, string? action, string name, AutomationControlType type) => Wpf.RunAsync(() =>
    {
        var state = new EmptyState { Title = title, Text = text, Action = action };
        var window = Show(state, new object());
        try
        {
            var peer = UIElementAutomationPeer.CreatePeerForElement(state);
            Assert.Equal((name, type, true, true), (peer.GetName(), peer.GetAutomationControlType(), peer.IsControlElement(), peer.IsContentElement()));
            Assert.Equal(action is null ? 0 : 1, (peer.GetChildren() ?? []).Count(c => c.GetAutomationControlType() == AutomationControlType.Button));
        }
        finally { window.Close(); }
        return Task.CompletedTask;
    });

    [Fact]
    public Task Typed_rotation_and_scale_reach_the_saved_copy() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = await OpenAsync();
        var detail = app.Library.Detail!;
        var size = detail.Mesh!.Bounds.Size;
        var folder = Path.Combine(app.Temp.Library, @"casa\gancio\files");
        detail.RotateX = 90;
        detail.ScalePercent = 200;
        await detail.SaveCopyCommand.ExecuteAsync(null);
        var saved = MeshLoader.Load(Directory.GetFiles(folder, "*_modificato.stl").Single()).Bounds.Size;
        Assert.Equal((size.X * 2, size.Z * 2, size.Y * 2), (saved.X, saved.Y, saved.Z), (a, b) => Math.Abs(a.Item1 - b.Item1) + Math.Abs(a.Item2 - b.Item2) + Math.Abs(a.Item3 - b.Item3) < .01);
    });

    [Fact]
    public void Common_system_errors_are_described_in_italian()
    {
        using var temp = new TempFolder();
        temp.AddText("a.txt");
        var file = Path.Combine(temp.Library, "a.txt");
        using var busy = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.Contains("aperto in un altro programma", Problems.Describe(Assert.Throws<IOException>(() => File.ReadAllText(file))));
        Assert.Equal("messaggio nostro", Problems.Describe(new IOException("messaggio nostro")));
    }
}
