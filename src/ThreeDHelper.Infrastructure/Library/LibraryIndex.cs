using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using ThreeDHelper.Core.Library;

namespace ThreeDHelper.Infrastructure.Library;

public sealed record PreviewInfo(string? Hash, int Triangles, float SizeX, float SizeY, float SizeZ, string? Error);

/// <summary>L'indice non si può usare in questo momento. Il messaggio è pronto per l'utente.</summary>
public sealed class IndexException(string message, Exception inner) : IOException(message, inner);

/// <summary>Indice SQLite ricostruibile: serve solo ad avviare l'app e mostrare le anteprime senza rileggere tutto.</summary>
public sealed class LibraryIndex : IDisposable
{
    private const int SchemaVersion = 1;
    private readonly string _connection;
    // Chiudendo l'ultima connessione SQLite riversa il registro WAL nell'indice e aspetta il disco, che se è occupato può metterci secondi.
    // Questa resta aperta finché vive l'indice, così succede una volta sola.
    private SqliteConnection? _guard;
    // Ricreare l'indice richiede che nessuno lo stia usando.
    private readonly ReaderWriterLockSlim _gate = new();
    private readonly AppPaths _paths;
    private int _rebuilds;

    public LibraryIndex(AppPaths paths)
    {
        _paths = paths;
        _connection = new SqliteConnectionStringBuilder { DataSource = paths.Database, Pooling = false, DefaultTimeout = 5 }.ToString();
        try
        {
            Initialize();
        }
        catch (SqliteException)
        {
            // Un indice danneggiato non contiene dati dell'utente: si ricrea.
            DeleteFiles();
            Initialize();
        }
        _guard = Open();
    }

    public void Dispose() => _guard?.Dispose();

    private void DeleteFiles()
    {
        foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(_paths.Database + suffix);
    }

    /// <summary>Esegue un'operazione sull'indice. Se lo trova danneggiato lo ricrea vuoto e riprova: la prossima lettura della libreria lo riempie.</summary>
    private T Use<T>(Func<SqliteConnection, T> action)
    {
        for (var retried = false; ; retried = true)
        {
            var seen = _rebuilds;
            try
            {
                _gate.EnterReadLock();
                try
                {
                    seen = _rebuilds;
                    using var db = Open();
                    return action(db);
                }
                finally { _gate.ExitReadLock(); }
            }
            // SQLITE_CORRUPT, SQLITE_NOTADB
            catch (SqliteException e) when (!retried && e.SqliteErrorCode is 11 or 26) { Rebuild(seen, e); }
            catch (SqliteException e)
            {
                throw new IndexException(e.SqliteErrorCode switch
                {
                    // SQLITE_BUSY, SQLITE_LOCKED
                    5 or 6 => "L'indice della libreria è occupato da un altro programma: riprova.",
                    // SQLITE_FULL
                    13 => "Lo spazio su disco è esaurito: l'indice della libreria non è stato aggiornato.",
                    _ => $"L'indice della libreria non si può usare (errore SQLite {e.SqliteErrorCode}).",
                }, e);
            }
        }
    }

    private void Rebuild(int seen, SqliteException cause)
    {
        _gate.EnterWriteLock();
        try
        {
            if (seen != _rebuilds) return; // l'ha già ricreato un'altra operazione
            _guard?.Dispose();
            _guard = null;
            DeleteFiles();
            Initialize();
            _guard = Open();
            _rebuilds++;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException)
        {
            throw new IndexException("L'indice della libreria è danneggiato e non si può ricreare: chiudi gli altri programmi che lo usano e riapri 3dhelper.", cause);
        }
        finally { _gate.ExitWriteLock(); }
    }

    private void Initialize()
    {
        using var db = Open();
        using var version = db.CreateCommand();
        version.CommandText = "PRAGMA user_version";
        if (Convert.ToInt32(version.ExecuteScalar(), CultureInfo.InvariantCulture) != SchemaVersion)
            Execute(db, $"""
                DROP TABLE IF EXISTS projects; DROP TABLE IF EXISTS previews;
                CREATE TABLE projects(root TEXT NOT NULL COLLATE NOCASE, path TEXT NOT NULL COLLATE NOCASE, json TEXT NOT NULL, PRIMARY KEY(root, path));
                CREATE TABLE previews(path TEXT PRIMARY KEY COLLATE NOCASE, size INTEGER NOT NULL, modified INTEGER NOT NULL,
                    hash TEXT, triangles INTEGER NOT NULL, x REAL NOT NULL, y REAL NOT NULL, z REAL NOT NULL, error TEXT);
                CREATE INDEX previews_hash ON previews(hash);
                PRAGMA user_version = {SchemaVersion};
                """);
    }

    public IReadOnlyList<Project> LoadProjects(string root) => Use(db =>
    {
        using var command = db.CreateCommand();
        command.CommandText = "SELECT json FROM projects WHERE root = $root ORDER BY path";
        command.Parameters.AddWithValue("$root", root);
        var result = new List<Project>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            if (JsonSerializer.Deserialize<Project>(reader.GetString(0)) is { } project) result.Add(project with { Root = root });
        return result;
    });

    public void ReplaceProjects(string root, IEnumerable<Project> projects) => Use(db =>
    {
        using var transaction = db.BeginTransaction();
        using var clear = db.CreateCommand();
        clear.CommandText = "DELETE FROM projects WHERE root = $root";
        clear.Parameters.AddWithValue("$root", root);
        clear.ExecuteNonQuery();
        using var insert = db.CreateCommand();
        insert.CommandText = "INSERT INTO projects VALUES($root, $path, $json)";
        insert.Parameters.AddWithValue("$root", root);
        var path = insert.Parameters.Add("$path", SqliteType.Text);
        var json = insert.Parameters.Add("$json", SqliteType.Text);
        foreach (var project in projects)
        {
            path.Value = project.RelativePath;
            json.Value = JsonSerializer.Serialize(project);
            insert.ExecuteNonQuery();
        }
        transaction.Commit();
        return true;
    });

    public PreviewInfo? FindPreview(string path, long size, DateTime modifiedUtc) => Use(db =>
    {
        using var command = db.CreateCommand();
        command.CommandText = "SELECT hash, triangles, x, y, z, error FROM previews WHERE path = $path AND size = $size AND modified = $modified";
        command.Parameters.AddWithValue("$path", path);
        command.Parameters.AddWithValue("$size", size);
        command.Parameters.AddWithValue("$modified", modifiedUtc.Ticks);
        return ReadPreview(command);
    });

    /// <summary>Hash dei modelli già letti, per percorso. Dimensione e data dicono se il file è ancora quello.</summary>
    public Dictionary<string, (long Size, long Modified, string Hash)> LoadHashes() => Use(db =>
    {
        using var command = db.CreateCommand();
        command.CommandText = "SELECT path, size, modified, hash FROM previews WHERE hash IS NOT NULL";
        var result = new Dictionary<string, (long, long, string)>(StringComparer.OrdinalIgnoreCase);
        using var reader = command.ExecuteReader();
        while (reader.Read()) result[reader.GetString(0)] = (reader.GetInt64(1), reader.GetInt64(2), reader.GetString(3));
        return result;
    });

    public PreviewInfo? FindPreviewByHash(string hash) => Use(db =>
    {
        using var command = db.CreateCommand();
        command.CommandText = "SELECT hash, triangles, x, y, z, error FROM previews WHERE hash = $hash AND error IS NULL LIMIT 1";
        command.Parameters.AddWithValue("$hash", hash);
        return ReadPreview(command);
    });

    private static PreviewInfo? ReadPreview(SqliteCommand command)
    {
        using var r = command.ExecuteReader();
        return r.Read()
            ? new PreviewInfo(r.IsDBNull(0) ? null : r.GetString(0), r.GetInt32(1), r.GetFloat(2), r.GetFloat(3), r.GetFloat(4), r.IsDBNull(5) ? null : r.GetString(5))
            : null;
    }

    public void SavePreview(string path, long size, DateTime modifiedUtc, PreviewInfo info) => Use(db =>
    {
        using var command = db.CreateCommand();
        command.CommandText = "INSERT OR REPLACE INTO previews VALUES($path, $size, $modified, $hash, $triangles, $x, $y, $z, $error)";
        command.Parameters.AddWithValue("$path", path);
        command.Parameters.AddWithValue("$size", size);
        command.Parameters.AddWithValue("$modified", modifiedUtc.Ticks);
        command.Parameters.AddWithValue("$hash", (object?)info.Hash ?? DBNull.Value);
        command.Parameters.AddWithValue("$triangles", info.Triangles);
        command.Parameters.AddWithValue("$x", info.SizeX);
        command.Parameters.AddWithValue("$y", info.SizeY);
        command.Parameters.AddWithValue("$z", info.SizeZ);
        command.Parameters.AddWithValue("$error", (object?)info.Error ?? DBNull.Value);
        command.ExecuteNonQuery();
        return true;
    });

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(_connection);
        try
        {
            db.Open();
            Execute(db, "PRAGMA busy_timeout = 5000; PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;");
            return db;
        }
        catch
        {
            db.Dispose();
            throw;
        }
    }

    private static void Execute(SqliteConnection db, string sql)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
