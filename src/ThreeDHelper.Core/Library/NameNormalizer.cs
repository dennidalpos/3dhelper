using System.Globalization;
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
            id = long.Parse(lead.Groups[1].Value, CultureInfo.InvariantCulture);
            name = name[lead.Length..];
        }
        else if (TrailingId().Match(name) is { Success: true } trail && trail.Index > 0)
        {
            id = long.Parse(trail.Groups[1].Value, CultureInfo.InvariantCulture);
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

    // Confini di parola dentro "TeaLight" e "LEDTea"; "iPhone" e "BTicino" restano interi.
    [GeneratedRegex(@"(?<=\p{Ll}{2})(?=\p{Lu})|(?<=\p{Lu}{2})(?=\p{Lu}\p{Ll}{2})")] private static partial Regex WordStart();

    /// <summary>Nome per il disco in snake_case: minuscole, cifre e trattini bassi, senza accenti né simboli.</summary>
    public static string Snake(string raw)
    {
        var builder = new StringBuilder(raw.Length);
        var isLatin = false;
        foreach (var c in WordStart().Replace(raw.Normalize(NormalizationForm.FormC), "_").Normalize(NormalizationForm.FormD))
        {
            // Gli accenti si tolgono solo alle lettere latine: in altre scritture cambierebbero la lettera.
            if (CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark)
            {
                if (!isLatin) builder.Append(c);
                continue;
            }
            isLatin = c < 0x250;
            if (char.IsLetterOrDigit(c) || char.IsSurrogate(c)) builder.Append(char.ToLowerInvariant(c));
            else if (builder.Length > 0 && builder[^1] != '_' && c is not ('\'' or '’')) builder.Append('_');
        }
        var name = builder.ToString().Normalize(NormalizationForm.FormC).Trim('_');
        if (name.Length > MaxLength) name = name[..(char.IsHighSurrogate(name[MaxLength - 1]) ? MaxLength - 1 : MaxLength)].Trim('_');
        if (name.Length == 0) return "senza_nome";
        return Reserved().IsMatch(name) ? "_" + name : name;
    }

    /// <summary>Aggiunge l'autore, per distinguere progetti con lo stesso nome. Null se l'autore manca o è già nel nome.</summary>
    public static string? WithAuthor(string name, string? author)
    {
        if (string.IsNullOrWhiteSpace(author)) return null;
        var suffix = "_" + Snake(author);
        return name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? null : name + suffix;
    }

    /// <summary>Nome di un file in snake_case, con l'estensione minuscola.</summary>
    public static string SnakeFile(string fileName) => Snake(Path.GetFileNameWithoutExtension(fileName)) + Path.GetExtension(fileName).ToLowerInvariant();

    /// <summary>Percorso in snake_case, per esempio di una categoria: "Lampade\Luna piena" diventa "lampade\luna_piena".</summary>
    public static string SnakePath(string path) =>
        string.Join('\\', path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Snake));
}
