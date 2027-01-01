using System.IO;
using System.Windows;
using ThreeDHelper.Core.Library;

namespace ThreeDHelper.Ui.Views;

public sealed class ImportItem
{
    public required string Source { get; init; }
    public required IReadOnlyList<string> Categories { get; init; }
    public string Name => Path.GetFileName(Source);
    public string Category { get; set; } = "";
    public string Note { get; init; } = "";
    public bool IsSelected { get; set; }
}

public partial class ImportDialog : Window
{
    private readonly List<ImportItem> _items;

    public ImportDialog(string root, IReadOnlyList<string> sources, IReadOnlyList<Project> projects, IReadOnlyList<string> categories)
    {
        InitializeComponent();
        _items = [.. sources.Select(source =>
        {
            var parsed = NameNormalizer.ParseFolder(Directory.Exists(source) ? Path.GetFileName(source) : Path.GetFileNameWithoutExtension(source));
            // Stesso ID Thingiverse di un progetto presente: probabilmente è già stato estratto.
            var existing = parsed.ThingId is { } id ? projects.FirstOrDefault(p => p.Metadata.SourceUrl?.EndsWith($"thing:{id}", StringComparison.OrdinalIgnoreCase) == true) : null;
            // Uno ZIP già nella libreria mantiene la categoria della cartella in cui si trova.
            var folder = Path.GetRelativePath(root, Path.GetDirectoryName(source)!);
            return new ImportItem
            {
                Source = source,
                Categories = categories,
                Category = folder == "." || folder.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(folder) ? "" : folder,
                Note = existing is null ? "" : $"Già presente: {existing.Name}",
                IsSelected = existing is null,
            };
        })];
        Items.ItemsSource = _items;
    }

    public IReadOnlyList<ImportItem> Selected => [.. _items.Where(i => i.IsSelected)];
    public bool MoveToRecycleBin => Recycle.IsChecked == true;

    private void OnImport(object sender, RoutedEventArgs e) => DialogResult = true;
}
