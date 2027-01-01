using System.Text.RegularExpressions;

namespace ThreeDHelper.Core.Library;

/// <summary>Estrae i dati dai file README.txt e LICENSE.txt inclusi negli ZIP di Thingiverse (il contenuto a volte è scambiato).</summary>
public static partial class ReadmeParser
{
    [GeneratedRegex(@"^(?<title>.+) by (?<author>.+?) on Thingiverse: (?<url>https?://(?:www\.)?thingiverse\.com/thing:\d+)", RegexOptions.Multiline)]
    private static partial Regex Origin();

    [GeneratedRegex(@"created by Thingiverse user (?<author>.+?), and is licensed under (?<license>.+?)\.?\s*$", RegexOptions.Multiline)]
    private static partial Regex License();

    // Formato più vecchio: indirizzo su una riga, "Titolo by Autore is licensed under the ... license." sulla successiva.
    [GeneratedRegex(@"^(?<url>https?://(?:www\.)?thingiverse\.com/thing:\d+)\s*\n(?<title>.+) by (?<author>.+?) is licensed under the (?<license>.+?) license\.?\s*$", RegexOptions.Multiline)]
    private static partial Regex OldFormat();

    public static ProjectMetadata Apply(ProjectMetadata metadata, string text)
    {
        if (OldFormat().Match(text) is { Success: true } old)
            metadata = metadata with
            {
                SourceUrl = metadata.SourceConfirmed ? metadata.SourceUrl : old.Groups["url"].Value.Replace("http://", "https://"),
                SourceConfirmed = true,
                Author = metadata.Author ?? old.Groups["author"].Value.Trim(),
                License = metadata.License ?? old.Groups["license"].Value.Trim(),
            };
        if (Origin().Match(text) is { Success: true } o)
            metadata = metadata with
            {
                SourceUrl = metadata.SourceConfirmed ? metadata.SourceUrl : o.Groups["url"].Value,
                SourceConfirmed = true,
                Author = metadata.Author ?? o.Groups["author"].Value.Trim(),
            };
        if (License().Match(text) is { Success: true } l)
            metadata = metadata with
            {
                Author = metadata.Author ?? l.Groups["author"].Value.Trim(),
                License = metadata.License ?? l.Groups["license"].Value.Trim(),
            };
        return metadata;
    }
}
