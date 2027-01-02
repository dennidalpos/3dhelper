using System.Diagnostics;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Previews;
using ThreeDHelper.Infrastructure.Reorganize;

namespace ThreeDHelper.Tests;

/// <summary>Prove su una libreria reale, attive solo con THREEDHELPER_REAL_LIBRARY. Riordinano e poi annullano.</summary>
[Trait("Category", "Real")]
public class RealLibraryTests(ITestOutputHelper output)
{
    private static readonly string? Root = Environment.GetEnvironmentVariable("THREEDHELPER_REAL_LIBRARY");

    [Fact]
    public void Reorganize_and_undo()
    {
        if (Root is null) return;
        using var temp = new TempFolder();
        var watch = Stopwatch.StartNew();
        var scan = LibraryScanner.Scan(Root);
        output.WriteLine($"scan {watch.ElapsedMilliseconds} ms, projects {scan.Projects.Count}, archives {scan.Archives.Count}");
        var before = TempFolder.Snapshot(Root);
        if (Environment.GetEnvironmentVariable("THREEDHELPER_INVENTORY") is { } inventory) File.WriteAllLines(inventory, before);
        var plan = ReorganizePlanner.Plan(Root, scan.Projects);
        foreach (var p in plan) output.WriteLine($"{p.Project.RelativePath}  =>  {p.Target}  [{p.Moves.Count}] {p.Warning}");
        var reorganizer = new Reorganizer(temp.Paths);
        try
        {
            Assert.Empty(reorganizer.Apply(Root, plan).Failures);
            Assert.Empty(ReorganizePlanner.Plan(Root, LibraryScanner.Scan(Root).Projects));
        }
        finally
        {
            Assert.Empty(reorganizer.UndoLast(Root));
        }
        Assert.Equal(before, TempFolder.Snapshot(Root));
    }

    [Fact]
    public async Task All_previews()
    {
        if (Root is null || Environment.GetEnvironmentVariable("THREEDHELPER_REAL_DATA") is not { } data) return;
        var paths = new Infrastructure.AppPaths(data);
        using var index = new LibraryIndex(paths);
        var service = new PreviewService(paths, index);
        var files = LibraryScanner.Scan(Root).Projects.SelectMany(p => p.Models.Select(m => Path.Combine(Root, p.RelativePath, m.RelativePath))).ToList();
        var watch = Stopwatch.StartNew();
        var results = await Task.WhenAll(files.Select(async f => (File: f, Info: await service.GetAsync(f))));
        output.WriteLine($"{files.Count} models in {watch.Elapsed.TotalSeconds:F1} s, peak {Process.GetCurrentProcess().PeakWorkingSet64 >> 20} MB");
        foreach (var r in results.Where(r => r.Info.Error is not null)) output.WriteLine($"ERROR {r.File}: {r.Info.Error}");
    }
}
