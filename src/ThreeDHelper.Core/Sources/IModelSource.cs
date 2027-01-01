namespace ThreeDHelper.Core.Sources;

public sealed record SourceModel(string Id, string Title, string Author, string? ThumbnailUrl, string PageUrl);

public sealed record SourceDetails(SourceModel Model, string Description, string License, IReadOnlyList<string> Tags);

public sealed record SourceFile(string Id, string Name, long Size, string DownloadUrl);

public sealed record SearchPage(IReadOnlyList<SourceModel> Items, int Page, bool HasMore);

public enum SourceError { MissingToken, InvalidToken, AccessDenied, RateLimited, NotFound, Network, InvalidResponse }

public sealed class SourceException(SourceError error, string message, Exception? inner = null) : Exception(message, inner)
{
    public SourceError Error { get; } = error;
}

/// <summary>Un sito di modelli 3D. Per aggiungerne uno basta una nuova implementazione.</summary>
public interface IModelSource
{
    string Name { get; }
    Task<SearchPage> SearchAsync(string query, int page, CancellationToken ct);
    Task<SourceDetails> GetDetailsAsync(string id, CancellationToken ct);
    Task<IReadOnlyList<SourceFile>> GetFilesAsync(string id, CancellationToken ct);
    Task DownloadAsync(SourceFile file, Stream destination, IProgress<long>? progress, CancellationToken ct);
}
