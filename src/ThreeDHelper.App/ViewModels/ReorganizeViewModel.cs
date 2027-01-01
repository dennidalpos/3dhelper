using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Reorganize;

namespace ThreeDHelper.Ui.ViewModels;

public sealed partial class PlanRow(PlannedProject plan) : ObservableObject
{
    public PlannedProject Plan { get; } = plan;
    public string From => Plan.Project.RelativePath;
    public string To => Plan.IsMoved ? Plan.Target : "(stessa cartella)";
    public int FileCount => Plan.Moves.Count;
    public string? Warning => Plan.Warning;
    [ObservableProperty] public partial bool IsSelected { get; set; } = true;
}

public sealed partial class ReorganizeViewModel(LibraryViewModel library, Reorganizer reorganizer, StatusViewModel status) : ObservableObject
{
    public ObservableCollection<PlanRow> Rows { get; } = [];
    [ObservableProperty] public partial PlanRow? SelectedRow { get; set; }
    [ObservableProperty] public partial string Hint { get; set; } = "Calcola le proposte: finché non confermi, nessun file viene toccato.";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ApplyCommand))] public partial bool HasRows { get; set; }
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(UndoCommand))] public partial bool CanUndo { get; set; }

    public void UpdateUndo() => CanUndo = library.Root is { } root && reorganizer.CanUndo(root);

    [RelayCommand]
    private Task ComputeAsync() => ProposeAsync(null);

    /// <summary>Propone la categoria di Thingiverse equivalente a quella attuale, solo per i progetti che ne hanno una.</summary>
    [RelayCommand]
    private Task ComputeSiteAsync() => ProposeAsync(CategorySuggester.Convert);

    private Task ProposeAsync(Func<Project, string?>? convert) => status.RunAsync("Calcolo delle proposte…", async () =>
    {
        if (library.Root is not { } root)
        {
            status.Message = "Scegli prima la cartella di lavoro.";
            return;
        }
        // Si parte sempre da una lettura nuova: l'indice potrebbe non essere aggiornato.
        var plan = await Task.Run(() =>
        {
            var projects = LibraryScanner.Scan(root).Projects;
            if (convert is null) return ReorganizePlanner.Plan(root, projects);
            var changed = projects.Select(p => (Project: p, Category: p.RelativePath.Length == 0 ? null : convert(p))).ToList();
            var paths = changed.Where(c => c.Category is not null).Select(c => c.Project.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return [.. ReorganizePlanner.Plan(root, [.. changed.Select(c => c.Category is null ? c.Project : c.Project with { Category = c.Category })]).Where(p => paths.Contains(p.Project.RelativePath))];
        });
        Rows.Clear();
        foreach (var item in plan) Rows.Add(new PlanRow(item));
        HasRows = Rows.Count > 0;
        Hint = HasRows ? $"{Rows.Count} progetti da sistemare. Togli la spunta a quelli da lasciare come sono." : convert is null ? "Tutti i progetti sono già in ordine." : "Nessun progetto da spostare: le altre sono categorie solo tue.";
        status.Message = "";
        UpdateUndo();
    });

    [RelayCommand]
    private void SelectAll() => SetAll(true);

    [RelayCommand]
    private void SelectNone() => SetAll(false);

    private void SetAll(bool value)
    {
        foreach (var row in Rows) row.IsSelected = value;
    }

    [RelayCommand(CanExecute = nameof(HasRows))]
    private async Task ApplyAsync()
    {
        var plan = Rows.Where(r => r.IsSelected).Select(r => r.Plan).ToList();
        if (plan.Count == 0 || library.Root is not { } root) return;
        if (MessageBox.Show($"Riordinare {plan.Count} progetti ({plan.Sum(p => p.Moves.Count)} file)?\nPotrai annullare l'operazione.", "Riordina", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        await ChangeFilesAsync("Riordino in corso…", () =>
        {
            var progress = new Progress<int>(n => { if (status.IsBusy) status.Message = $"Riordino: {n} di {plan.Count}"; });
            return Task.Run(() =>
            {
                var result = reorganizer.Apply(root, plan, progress);
                return ($"Riordinati {result.Completed} progetti.", result.Failures);
            });
        });
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private async Task UndoAsync()
    {
        if (library.Root is not { } root) return;
        if (MessageBox.Show("Annullare l'ultimo riordino e riportare i file dov'erano?", "Riordina", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        await ChangeFilesAsync("Annullamento in corso…", () => Task.Run(() => ("Riordino annullato.", reorganizer.UndoLast(root))));
    }

    private async Task ChangeFilesAsync(string message, Func<Task<(string Message, IReadOnlyList<string> Problems)>> action)
    {
        library.StopPreviews();
        (string Message, IReadOnlyList<string> Problems) result = ("", []);
        await library.RunExclusiveAsync(() => status.RunAsync(message, async () => result = await action()));
        var error = result.Message.Length == 0 ? status.Message : null;
        await library.RefreshAsync();
        Rows.Clear();
        HasRows = false;
        UpdateUndo();
        Hint = error ?? result.Message;
        status.Message = Hint;
        if (result.Problems.Count > 0) MessageBox.Show(string.Join("\n", result.Problems.Take(15)), "Elementi non completati", MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
