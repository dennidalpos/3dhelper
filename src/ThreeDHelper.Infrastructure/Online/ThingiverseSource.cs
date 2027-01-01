using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using ThreeDHelper.Core.Sources;

namespace ThreeDHelper.Infrastructure.Online;

public sealed partial class ThingiverseSource(HttpClient http, ITokenStore tokens) : IModelSource
{
    private const string Api = "https://api.thingiverse.com";
    private const int PageSize = 30;

    [GeneratedRegex("<[^>]+>")] private static partial Regex Tags();

    public string Name => "Thingiverse";

    public static string SearchUrl(string query) => $"https://www.thingiverse.com/search?q={Uri.EscapeDataString(query)}&type=things";

    public async Task<SearchPage> SearchAsync(string query, int page, CancellationToken ct)
    {
        using var json = await GetAsync($"/search/{Uri.EscapeDataString(query.Trim())}?type=things&per_page={PageSize}&page={page}", ct).ConfigureAwait(false);
        return Parse(() =>
        {
            var root = json.RootElement;
            var hits = root.ValueKind == JsonValueKind.Array ? root : root.GetProperty("hits");
            var items = hits.EnumerateArray().Select(ToModel).ToList();
            var hasMore = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("total", out var total) && total.TryGetInt64(out var count)
                ? (long)page * PageSize < count
                : items.Count == PageSize;
            return new SearchPage(items, page, hasMore);
        });
    }

    public async Task<SourceDetails> GetDetailsAsync(string id, CancellationToken ct)
    {
        using var json = await GetAsync($"/things/{Id(id)}", ct).ConfigureAwait(false);
        return Parse(() =>
        {
            var root = json.RootElement;
            var tags = root.TryGetProperty("tags", out var list) && list.ValueKind == JsonValueKind.Array
                ? list.EnumerateArray().Select(t => Text(t, "name")).Where(t => t.Length > 0).ToList()
                : [];
            return new SourceDetails(ToModel(root), WebUtility.HtmlDecode(Tags().Replace(Text(root, "description"), " ")).Trim(), Text(root, "license"), tags);
        });
    }

    public async Task<IReadOnlyList<SourceFile>> GetFilesAsync(string id, CancellationToken ct)
    {
        using var json = await GetAsync($"/things/{Id(id)}/files", ct).ConfigureAwait(false);
        return Parse<IReadOnlyList<SourceFile>>(() => json.RootElement.EnumerateArray().Select(f => new SourceFile(
            f.GetProperty("id").GetRawText(), Text(f, "name"),
            f.TryGetProperty("size", out var size) && size.TryGetInt64(out var bytes) ? bytes : 0,
            Text(f, "download_url"))).ToList());
    }

    public async Task DownloadAsync(SourceFile file, Stream destination, IProgress<long>? progress, CancellationToken ct)
    {
        // Il token va solo all'API ufficiale, mai a un indirizzo ricevuto nella risposta.
        if (!Uri.TryCreate(file.DownloadUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || (uri.Host != "thingiverse.com" && !uri.Host.EndsWith(".thingiverse.com", StringComparison.OrdinalIgnoreCase)))
            throw new SourceException(SourceError.InvalidResponse, "Indirizzo di download non valido.");
        using var response = await SendAsync(uri, uri.Host.Equals("api.thingiverse.com", StringComparison.OrdinalIgnoreCase), ct).ConfigureAwait(false);
        try
        {
            await using var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            var buffer = new byte[1 << 16];
            long total = 0;
            for (int n; (n = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0;)
            {
                await destination.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                total += n;
                progress?.Report(total);
            }
            if (response.Content.Headers.ContentLength is { } expected && expected != total)
                throw new SourceException(SourceError.Network, "Download incompleto.");
        }
        catch (Exception e) when (e is HttpRequestException or HttpIOException)
        {
            throw new SourceException(SourceError.Network, "Connessione interrotta durante il download.", e);
        }
    }

    private async Task<JsonDocument> GetAsync(string path, CancellationToken ct)
    {
        using var response = await SendAsync(new Uri(Api + path), true, ct).ConfigureAwait(false);
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            return await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        }
        catch (JsonException e)
        {
            throw new SourceException(SourceError.InvalidResponse, "Thingiverse ha inviato una risposta non valida.", e);
        }
        catch (Exception e) when (e is HttpRequestException or HttpIOException)
        {
            throw new SourceException(SourceError.Network, "Connessione interrotta.", e);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(Uri uri, bool authorize, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.UserAgent.ParseAdd("3dhelper");
        if (authorize)
        {
            var token = tokens.Read();
            if (string.IsNullOrWhiteSpace(token)) throw new SourceException(SourceError.MissingToken, "Inserisci il token Thingiverse nelle Impostazioni.");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException e)
        {
            throw new SourceException(SourceError.Network, "Thingiverse non è raggiungibile. Controlla la connessione.", e);
        }
        catch (TaskCanceledException e) when (!ct.IsCancellationRequested)
        {
            throw new SourceException(SourceError.Network, "Thingiverse non ha risposto in tempo.", e);
        }
        if (response.IsSuccessStatusCode) return response;
        var status = response.StatusCode;
        // Cloudflare risponde al posto dell'API: il token non è stato esaminato e l'app non aggira il controllo.
        if (response.Headers.TryGetValues("cf-mitigated", out var mitigated) && mitigated.Contains("challenge"))
        {
            response.Dispose();
            throw new SourceException(SourceError.AccessDenied, "Il controllo anti-bot di Thingiverse blocca l'app; il token non c'entra. Usa \"Apri la ricerca nel browser\" e importa lo ZIP.");
        }
        string reason;
        using (response) reason = status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden ? await ReasonAsync(response, ct).ConfigureAwait(false) : "";
        throw status switch
        {
            HttpStatusCode.Unauthorized => new SourceException(SourceError.InvalidToken, $"Thingiverse non riconosce il token: ricopia l'App Token nelle Impostazioni{reason}."),
            HttpStatusCode.Forbidden => new SourceException(SourceError.AccessDenied, $"Thingiverse ha negato l'accesso a questa richiesta{reason}."),
            HttpStatusCode.TooManyRequests => new SourceException(SourceError.RateLimited, "Troppe richieste a Thingiverse. Riprova tra qualche minuto."),
            HttpStatusCode.NotFound => new SourceException(SourceError.NotFound, "Elemento non trovato su Thingiverse."),
            _ => new SourceException(SourceError.Network, $"Thingiverse ha risposto con errore {(int)status}."),
        };
    }

    /// <summary>Codice d'errore dichiarato dall'API, per esempio INVALID_ACCESS_TOKEN. Accetta solo un codice breve, mai testo libero.</summary>
    private static async Task<string> ReasonAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            if (json.RootElement.ValueKind != JsonValueKind.Object) return "";
            var type = Text(json.RootElement, "type");
            return type.Length is > 0 and <= 60 && type.All(c => char.IsAsciiLetterUpper(c) || c == '_') ? $" ({type})" : "";
        }
        catch (Exception e) when (e is JsonException or HttpRequestException or IOException)
        {
            return " (risposta non riconosciuta)";
        }
    }

    private static SourceModel ToModel(JsonElement e)
    {
        var id = e.GetProperty("id").GetRawText().Trim('"');
        var author = e.TryGetProperty("creator", out var creator) && creator.ValueKind == JsonValueKind.Object ? Text(creator, "name") : "";
        var thumbnail = Text(e, "preview_image") is { Length: > 0 } preview ? preview : Text(e, "thumbnail");
        return new SourceModel(id, Text(e, "name"), author, thumbnail.StartsWith("https://", StringComparison.Ordinal) ? thumbnail : null, $"https://www.thingiverse.com/thing:{id}");
    }

    private static string Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    private static string Id(string id) => id.All(char.IsAsciiDigit) && id.Length > 0 ? id : throw new ArgumentException("ID non valido.", nameof(id));

    private static T Parse<T>(Func<T> parse)
    {
        try { return parse(); }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new SourceException(SourceError.InvalidResponse, "Thingiverse ha inviato dati in un formato inatteso.", e);
        }
    }
}
