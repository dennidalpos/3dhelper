using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ThreeDHelper.Ui.ViewModels;

public enum NodeKind { All, Favorites, Section, Category, Project }

public sealed partial class TreeNode(NodeKind kind, string label, string path) : ObservableObject
{
    public NodeKind Kind { get; } = kind;
    public string Label { get; } = label;
    public string Path { get; } = path;
    /// <summary>Cartella della libreria, solo per i nodi progetto: le categorie sono unificate.</summary>
    public string Root { get; init; } = "";
    public int Count { get; set; }
    /// <summary>Solo per i nodi progetto: la categoria mostrata nella griglia quando lo si sceglie.</summary>
    public string Category { get; init; } = "";
    public string Text => Kind == NodeKind.Project ? Label : $"{Label} ({Count})";
    public string Tip => Kind == NodeKind.Project ? System.IO.Path.Combine(Root, Path) : Text;
    public FontWeight Weight => Kind is NodeKind.Project or NodeKind.Category ? FontWeights.Normal : FontWeights.SemiBold;
    public bool IsAvailable { get; init; } = true;
    /// <summary>Le categorie vuote e i progetti non disponibili restano visibili ma in secondo piano.</summary>
    public double Opacity => !IsAvailable || (Kind == NodeKind.Category && Count == 0) ? 0.6 : 1;
    public ObservableCollection<TreeNode> Children { get; } = [];
    [ObservableProperty] public partial bool IsExpanded { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
    /// <summary>È il progetto aperto.</summary>
    [ObservableProperty] public partial bool IsCurrent { get; set; }
    /// <summary>È il progetto aperto o una delle voci che lo contengono.</summary>
    [ObservableProperty] public partial bool IsOnPath { get; set; }

    public bool IsSame(TreeNode? other) => other is not null && Kind == other.Kind && Label == other.Label
        && Path.Equals(other.Path, StringComparison.OrdinalIgnoreCase) && Root.Equals(other.Root, StringComparison.OrdinalIgnoreCase);
}

/// <summary>Voce del filtro per cartella: il percorso vuoto mostra tutte le cartelle.</summary>
public sealed record RootChoice(string Path)
{
    public string Label => Path.Length == 0 ? "Tutte le cartelle" : Labels.RootLabel(Path);
}
