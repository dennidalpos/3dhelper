using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure;
using ThreeDHelper.Infrastructure.Library;

namespace ThreeDHelper.Ui.ViewModels;

/// <summary>Albero della libreria e categorie.</summary>
public sealed partial class LibraryViewModel
{
    private const string PersonalSection = "Le tue categorie";
    private const string SiteSection = "Categorie Thingiverse";

    private void BuildTree()
    {
        var expanded = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        Walk(Tree);
        Tree.Clear();
        Tree.Add(new TreeNode(NodeKind.All, "Tutti i progetti", "") { Count = Cards.Count });
        Tree.Add(new TreeNode(NodeKind.Favorites, "Preferiti", "") { Count = Cards.Count(c => c.Project.Metadata.Favorite) });
        var personal = new TreeNode(NodeKind.Section, PersonalSection, "") { IsExpanded = expanded.GetValueOrDefault(PersonalSection, true) };
        var site = new TreeNode(NodeKind.Section, SiteSection, "") { IsExpanded = expanded.GetValueOrDefault(SiteSection, true) };
        Tree.Add(personal);
        Tree.Add(site);
        var nodes = new Dictionary<string, TreeNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in CategoryPaths) Node(path);
        var repeated = Cards.GroupBy(c => c.Project.Name, StringComparer.CurrentCultureIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        var many = Roots.Count > 1;
        foreach (var card in Cards.OrderBy(c => c.Project.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var p = card.Project;
            var parent = Node(p.Category);
            for (var path = p.Category; path.Length > 0; path = Path.GetDirectoryName(path) ?? "") Node(path).Count++;
            if (p.Category.Length == 0) parent.Count++;
            (CategoryCatalog.Contains(p.Category) ? site : personal).Count++;
            // L'autore distingue i progetti con lo stesso nome; la cartella distingue i file sciolti di ogni radice.
            var label = repeated.Contains(p.Name) && p.Metadata.Author is { Length: > 0 } author ? $"{p.Name} · {author}" : p.Name;
            if (many && p.IsLoose) label += $" · {Labels.RootLabel(p.Root)}";
            parent.Children.Add(new TreeNode(NodeKind.Project, label, p.RelativePath) { Root = p.Root, IsAvailable = card.IsAvailable, Category = card.Category });
        }
        if (_node is not null)
        {
            var selected = Find(Tree);
            // Categoria tolta, rinominata o svuotata: il vecchio filtro mostrerebbe una libreria vuota.
            if (selected is null) (_node, selected) = (null, Tree[0]);
            else _node = selected; // un progetto può aver cambiato categoria
            selected.IsSelected = true;
        }
        ShowPosition();

        TreeNode Node(string path)
        {
            var key = NameNormalizer.SnakePath(path);
            if (nodes.TryGetValue(key, out var node)) return node;
            var parent = Path.GetDirectoryName(path) is { Length: > 0 } up ? Node(up) : CategoryCatalog.Contains(path) ? site : personal;
            node = new TreeNode(NodeKind.Category, path.Length == 0 ? "Senza categoria" : Path.GetFileName(CategoryCatalog.TitleOf(path)), path) { IsExpanded = expanded.GetValueOrDefault(path.Length == 0 ? "Senza categoria" : path) };
            nodes.Add(key, node);
            parent.Children.Add(node);
            return node;
        }

        void Walk(IEnumerable<TreeNode> list)
        {
            foreach (var n in list)
            {
                expanded[n.Path.Length == 0 ? n.Label : n.Path] = n.IsExpanded;
                Walk(n.Children);
            }
        }

        TreeNode? Find(IEnumerable<TreeNode> list)
        {
            foreach (var n in list)
                if ((n.IsSame(_node) ? n : Find(n.Children)) is { } found) return found;
            return null;
        }
    }

    private List<TreeNode> _position = [];
    private string? _shownPosition;
    /// <summary>La vista la collega allo scorrimento dell'albero: voci dalla sezione al progetto aperto.</summary>
    internal Action<IReadOnlyList<TreeNode>>? RevealPosition { get; set; }

    partial void OnDetailChanged(DetailViewModel? value) => ShowPosition();

    /// <summary>Evidenzia nell'albero dove si trova il progetto aperto. La voce scelta, che filtra l'elenco, non cambia.</summary>
    private void ShowPosition()
    {
        foreach (var node in _position) (node.IsCurrent, node.IsOnPath) = (false, false);
        _position = Detail is { } open ? Trail(Tree, open.Project) : [];
        if (_position.Count == 0)
        {
            if (Detail is null) _shownPosition = null;
            return;
        }
        foreach (var node in _position) node.IsOnPath = true;
        _position[^1].IsCurrent = true;
        // I rami si aprono solo quando il progetto o la sua categoria cambiano: una rilettura non riapre quelli chiusi a mano.
        var place = $"{Key(Detail!.Project)}|{Detail.Project.Category}";
        if (place != _shownPosition)
            foreach (var node in _position.SkipLast(1)) node.IsExpanded = true;
        _shownPosition = place;
        if (_position.SkipLast(1).All(n => n.IsExpanded)) RevealPosition?.Invoke(_position);

        static List<TreeNode> Trail(IEnumerable<TreeNode> nodes, Project project)
        {
            foreach (var node in nodes)
            {
                if (node.Kind == NodeKind.Project && node.Root.Equals(project.Root, StringComparison.OrdinalIgnoreCase) && node.Path.Equals(project.RelativePath, StringComparison.OrdinalIgnoreCase)) return [node];
                if (Trail(node.Children, project) is { Count: > 0 } inner) return [node, .. inner];
            }
            return [];
        }
    }

    public void SelectNode(TreeNode? node)
    {
        if (node is null) return;
        // Dopo una rilettura l'albero riseleziona lo stesso nodo: non è una scelta dell'utente.
        var same = node.IsSame(_node);
        _node = node;
        RenameCategoryCommand.NotifyCanExecuteChanged();
        RemoveCategoryCommand.NotifyCanExecuteChanged();
        if (same) return;
        var card = node.Kind == NodeKind.Project ? FindCard(node.Root, node.Path) : null;
        // Il progetto scelto si deve vedere: ricerca e cartella che lo nascondono non valgono più.
        if (card is not null && !Matches(card)) (SearchText, RootFilter) = ("", "");
        ApplyFilter();
        if (card is not null) SelectedCard = card;
    }

    [RelayCommand]
    private async Task AddCategoryAsync()
    {
        if (ImportRoot is not { } root) return;
        var start = _node is { Kind: NodeKind.Category, Path.Length: > 0 } ? CategoryCatalog.TitleOf(_node.Path) + "\\" : "";
        var dialog = new Views.CategoryDialog("Nuova categoria", "Scegli una categoria di Thingiverse o scrivine una tua. Usa \\ per le sottocategorie.", "Crea", start, Categories, AvailableRoots) { Owner = Application.Current.MainWindow };
        if ((Views.CategoryDialog.ShowHook is { } hook ? hook(dialog) : dialog.ShowDialog()) != true) return;
        var name = dialog.Category; // si legge qui: la modifica gira su un altro thread
        root = dialog.Root ?? root;
        await ChangeCategoriesAsync(() => $"Categoria creata: {Labels.Category(CategoryFolders.Create(root, name))}.");
    }

    private bool CanChangeCategory => _node is { Kind: NodeKind.Category, Path.Length: > 0 } && !CategoryCatalog.IsFixed(_node.Path);

    [RelayCommand(CanExecute = nameof(CanChangeCategory))]
    private async Task RenameCategoryAsync()
    {
        if (!HasRoot || _node is not { } node) return;
        var dialog = new Views.CategoryDialog("Rinomina categoria", $"Nuovo nome per «{node.Label}». I progetti al suo interno si spostano con la cartella.", "Rinomina", CategoryCatalog.TitleOf(node.Path), Categories) { Owner = Application.Current.MainWindow };
        if ((Views.CategoryDialog.ShowHook is { } hook ? hook(dialog) : dialog.ShowDialog()) != true) return;
        var name = dialog.Category;
        if (!await ConfirmLeaveAsync()) return;
        StopPreviews();
        var roots = AvailableRoots;
        var absent = _unavailable.Where(r => _folders.GetValueOrDefault(r, []).Concat(ProjectsIn(r).Select(p => p.Category)).Any(c => CategoryFolders.IsIn(NameNormalizer.SnakePath(c), NameNormalizer.SnakePath(node.Path)))).ToList();
        List<PendingRename> waiting = [];
        var clean = "";
        // La categoria è unificata: si rinomina in ogni cartella della libreria che la contiene.
        await ChangeCategoriesAsync(() =>
        {
            var places = roots.Select(r => (Root: r, LibraryScanner.Scan(r).Projects))
                .Where(p => Directory.Exists(Path.Combine(p.Root, node.Path)) || p.Projects.Any(x => x.Metadata.Category is { } c && CategoryFolders.IsIn(c, node.Path))).ToList();
            if (places.Count > 0) clean = CategoryFolders.Rename(_paths, node.Path, name, places);
            waiting = [.. absent.Where(r => clean.Length > 0 && !clean.Equals(node.Path, StringComparison.Ordinal)).Select(r => new PendingRename(r, node.Path, clean))];
            return clean.Length == 0 ? throw new IOException("La categoria è solo in una cartella non disponibile: ricollegala per rinominarla.") : $"Categoria rinominata: {Labels.Category(clean)}.{(waiting.Count == 0 ? "" : $" In {string.Join(", ", waiting.Select(w => $"«{Labels.RootLabel(w.Root)}»"))}, scollegata, verrà proposta al suo ritorno.")}";
        }, () =>
        {
            // Una rinomina già in attesa verso questa categoria segue il nuovo nome.
            if (waiting.Count > 0 || _settings.Current.PendingRenames.Count > 0)
                _settings.Update(s => s with
                {
                    PendingRenames = [.. s.PendingRenames.Select(r => clean.Length > 0 && CategoryFolders.IsIn(r.To, node.Path) ? r with { To = clean + r.To[node.Path.Length..] } : r)
                    .Where(r => !waiting.Any(w => w.Root == r.Root && w.From == r.From)), .. waiting]
                });
        });
    }

    [RelayCommand(CanExecute = nameof(CanChangeCategory))]
    private async Task RemoveCategoryAsync()
    {
        if (!HasRoot || _node is not { } node) return;
        await ChangeCategoriesAsync(() =>
        {
            foreach (var r in Roots.ToList())
                if (Directory.Exists(Path.Combine(r, node.Path))) CategoryFolders.Remove(r, node.Path);
            return $"Categoria tolta: {node.Label}.";
        });
    }

    private async Task ChangeCategoriesAsync(Func<string> change, Action? done = null)
    {
        var message = "";
        await RunExclusiveAsync(() => _status.RunAsync("Modifica delle categorie…", async () => message = await Task.Run(change)));
        if (message.Length == 0) return; // l'errore è già nella barra
        done?.Invoke();
        await RefreshAsync();
        _status.Message = message;
    }
}
