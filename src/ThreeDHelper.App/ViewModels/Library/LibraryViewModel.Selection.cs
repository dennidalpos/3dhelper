using System.IO;
using CommunityToolkit.Mvvm.Input;
using ThreeDHelper.Core.Geometry;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Ui.Controls;

namespace ThreeDHelper.Ui.ViewModels;

/// <summary>Filtri, progetto aperto e anteprime.</summary>
public sealed partial class LibraryViewModel
{
    private bool Matches(ProjectCard card)
    {
        var p = card.Project;
        if (RootFilter is { Length: > 0 } && !p.Root.Equals(RootFilter, StringComparison.OrdinalIgnoreCase)) return false;
        var inNode = _node?.Kind switch
        {
            NodeKind.Favorites => p.Metadata.Favorite,
            NodeKind.Section => CategoryCatalog.Contains(p.Category) == (_node.Label == SiteSection),
            NodeKind.Category => InCategory(_node.Path),
            // Un progetto nell'albero mostra la sua categoria, non solo sé stesso.
            NodeKind.Project => InCategory(_node.Category),
            _ => true,
        };
        if (!inNode) return false;

        bool InCategory(string path) => path.Length == 0 ? card.Category.Length == 0 : CategoryFolders.IsIn(card.Category, NameNormalizer.SnakePath(path));

        foreach (var word in SearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            bool Has(string? text) => text?.Contains(word, StringComparison.CurrentCultureIgnoreCase) == true;
            if (!(Has(p.Name) || Has(p.RelativePath) || Has(p.Root) || Has(p.Category) || Has(CategoryCatalog.TitleOf(p.Category)) || Has(p.Metadata.ThingCode) || Has(p.Metadata.Author) || Has(p.Metadata.Notes)
                || p.Metadata.Tags.Any(Has) || p.Files.Any(f => Has(f.RelativePath)))) return false;
        }
        return true;
    }

    private void ApplyFilter()
    {
        View.Refresh();
        var count = View.Cast<object>().Count();
        Summary = count == Cards.Count ? Labels.Projects(count) : $"{count} di {Labels.Projects(Cards.Count)}";
        (IsFilteredEmpty, IsLibraryEmpty) = (count == 0 && Cards.Count > 0, Cards.Count == 0 && _isScanned);
        // Il filtro azzera la selezione: quando la scheda aperta torna visibile si riseleziona.
        if (SelectedCard is null && Detail is { } open && FindCard(open.Project.Root, open.Project.RelativePath) is { } card && Matches(card)) Select(card);
    }

    private ProjectCard? FindCard(string root, string path) =>
        Cards.FirstOrDefault(c => c.Project.Root.Equals(root, StringComparison.OrdinalIgnoreCase) && c.Project.RelativePath.Equals(path, StringComparison.OrdinalIgnoreCase));

    /// <summary>Cambia la selezione senza aprire il progetto.</summary>
    private void Select(ProjectCard? card)
    {
        var old = _updating;
        _updating = true;
        SelectedCard = card;
        _updating = old;
    }

    [RelayCommand]
    private void ClearFilters()
    {
        (SearchText, RootFilter) = ("", "");
        if (Tree.Count > 0) Tree[0].IsSelected = true;
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();

    private bool _updating, _asking, _isScanned;

    partial void OnSelectedCardChanged(ProjectCard? value)
    {
        if (_updating || _asking) return;
        // Il filtro può togliere la scheda dalla vista: il dettaglio aperto resta visibile.
        if (value is null && Detail is not null && Cards.Any(c => SamePlace(c.Project, Detail.Project))) return;
        if (value is not null && Detail is { IsDirty: true } edited)
        {
            // La domanda arriva a selezione conclusa: un dialogo dentro il clic bloccherebbe la lista.
            if (!SamePlace(value.Project, edited.Project)) _ui.Post(_ => _ = LeaveForAsync(value), null);
            return;
        }
        OpenDetail(value);
    }

    private async Task LeaveForAsync(ProjectCard card)
    {
        if (await ConfirmLeaveAsync())
        {
            if (FindCard(card.Project.Root, card.Project.RelativePath) is not { } next) return;
            Select(next);
            OpenDetail(next);
        }
        else if (Detail is { } open) Select(FindCard(open.Project.Root, open.Project.RelativePath));
    }

    /// <summary>Chiede cosa fare delle modifiche non salvate. Falso se l'utente annulla o il salvataggio non riesce.</summary>
    public async Task<bool> ConfirmLeaveAsync()
    {
        if (Detail is not { IsDirty: true } detail) return true;
        if (_asking) return false;
        bool? answer;
        _asking = true;
        try { answer = MessageDialog.Ask("Modifiche non salvate", $"Salvare le modifiche a «{detail.Project.Name}»?", "Salva", "Non salvare"); }
        finally { _asking = false; }
        if (answer is null) return false;
        if (answer == false)
        {
            OpenDetail(FindCard(detail.Project.Root, detail.Project.RelativePath));
            return true;
        }
        await detail.SaveCommand.ExecuteAsync(null);
        return !detail.IsDirty;
    }

    private void OpenDetail(ProjectCard? value)
    {
        var file = Detail is { } d && value is not null && SamePlace(d.Project, value.Project) ? d.SelectedFile?.RelativePath : null;
        Detail?.Dispose();
        Detail = value is null ? null : new DetailViewModel(value.Project.Root, value.Project, file, this, _previews, _slicer, _status, value.IsAvailable);
        ShowDuplicate();
        ShowUndo();
    }

    private void CloseDetail()
    {
        Detail?.Dispose();
        Detail = null;
    }

    private void StartPreviews(CancellationToken lifetime)
    {
        StopPreviews();
        _ = UpdateDuplicatesAsync();
        var run = _previewRun = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        _previewing = Task.WhenAll(_previewing, CreatePreviewsAsync([.. Cards], run.Token));
    }

    private async Task CreatePreviewsAsync(List<ProjectCard> cards, CancellationToken ct)
    {
        // Prima una miniatura per scheda, poi tutti gli altri modelli.
        var width = ThumbnailPixels;
        foreach (var card in cards.Where(c => !c.IsAvailable && c.ModelCount > 0 && c.Thumbnail is null))
        {
            // Cartella scollegata: si mostra solo un'anteprima già pronta.
            var model = card.Project.Models.First();
            card.Thumbnail = await Task.Run(() => _previews.FindCached(FullPath(card, model), model.Size, model.ModifiedUtc) is { Hash: { } hash } ? Shell.LoadImage(_previews.PathFor(hash, PreviewView.Isometric), width) : null);
            if (card.Thumbnail is null) card.Problem = "La cartella non è disponibile.";
            else card.ThumbnailWidth = width;
        }
        cards = [.. cards.Where(c => c.IsAvailable)];
        var first = cards.Where(c => c.ModelCount > 0 && (c.Thumbnail is null || c.ThumbnailWidth < width)).Select(c => (Card: (ProjectCard?)c, File: FullPath(c, c.Project.Models.First())));
        var rest = cards.SelectMany(c => c.Project.Models.Skip(1).Select(m => (Card: (ProjectCard?)null, File: FullPath(c, m))));
        var work = first.Concat(rest).ToList();
        var done = 0;
        try
        {
            await Parallel.ForEachAsync(work, new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = ct }, async (item, token) =>
            {
                var info = await _previews.GetAsync(item.File, token);
                var image = item.Card is not null && info.Hash is not null ? Shell.LoadImage(_previews.PathFor(info.Hash, PreviewView.Isometric), width) : null;
                var n = Interlocked.Increment(ref done);
                _ui.Post(_ =>
                {
                    if (item.Card is { } card) (card.Thumbnail, card.ThumbnailWidth, card.Problem) = (image, width, info.Error);
                    if (!ct.IsCancellationRequested && (n % 10 == 0 || n == work.Count))
                        _status.PreviewProgress = n == work.Count ? "" : $"Anteprime: {n} di {work.Count}";
                }, null);
            });
            // Ora gli hash ci sono tutti: si riconoscono anche i doppioni senza origine.
            if (work.Count > 0) await UpdateDuplicatesAsync();
        }
        catch (OperationCanceledException) { }

        string FullPath(ProjectCard c, ProjectFile f) => Path.Combine(c.Project.Root, c.Project.RelativePath, f.RelativePath);
    }

    /// <summary>Interrompe le anteprime, che altrimenti leggerebbero file in movimento.</summary>
    public void StopPreviews()
    {
        _previewRun?.Cancel();
        _status.PreviewProgress = "";
    }
}
