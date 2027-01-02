using System.IO;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Library;

namespace ThreeDHelper.Ui.ViewModels;

/// <summary>Testi ricorrenti, scritti allo stesso modo in tutte le viste.</summary>
internal static class Labels
{
    /// <summary>Nome leggibile di una cartella della libreria; il percorso completo resta nel tooltip.</summary>
    public static string RootLabel(string root) => Path.GetFileName(root.TrimEnd('\\')) is { Length: > 0 } name ? name : root;
    /// <summary>Solo fatti: lo stesso progetto, oppure quanti modelli uguali ci sono nell'altra copia.</summary>
    public static string Duplicate(ProjectCopy copy) => $"{(copy.IsCertain ? "già presente" : $"{copy.SharedModels} modelli uguali")} in «{RootLabel(copy.Project.Root)}»";
    public static string Count(int n, string one, string many) => $"{n} {(n == 1 ? one : many)}";
    public static string Projects(int n) => Count(n, "progetto", "progetti");
    public static string Models(int n) => Count(n, "modello", "modelli");
    public static string Author(string? name) => string.IsNullOrWhiteSpace(name) ? "Autore sconosciuto" : $"di {name}";
    public static string Code(string? code) => code is null ? "Senza codice Thingiverse" : $"Thingiverse {code}";
    public static string Category(string path) => path.Length == 0 ? "Senza categoria" : CategoryCatalog.TitleOf(path).Replace("\\", " › ");
}
