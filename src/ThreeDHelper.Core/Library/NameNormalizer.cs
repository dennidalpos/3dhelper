using System.Text;
using System.Text.RegularExpressions;

namespace ThreeDHelper.Core.Library;

public readonly record struct ParsedName(string Name, long? ThingId);

public static partial class NameNormalizer
{
    public const int MaxLength = 80;
    private const string Fallback = "Senza nome";

    [GeneratedRegex(@"^(\d{5,8})[_ ]+(?=\D)")] private static partial Regex LeadingId();
    [GeneratedRegex(@"(?:[_ ]|\s-\s)+(\d{5,8})(?: \(\d+\))?$")] private static partial Regex TrailingId();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"^(con|prn|aux|nul|com[0-9¹²³]|lpt[0-9¹²³])(\..*)?$", RegexOptions.IgnoreCase)] private static partial Regex Reserved();

    /// <summary>Separa il nome leggibile dall'ID Thingiverse, che nei download è in testa o in coda.</summary>
    public static ParsedName ParseFolder(string raw)
    {
        var name = raw.Trim();
        long? id = null;
        if (LeadingId().Match(name) is { Success: true } lead)
        {
            id = long.Parse(lead.Groups[1].Value);
            name = name[lead.Length..];
        }
        else if (TrailingId().Match(name) is { Success: true } trail && trail.Index > 0)
        {
            id = long.Parse(trail.Groups[1].Value);
            name = name[..trail.Index];
        }
        return new ParsedName(Clean(name), id);
    }

    /// <summary>Rende valido e leggibile un nome di cartella o di file senza estensione.</summary>
    public static string Clean(string raw)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new StringBuilder(raw.Length);
        foreach (var c in raw.Normalize(NormalizationForm.FormC))
            builder.Append(c is '_' or '+' || char.IsControl(c) || Array.IndexOf(invalid, c) >= 0 ? ' ' : c);
        var name = Trim(Spaces().Replace(builder.ToString(), " "));
        if (name.Length > MaxLength)
        {
            var end = char.IsHighSurrogate(name[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
            name = Trim(name[..end]);
        }
        if (name.Length == 0) return Fallback;
        return Reserved().IsMatch(name) ? "_" + name : name;

        static string Trim(string s) => s.Trim(' ', '-', '.', ';', ',');
    }

    /// <summary>Aggiunge l'autore, per distinguere progetti con lo stesso nome. Null se l'autore manca o è già nel nome.</summary>
    public static string? WithAuthor(string name, string? author)
    {
        if (string.IsNullOrWhiteSpace(author)) return null;
        var suffix = $" ({Clean(author)})";
        return name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? null : name + suffix;
    }

    /// <summary>Pulisce il nome di un file di modello; gli altri file restano invariati.</summary>
    public static string CleanFileName(string fileName)
    {
        if (!Path.GetExtension(fileName).ToLowerInvariant().Equals(".stl") && !Path.GetExtension(fileName).ToLowerInvariant().Equals(".3mf"))
            return fileName;
        return Clean(Path.GetFileNameWithoutExtension(fileName)) + Path.GetExtension(fileName).ToLowerInvariant();
    }

    /// <summary>Pulisce un percorso di categoria come "lampade\luna".</summary>
    public static string CleanCategory(string category) =>
        string.Join('\\', category.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Clean));
}
