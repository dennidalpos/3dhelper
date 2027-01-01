using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Ui.ViewModels;

namespace ThreeDHelper.Ui.Views;

/// <summary>Una copia del progetto tra cui scegliere.</summary>
public sealed partial class UnifyChoice(Project project, bool isCertain, bool isAvailable) : ObservableObject
{
    public Project Project { get; } = project;
    public bool IsAvailable { get; } = isAvailable;
    public string Title => $"{Labels.RootLabel(Project.Root)} · {Project.Files.Count} file";
    public string Folder => Path.Combine(Project.Root, Project.RelativePath);
    public string Note => !IsAvailable ? "Cartella non disponibile: resta fuori." : isCertain ? "" : "Forse lo stesso progetto: i modelli coincidono solo in parte. Controlla prima di unificare.";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanExclude))] public partial bool Keep { get; set; }
    [ObservableProperty] public partial bool Include { get; set; } = isCertain && isAvailable;
    /// <summary>La copia tenuta fa sempre parte dell'unificazione.</summary>
    public bool CanExclude => !Keep;
    partial void OnKeepChanged(bool value) => Include |= value;
}

public partial class UnifyDialog : Window
{
    public UnifyDialog(IReadOnlyList<UnifyChoice> choices)
    {
        InitializeComponent();
        Choices = choices;
        Items.ItemsSource = choices;
        foreach (var choice in choices) choice.PropertyChanged += (_, _) => UpdateConfirm();
        UpdateConfirm();
    }

    // Nei test sostituisce ShowDialog; nell'app resta null.
    internal static Func<UnifyDialog, bool?>? ShowHook;

    public IReadOnlyList<UnifyChoice> Choices { get; }
    public Project? Keep => Choices.FirstOrDefault(c => c.Keep)?.Project;
    public IReadOnlyList<Project> Others => [.. Choices.Where(c => c is { Keep: false, Include: true, IsAvailable: true }).Select(c => c.Project)];

    private void UpdateConfirm() => Confirm.IsEnabled = Keep is not null && Others.Count > 0;
    private void OnConfirm(object sender, RoutedEventArgs e) => DialogResult = true;
}
