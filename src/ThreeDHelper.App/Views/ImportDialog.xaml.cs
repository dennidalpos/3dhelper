using System.ComponentModel;
using System.Windows;
using ThreeDHelper.Ui.ViewModels;

namespace ThreeDHelper.Ui.Views;

public partial class ImportDialog : Window
{
    private readonly IReadOnlyList<ImportProposal> _items;

    public ImportDialog(IReadOnlyList<ImportProposal> items, bool recycle)
    {
        InitializeComponent();
        Items.ItemsSource = _items = items;
        // Con una sola cartella la destinazione è ovvia: la colonna non serve.
        if (!items.Any(i => i.RootChoices.Count > 1))
        {
            ((System.Windows.Controls.GridView)Items.View).Columns.Remove(Destination);
        }
        else Width += 170;
        Recycle.IsChecked = recycle;
        // Progetti già nella libreria e download dell'app non lasciano originali da togliere.
        Recycle.Visibility = items.All(i => i.IsTemporary || i.InLibrary is not null) ? Visibility.Collapsed : Visibility.Visible;
        foreach (var item in items) item.PropertyChanged += OnItemChanged;
        Closed += (_, _) => { foreach (var item in items) item.PropertyChanged -= OnItemChanged; };
        UpdateImport();
    }

    // Nei test sostituisce ShowDialog; nell'app resta null.
    internal static Func<ImportDialog, bool?>? ShowHook;

    public IReadOnlyList<ImportProposal> Selected => [.. _items.Where(i => i.IsSelected)];
    public bool MoveToRecycleBin => Recycle.IsChecked == true;

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ImportProposal.IsSelected)) UpdateImport();
    }

    private void UpdateImport()
    {
        var count = Selected.Count;
        (Import.Content, Import.IsEnabled) = (count == 0 ? "Importa" : $"Importa {Labels.Projects(count)}", count > 0);
    }

    private void OnImport(object sender, RoutedEventArgs e) => DialogResult = true;
}
