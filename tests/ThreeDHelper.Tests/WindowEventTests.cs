using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ThreeDHelper.Ui.ViewModels;
using ThreeDHelper.Ui.Views;

namespace ThreeDHelper.Tests;

/// <summary>Trascinamento, tasti e anteprime sulla finestra principale vera, fuori schermo: gli eventi sono quelli che manda Windows.</summary>
public class WindowEventTests
{
    [DllImport("user32.dll")] private static extern bool GetKeyboardState(byte[] keys);
    [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] keys);

    private static MainWindow Show(AppHarness app)
    {
        var online = new OnlineViewModel(app.Library, app.Status, app.Settings, app.Temp.Paths);
        var model = new MainViewModel(app.Status, app.Library, app.Reorganize, online, new SettingsViewModel(app.Temp.Paths, app.Library, new SlicerViewModel(app.Settings, app.Status)));
        var window = new MainWindow(model, app.Settings) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -10000, Top = -10000, ShowInTaskbar = false, ShowActivated = false };
        window.Show();
        return window;
    }

    private static DragEventArgs Drag(UIElement target, RoutedEvent kind, IDataObject data)
    {
        // WPF non offre un costruttore pubblico per questi argomenti.
        var args = (DragEventArgs)Activator.CreateInstance(typeof(DragEventArgs), BindingFlags.Instance | BindingFlags.NonPublic, null,
            [data, DragDropKeyStates.LeftMouseButton, DragDropEffects.All, target, new Point(10, 10)], null)!;
        args.RoutedEvent = kind;
        target.RaiseEvent(args);
        return args;
    }

    private static bool Press(Window window, Key key, bool control = false)
    {
        // Vale solo per la coda di questo thread: la tastiera di chi usa il PC non cambia.
        var before = new byte[256];
        GetKeyboardState(before);
        var keys = new byte[256];
        if (control) keys[0x11] = keys[0xA2] = 0x80;
        SetKeyboardState(keys);
        try
        {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, key) { RoutedEvent = Keyboard.KeyDownEvent };
            window.RaiseEvent(args);
            return args.Handled;
        }
        finally { SetKeyboardState(before); }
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

    [Fact]
    public Task Dropped_files_show_the_hint_and_are_imported() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = new AppHarness();
        app.Temp.AddModel(@"casa\gancio\a.stl");
        app.Temp.AddModelIn(app.Temp.Library2, @"staffa\staffa.stl");
        var window = Show(app);
        try
        {
            await Wpf.WaitUntilAsync(() => app.Library.Cards.Count == 1 && !app.Status.IsBusy);
            var files = new DataObject(DataFormats.FileDrop, new[] { Path.Combine(app.Temp.Library2, "staffa") });
            var over = Drag(window, DragDrop.DragOverEvent, files);
            Assert.Equal((DragDropEffects.Copy, true, Visibility.Visible), (over.Effects, over.Handled, window.DropHint.Visibility));
            Drag(window, DragDrop.DragLeaveEvent, files);
            Assert.Equal(Visibility.Collapsed, window.DropHint.Visibility);

            var shown = 0;
            ImportDialog.ShowHook = _ => { shown++; return true; };
            Drag(window, DragDrop.DragOverEvent, files);
            Drag(window, DragDrop.DropEvent, files);
            Assert.Equal((0, Visibility.Collapsed), (shown, window.DropHint.Visibility)); // Esplora file non resta in attesa del dialogo
            await Wpf.WaitUntilAsync(() => app.Library.Cards.Count == 2 && !app.Status.IsBusy);
            Assert.Equal(1, shown);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task Dropped_text_is_refused() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = new AppHarness();
        app.Temp.AddModel(@"casa\gancio\a.stl");
        var window = Show(app);
        try
        {
            await Wpf.WaitUntilAsync(() => app.Library.Cards.Count == 1 && !app.Status.IsBusy);
            ImportDialog.ShowHook = _ => throw new InvalidOperationException("importazione non attesa");
            var text = new DataObject(DataFormats.UnicodeText, "testo");
            Assert.Equal(DragDropEffects.None, Drag(window, DragDrop.DragOverEvent, text).Effects);
            Assert.Equal(Visibility.Collapsed, window.DropHint.Visibility);
            Drag(window, DragDrop.DropEvent, text);
            await Task.Delay(100);
            Assert.Single(app.Library.Cards);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task Pressed_keys_search_save_and_refresh() => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = new AppHarness();
        app.Temp.AddModel(@"casa\gancio\a.stl");
        var window = Show(app);
        try
        {
            await Wpf.WaitUntilAsync(() => app.Library.Cards.Count == 1 && !app.Status.IsBusy);
            app.Library.SelectedCard = app.Library.Cards[0];
            window.ReorganizeTab.IsSelected = true;
            Assert.False(Press(window, Key.F)); // senza Ctrl è una lettera
            Assert.True(window.ReorganizeTab.IsSelected);
            Assert.True(Press(window, Key.F, control: true));
            Assert.True(window.LibraryTab.IsSelected);
            app.Library.Detail!.Notes = "nota";
            Assert.True(Press(window, Key.S, control: true));
            await Wpf.WaitUntilAsync(() => app.Status.Message == "Dati del progetto salvati.");
            Assert.True(Press(window, Key.F5));
            await Wpf.WaitUntilAsync(() => app.Status.Message == "Libreria aggiornata.");
        }
        finally { window.Close(); }
    });

#pragma warning disable WPF0001 // ThemeMode è ancora marcato sperimentale
    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public Task File_count_is_readable_on_the_smallest_cards(string theme) => Wpf.RunAsync(async () =>
    {
        using var hooks = new DialogHooks(null);
        using var app = new AppHarness();
        foreach (var name in new[] { "a", "b", "c" }) app.Temp.AddModel(@$"casa\gancio\files\{name}.stl");
        app.Settings.Update(s => s with { CardSize = 110 });
        var window = Show(app);
        try
        {
            window.ThemeMode = new ThemeMode(theme);
            await Wpf.WaitUntilAsync(() => app.Library.Cards.Count == 1 && !app.Status.IsBusy);
            window.UpdateLayout();
            var card = All<ListBoxItem>(window.LibraryPage.Projects).Single();
            var count = All<TextBlock>(card).Single(t => t.Text == "3");
            var badge = (Border)count.Parent;
            var place = badge.TransformToAncestor(card).TransformBounds(new Rect(badge.RenderSize));
            Assert.True(badge.IsVisible && count.ActualHeight >= 11 && new Rect(card.RenderSize).Contains(place) && place.Right < card.ActualWidth / 3, $"{place} in {card.RenderSize}");
            // Il fondo quasi opaco copre qualsiasi anteprima: nel caso peggiore sotto c'è il bianco.
            Assert.True(Contrast(((SolidColorBrush)count.Foreground).Color, ((SolidColorBrush)badge.Background).Color) >= 4.5);
        }
        finally { window.Close(); }
    });
#pragma warning restore WPF0001

    private static double Contrast(Color text, Color back)
    {
        static double Linear(double c) => c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        static double Light(double r, double g, double b) => .2126 * Linear(r) + .7152 * Linear(g) + .0722 * Linear(b);
        double a = back.A / 255.0;
        double Over(byte c) => (c * a + 255 * (1 - a)) / 255;
        double x = Light(text.R / 255.0, text.G / 255.0, text.B / 255.0), y = Light(Over(back.R), Over(back.G), Over(back.B));
        return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05);
    }
}
