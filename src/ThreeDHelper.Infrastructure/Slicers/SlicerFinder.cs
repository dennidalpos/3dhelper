using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ThreeDHelper.Infrastructure.Slicers;

/// <param name="Download">Pagina ufficiale da proporre quando non c'è nessuno slicer; null se si riconosce soltanto.</param>
public sealed record KnownSlicer(string Name, string[] Programs, string? Download = null);

public sealed record InstalledSlicer(string Name, string? Version, string Path)
{
    public string Title => Version is null ? Name : $"{Name} {Version}";
}

/// <summary>Cerca gli slicer installati nel registro di Windows e nelle cartelle dei programmi. Non avvia nulla.</summary>
public static partial class SlicerFinder
{
    public static IReadOnlyList<KnownSlicer> Known { get; } =
    [
        new("UltiMaker Cura", ["UltiMaker-Cura.exe", "Cura.exe"], "https://ultimaker.com/software/ultimaker-cura/"),
        new("PrusaSlicer", ["prusa-slicer.exe"], "https://www.prusa3d.com/p/prusaslicer/"),
        new("Bambu Studio", ["bambu-studio.exe"], "https://bambulab.com/en/download/studio"),
        new("OrcaSlicer", ["orca-slicer.exe"], "https://www.orcaslicer.com/"),
        new("Creality Print", ["CrealityPrint.exe"], "https://www.creality.com/download"),
        new("SuperSlicer", ["superslicer.exe"]),
        new("Anycubic Slicer", ["AnycubicSlicerNext.exe", "AnycubicSlicer.exe"]),
        new("ElegooSlicer", ["elegoo-slicer.exe"]),
        new("QIDIStudio", ["qidi-studio.exe"]),
        new("FlashPrint", ["FlashPrint.exe", "FlashPrint5.exe"]),
        new("ideaMaker", ["ideaMaker.exe"]),
        new("Simplify3D", ["Simplify3D.exe"]),
    ];

    [GeneratedRegex("cura|prusa|slic|bambu|orca|creality|anycubic|elegoo|qidi|flashprint|flashforge|ideamaker|raise3d|simplify3d", RegexOptions.IgnoreCase)] private static partial Regex Related();
    [GeneratedRegex(@"\d+(?:\.\d+){1,3}")] private static partial Regex VersionNumber();

    public static IReadOnlyList<InstalledSlicer> Find()
    {
        var programs = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }.Select(Environment.GetFolderPath)
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"));
        return Find(FromRegistry(), programs);
    }

    /// <param name="installed">Cartelle dichiarate dai programmi installati.</param>
    /// <param name="programs">Cartelle che contengono i programmi, come "C:\Program Files".</param>
    public static IReadOnlyList<InstalledSlicer> Find(IEnumerable<string> installed, IEnumerable<string> programs)
    {
        var found = new Dictionary<string, InstalledSlicer>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in installed.Concat(programs.SelectMany(Candidates)).Distinct(StringComparer.OrdinalIgnoreCase))
            foreach (var slicer in Known)
                foreach (var program in slicer.Programs)
                    if (Path.Combine(folder, program) is var path && File.Exists(path)) found.TryAdd(path, new InstalledSlicer(slicer.Name, VersionOf(path), path));
        return [.. found.Values.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ThenByDescending(s => s.Version, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Solo cartelle dal nome riconoscibile e le loro sottocartelle: leggere tutti i programmi sarebbe lento.</summary>
    private static IEnumerable<string> Candidates(string programs)
    {
        if (!Directory.Exists(programs)) return [];
        var options = new EnumerationOptions { IgnoreInaccessible = true };
        return Directory.EnumerateDirectories(programs, "*", options).Where(d => Related().IsMatch(Path.GetFileName(d)))
            .SelectMany(d => Directory.EnumerateDirectories(d, "*", options).Prepend(d));
    }

    private static List<string> FromRegistry()
    {
        var folders = new List<string>();
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                try
                {
                    using var root = RegistryKey.OpenBaseKey(hive, view);
                    using var list = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                    foreach (var name in list?.GetSubKeyNames() ?? [])
                    {
                        using var entry = list!.OpenSubKey(name);
                        if (entry?.GetValue("DisplayName") is not string title || !Related().IsMatch(title)) continue;
                        if (entry.GetValue("InstallLocation") is string { Length: > 0 } location) folders.Add(location.Trim('"', ' '));
                        // L'icona è di solito il programma stesso, con un indice in coda: "C:\...\app.exe,0".
                        if (entry.GetValue("DisplayIcon") is string icon && Path.GetDirectoryName(icon.Split(',')[0].Trim('"', ' ')) is { Length: > 0 } folder) folders.Add(folder);
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { /* chiave non leggibile: restano le cartelle dei programmi */ }
        return folders;
    }

    private static string? VersionOf(string path)
    {
        // Cura non scrive la versione nel programma, solo nel nome della cartella.
        var text = FileVersionInfo.GetVersionInfo(path).ProductVersion is { Length: > 0 } product ? product : Path.GetFileName(Path.GetDirectoryName(path)) ?? "";
        return VersionNumber().Match(text) is { Success: true } m ? m.Value : null;
    }
}
