using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using ThreeDHelper.Core.Geometry;
using ThreeDHelper.Infrastructure.Library;

namespace ThreeDHelper.Infrastructure.Previews;

/// <summary>Crea e conserva le quattro viste di ogni modello, identificate dall'hash del contenuto.</summary>
public sealed class PreviewService(AppPaths paths, LibraryIndex index)
{
    public const int Size = 320;
    private const long HeavyFile = 40L << 20;
    private const long MaxFile = 1L << 30;
    private static readonly PreviewView[] Views = Enum.GetValues<PreviewView>();

    // Due modelli normali insieme; uno pesante occupa tutti i posti, così la memoria resta limitata.
    private const int Slots = 2;
    private readonly SemaphoreSlim _slots = new(Slots);
    private readonly SemaphoreSlim _acquire = new(1);
    // Due file uguali hanno le stesse immagini: le disegna uno solo, l'altro aspetta e le trova pronte.
    private readonly ConcurrentDictionary<string, Lock> _drawing = new();

    public string PathFor(string hash, PreviewView view) => Path.Combine(paths.Previews, hash[..2], $"{hash}-{view}-{PreviewRenderer.Version}.png");

    /// <summary>Anteprima già pronta di un file che ora può non essere raggiungibile. Non legge il file e non crea nulla.</summary>
    public PreviewInfo? FindCached(string file, long size, DateTime modifiedUtc) =>
        Find(file, size, modifiedUtc) is { Hash: { } hash } info && HasImages(hash) ? info : null;

    /// <summary>Lavora sempre fuori dal thread di chi chiama: anche solo cercare il file può attendere un disco lento. Un modello che non si può leggere dà un errore nel risultato, mai un'eccezione.</summary>
    public Task<PreviewInfo> GetAsync(string file, CancellationToken ct = default) => Task.Run(() => LoadAsync(file, ct), ct);

    private async Task<PreviewInfo> LoadAsync(string file, CancellationToken ct)
    {
        var info = new FileInfo(file);
        if (!info.Exists) return Failure("File non trovato.");
        var (length, modified) = (info.Length, info.LastWriteTimeUtc);
        if (Find(file, length, modified) is { } cached && (cached.Error is not null || HasImages(cached.Hash!))) return cached;
        if (length > MaxFile) return Failure("Il file supera 1 GB: anteprima non creata.");

        var needed = length > HeavyFile ? Slots : 1;
        await _acquire.WaitAsync(ct).ConfigureAwait(false);
        var taken = 0;
        try
        {
            for (; taken < needed; taken++) await _slots.WaitAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            if (taken > 0) _slots.Release(taken);
            throw;
        }
        finally
        {
            _acquire.Release();
        }
        try
        {
            var result = await Task.Run(() => Create(file, ct), ct).ConfigureAwait(false);
            Save(file, length, modified, result);
            return result;
        }
        catch (Exception e) when (e is InvalidDataException or NotSupportedException)
        {
            var failure = Failure(Problems.Describe(e));
            Save(file, length, modified, failure);
            return failure;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Errore temporaneo, per esempio un file aperto altrove, o imprevisto: riguarda solo questo modello. Non si salva, così si riprova.
            return Failure(Problems.Describe(e));
        }
        finally
        {
            _slots.Release(needed);
        }
    }

    // L'indice evita solo di rifare un lavoro: se non risponde le anteprime si creano lo stesso.
    private PreviewInfo? Find(string file, long size, DateTime modifiedUtc)
    {
        try { return index.FindPreview(file, size, modifiedUtc); }
        catch (IndexException) { return null; }
    }

    private PreviewInfo? Find(string hash)
    {
        try { return index.FindPreviewByHash(hash); }
        catch (IndexException) { return null; }
    }

    private void Save(string file, long size, DateTime modifiedUtc, PreviewInfo info)
    {
        try { index.SavePreview(file, size, modifiedUtc, info); }
        catch (IndexException) { }
    }

    private PreviewInfo Create(string file, CancellationToken ct)
    {
        string hash;
        // FileShare.Delete: un riordino può spostare il file anche durante la lettura.
        using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 1 << 16, FileOptions.SequentialScan))
            hash = Convert.ToHexStringLower(SHA256.HashData(stream));
        // Stesso contenuto già visto altrove, per esempio prima di un riordino.
        if (HasImages(hash) && Find(hash) is { } known) return known;
        var mesh = MeshLoader.Load(file, ct);
        lock (_drawing.GetOrAdd(hash, _ => new Lock()))
        {
            if (!HasImages(hash)) Draw(mesh, hash, ct);
        }
        var size = mesh.Bounds.Size;
        return new PreviewInfo(hash, mesh.TriangleCount, size.X, size.Y, size.Z, null);
    }

    private void Draw(Mesh mesh, string hash, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathFor(hash, default))!);
        try
        {
            Parallel.ForEach(Views, new ParallelOptions { CancellationToken = ct }, view =>
            {
                var target = PathFor(hash, view);
                var temp = $"{target}.{Guid.NewGuid():N}.tmp";
                try
                {
                    using (var output = File.Create(temp)) PngWriter.Write(output, PreviewRenderer.Render(mesh, view, Size, ct), Size, Size);
                    File.Move(temp, target, overwrite: true);
                }
                catch
                {
                    try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                    throw;
                }
            });
        }
        catch (AggregateException e)
        {
            // Parallel raggruppa gli errori: chi chiama riconosce solo quello vero, per esempio il disco pieno.
            ct.ThrowIfCancellationRequested();
            ExceptionDispatchInfo.Throw(e.InnerExceptions[0]);
        }
    }

    /// <summary>Elimina i .tmp lasciati nella cache da render interrotti o da versioni precedenti.</summary>
    public void CleanupTempFiles()
    {
        if (!Directory.Exists(paths.Previews)) return;
        foreach (var file in Directory.EnumerateFiles(paths.Previews, "*.tmp", SearchOption.AllDirectories))
            try { File.Delete(file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private bool HasImages(string hash) => Views.All(v => File.Exists(PathFor(hash, v)));

    private static PreviewInfo Failure(string message) => new(null, 0, 0, 0, 0, message);
}
