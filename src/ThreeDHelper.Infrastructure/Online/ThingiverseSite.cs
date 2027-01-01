using System.Text.RegularExpressions;
using ThreeDHelper.Core.Library;

namespace ThreeDHelper.Infrastructure.Online;

public enum SiteSession { Unknown, SignedOut, SignedIn, Check }

/// <summary>Indirizzi e pagine di Thingiverse visti nel browser dell'app. L'API non si usa: il controllo anti-bot la blocca prima di leggere il token.</summary>
public static partial class ThingiverseSite
{
    public const string Home = "https://www.thingiverse.com/";
    public const string Login = Home + "login";

    [GeneratedRegex(@"^/thing:(\d{1,12})(?:/|$)")] private static partial Regex ThingPath();
    [GeneratedRegex(@"^(?<title>.+) by (?<author>.+?) - Thingiverse$")] private static partial Regex ThingTitle();

    public static bool IsSite(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
        && (uri.Host.Equals("thingiverse.com", StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith(".thingiverse.com", StringComparison.OrdinalIgnoreCase));

    /// <summary>Cookie del sito da conservare tra un avvio e l'altro. Quelli del controllo anti-bot seguono le loro regole.</summary>
    public static bool IsSessionCookie(string domain, string name) =>
        IsSite("https://" + domain.TrimStart('.')) && !name.StartsWith("cf_", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("_cf", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("__cf", StringComparison.OrdinalIgnoreCase);

    public static string SearchUrl(string query, int? category = null)
    {
        var parts = new List<string>();
        if (query.Trim().Length > 0) parts.Add("q=" + Uri.EscapeDataString(query.Trim()));
        if (category is { } id) parts.Add($"category_id={id}");
        return Home + "search?" + string.Join('&', parts.Append("type=things"));
    }

    /// <summary>Nome, autore e origine dalla pagina di un progetto; null per le altre pagine.</summary>
    public static ProjectMetadata? ReadPage(string? url, string? title)
    {
        if (!IsSite(url) || ThingPath().Match(new Uri(url!).AbsolutePath) is not { Success: true } thing) return null;
        var metadata = new ProjectMetadata { SourceUrl = $"{Home}thing:{thing.Groups[1].Value}", SourceConfirmed = true };
        return ThingTitle().Match(title ?? "") is { Success: true } t
            ? metadata with { Name = t.Groups["title"].Value.Trim(), Author = t.Groups["author"].Value.Trim() }
            : metadata;
    }

    /// <summary>Script che guarda solo se la pagina mostra i collegamenti per accedere. Non legge cookie né dati dell'account.</summary>
    public const string SessionScript = """
        (() => {
          if (document.querySelector('#challenge-form, #challenge-running, script[src*="/cdn-cgi/challenge-platform/"][src*="orchestrate"]')) return 'check';
          if (!document.querySelector('a[href^="/search"], a[href="/"]')) return 'unknown';
          return document.querySelector('a[href^="/login"], a[href^="/register"]') ? 'out' : 'in';
        })()
        """;

    public static SiteSession ParseSession(string? json) => json switch
    {
        "\"in\"" => SiteSession.SignedIn,
        "\"out\"" => SiteSession.SignedOut,
        "\"check\"" => SiteSession.Check,
        _ => SiteSession.Unknown,
    };
}
