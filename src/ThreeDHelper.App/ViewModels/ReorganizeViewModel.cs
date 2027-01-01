using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Reorganize;
using ThreeDHelper.Ui.Controls;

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

public sealed partial class ReorganizeViewModel : ObservableObject
{
    private readonly LibraryViewModel library;
    private readonly Reorganizer reorganizer;
    private readonly StatusViewModel status;

    public ReorganizeViewModel(LibraryViewModel library, Reorganizer reorganizer, StatusViewModel status)
    {
        (this.library, this.reorganizer, this.status) = (library, reorganizer, status);
        // La casella mostra sempre la cartella su cui si lavora, anche all'avvio o quando quella scelta viene tolta.
        library.Roots.CollectionChanged += (_, _) => SelectedRoot = EffectiveRoot;
    }

    public LibraryViewModel Library => library;
    /// <summary>Cartella da riordinare: all'inizio la prima della libreria. Il riordino non attraversa mai le cartelle.</summary>
    [ObservableProperty] public partial string? SelectedRoot { get; set; }
    public string? EffectiveRoot => SelectedRoot is { } root && library.Roots.Contains(root) ? root : library.Root;

    partial void OnSelectedRootChanged(string? value)
    {
        if (value is null && library.Root is { } first)
        {
            SelectedRoot = first; // la casella azzera la scelta quando la voce sparisce dall'elenco
            return;
        }
        SetRows([]);
        EmptyTitle = "Metti in ordine la libreria";
        Hint = "Calcola le proposte: finché non confermi, nessun file viene toccato.";
        UpdateUndo();
    }

    public ObservableCollection<PlanRow> Rows { get; } = [];
    [ObservableProperty] public partial PlanRow? SelectedRow { get; set; }
    [ObservableProperty] public partial string EmptyTitle { get; set; } = "Metti in ordine la libreria";
    [ObservableProperty] public partial string Hint { get; set; } = "Calcola le proposte: finché non confermi, nessun file viene toccato.";
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(SelectAllCommand), nameof(SelectNoneCommand))] public partial bool HasRows { get; set; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ApplyLabel)), NotifyCanExecuteChangedFor(nameof(ApplyCommand))] public partial int SelectedCount { get; set; }
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(UndoCommand))] public partial bool CanUndo { get; set; }

    public string ApplyLabel => SelectedCount == 0 ? "Riordina…" : $"Riordina {Labels.Projects(SelectedCount)}…";

    public void UpdateUndo() => CanUndo = EffectiveRoot is { } root && reorganizer.CanUndo(root);

    [RelayCommand]
    private Task ComputeAsync() => ProposeAsync(null);

    /// <summary>Propone la categoria di Thingiverse equivalente a quella attuale, solo per i progetti che ne hanno una.</summary>
    [RelayCommand]
    private Task ComputeSiteAsync() => ProposeAsync(CategorySuggester.Convert);

    private Task ProposeAsync(Func<Project, string?>? convert) => status.RunAsync("Calcolo delle proposte…", async () =>
    {
        if (EffectiveRoot is not { } root)
        {
            status.ShowProblem("Aggiungi prima una cartella alla libreria.");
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
        SetRows(plan);
        if (!HasRows) EmptyTitle = "Niente da riordinare";
        Hint = HasRows ? $"{Labels.Projects(Rows.Count)} da sistemare. Togli la spunta a quelli da lasciare come sono." : convert is null ? "Tutti i progetti sono già in ordine." : "Nessun progetto da spostare: le altre sono categorie solo tue.";
        status.Message = "";
        UpdateUndo();
    });

    private void SetRows(IEnumerable<PlannedProject> plan)
    {
        Rows.Clear();
        foreach (var item in plan)
        {
            var row = new PlanRow(item);
            row.PropertyChanged += (_, _) => SelectedCount = Rows.Count(r => r.IsSelected);
            Rows.Add(row);
        }
        (HasRows, SelectedCount) = (Rows.Count > 0, Rows.Count);
    }

    [RelayCommand(CanExecute = nameof(HasRows))]
    private void SelectAll() => SetAll(true);

    [RelayCommand(CanExecute = nameof(HasRows))]
    private void SelectNone() => SetAll(false);

    private void SetAll(bool value)
    {
        foreach (var row in Rows) row.IsSelected = value;
    }

    private bool CanApply => SelectedCount > 0;

    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAsync()
    {
        var plan = Rows.Where(r => r.IsSelected).Select(r => r.Plan).ToList();
        if (plan.Count == 0 || EffectiveRoot is not { } root) return;
        var where = library.HasManyRoots ? $" in «{Labels.RootLabel(root)}»" : "";
        if (MessageDialog.Ask("Riordina", $"Riordinare {Labels.Projects(plan.Count)} ({plan.Sum(p => p.Moves.Count)} file){where}?\nPotrai annullare l'operazione.", "Riordina") != true || !await library.ConfirmLeaveAsync()) return;
        using var stop = status.AllowStop(plan.Count);
        await ChangeFilesAsync("Riordino in corso…", () =>
        {
            var progress = new Progress<int>(n => { if (status is { IsBusy: true, IsStopping: false }) status.Message = $"Riordino: {n} di {plan.Count}"; });
            return Task.Run(() =>
            {
                var result = reorganizer.Apply(root, plan, progress, stop.Token);
                var stopped = result.Completed + result.Failures.Count < plan.Count && stop.Token.IsCancellationRequested;
                return (stopped ? $"Riordino interrotto: {result.Completed} di {Labels.Projects(plan.Count)}.{(result.Completed > 0 ? " Con «Annulla ultimo riordino…» tornano com'erano." : "")}"
                    : $"Riordino completato: {Labels.Projects(result.Completed)}.", result.Failures);
            });
        });
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private async Task UndoAsync()
    {
        if (EffectiveRoot is not { } root) return;
        var where = library.HasManyRoots ? $" in «{Labels.RootLabel(root)}»" : "";
        if (MessageDialog.Ask("Annulla riordino", $"Riportare i file dov'erano prima dell'ultimo riordino{where}?", "Riporta i file") != true || !await library.ConfirmLeaveAsync()) return;
        await ChangeFilesAsync("Annullamento in corso…", () => Task.Run(() => ("Riordino annullato.", reorganizer.UndoLast(root))));
    }

    private async Task ChangeFilesAsync(string message, Func<Task<(string Message, IReadOnlyList<string> Problems)>> action)
    {
        library.StopPreviews();
        (string Message, IReadOnlyList<string> Problems) result = ("", []);
        await library.RunExclusiveAsync(() => status.RunAsync(message, async () => result = await action()));
        var error = result.Message.Length == 0 ? status.Message : null;
        await library.RefreshAsync();
        SetRows([]);
        UpdateUndo();
        Hint = error ?? result.Message;
        EmptyTitle = error is null ? "Fatto" : "Operazione non riuscita";
        if (error is null) status.Message = Hint;
        else status.ShowProblem(error);
        if (result.Problems.Count > 0) MessageDialog.ShowProblems("Elementi non completati", result.Problems);
    }
}
