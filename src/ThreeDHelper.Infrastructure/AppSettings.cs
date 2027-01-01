using System.Text.Json;

namespace ThreeDHelper.Infrastructure;

public sealed record AppSettings
{
    public string? LibraryRoot { get; init; }
    public string? SlicerPath { get; init; }
    public bool WatchDownloads { get; init; }
}

public sealed class SettingsStore(AppPaths paths)
{
    public AppSettings Current { get; private set; } = Load(paths.Settings);

    public void Update(Func<AppSettings, AppSettings> change)
    {
        Current = change(Current);
        AtomicFile.WriteAllText(paths.Settings, JsonSerializer.Serialize(Current, AtomicFile.Json));
    }

    private static AppSettings Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), AtomicFile.Json) ?? new() : new();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return new();
        }
    }
}
