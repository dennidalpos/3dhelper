namespace ThreeDHelper.Infrastructure;

/// <summary>Cartella dei dati dell'app. Contiene solo indice, cache, registro e impostazioni.</summary>
public sealed class AppPaths
{
    public AppPaths(string? root = null)
    {
        Root = root ?? Environment.GetEnvironmentVariable("THREEDHELPER_DATA")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "3dhelper");
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }
    public string Database => Path.Combine(Root, "index.db");
    public string Settings => Path.Combine(Root, "settings.json");
    public string Previews => Path.Combine(Root, "previews");
    public string Journal => Path.Combine(Root, "journal");
    public string Log => Path.Combine(Root, "errors.log");
}
