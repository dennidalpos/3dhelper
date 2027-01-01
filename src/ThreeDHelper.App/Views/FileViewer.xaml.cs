using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ThreeDHelper.Core.Library;

namespace ThreeDHelper.Ui.Views;

/// <summary>Mostra foto e testi di un progetto, uno alla volta.</summary>
public partial class FileViewer : Window
{
    private const long MaxText = 2 << 20;
    private readonly string _folder;
    private readonly IReadOnlyList<ProjectFile> _files;
    private int _index;

    private FileViewer(string title, string folder, IReadOnlyList<ProjectFile> files, int index)
    {
        InitializeComponent();
        (_folder, _files, _index) = (folder, files, index);
        Title = title;
        Loaded += async (_, _) => await ShowAsync();
    }

    public static bool CanShow(ProjectFile file) => file.Kind == FileKind.Image || Path.GetExtension(file.RelativePath).ToLowerInvariant() is ".txt" or ".md";

    public static void Show(string title, string folder, IReadOnlyList<ProjectFile> files, ProjectFile file) =>
        new FileViewer(title, folder, files, Math.Max(0, files.ToList().IndexOf(file))) { Owner = Application.Current.MainWindow }.ShowDialog();

    private string Current => Path.Combine(_folder, _files[_index].RelativePath);

    private async Task ShowAsync()
    {
        var (index, path, isPhoto) = (_index, Current, _files[_index].Kind == FileKind.Image);
        Caption.Text = $"{index + 1} di {_files.Count} · {_files[index].RelativePath}";
        (Previous.IsEnabled, Next.IsEnabled) = (index > 0, index < _files.Count - 1);
        Problem.Text = "";
        var (photo, text) = await Task.Run(() => isPhoto ? (ViewModels.Shell.LoadPhoto(path, 2560), (string?)null) : (null, ReadText(path)));
        if (index != _index) return;
        Photo.Source = photo;
        Document.Text = text ?? "";
        Document.ScrollToHome();
        PhotoArea.Visibility = text is null ? Visibility.Visible : Visibility.Collapsed;
        Document.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        if (photo is null && text is null) Problem.Text = "Questo file non si può leggere.";
    }

    private static string? ReadText(string path)
    {
        try { return new FileInfo(path).Length > MaxText ? null : File.ReadAllText(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private async void Move(int step)
    {
        if (_index + step < 0 || _index + step >= _files.Count) return;
        _index += step;
        await ShowAsync();
    }

    private void OnPrevious(object sender, RoutedEventArgs e) => Move(-1);
    private void OnNext(object sender, RoutedEventArgs e) => Move(1);
    private void OnFolder(object sender, RoutedEventArgs e) => ViewModels.Shell.ShowInFolder(Current);

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        try { ViewModels.Shell.OpenProjectFile(Current); }
        catch (System.ComponentModel.Win32Exception x) { Caption.Text = x.Message; }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Left or Key.Right) || e.OriginalSource is TextBox) return;
        Move(e.Key == Key.Left ? -1 : 1);
        e.Handled = true;
    }
}
