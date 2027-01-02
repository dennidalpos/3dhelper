using ThreeDHelper.Infrastructure.Slicers;

namespace ThreeDHelper.Tests;

public class SlicerTests
{
    [Fact]
    public void Installed_slicers_are_found_once()
    {
        using var temp = new TempFolder();
        foreach (var path in new[] { @"UltiMaker Cura 5.14.1\UltiMaker-Cura.exe", @"UltiMaker Cura 5.9.0\UltiMaker-Cura.exe", @"Prusa3D\PrusaSlicer\prusa-slicer.exe", @"Giochi\Cura.exe" }) temp.AddText(path);
        var elsewhere = Path.GetDirectoryName(temp.AddText(@"altrove\orca-slicer.exe"))!;
        var found = SlicerFinder.Find([elsewhere, Path.Combine(temp.Library, "UltiMaker Cura 5.14.1"), @"Z:\non esiste"], [temp.Library, @"Z:\niente"]);
        Assert.Equal(["OrcaSlicer", "PrusaSlicer", "UltiMaker Cura 5.9.0", "UltiMaker Cura 5.14.1"], found.Select(f => f.Title).OrderBy(t => t.Length));
        Assert.Empty(SlicerFinder.Find([], []));
        Assert.All(SlicerFinder.Known.Where(k => k.Download is not null), k => Assert.StartsWith("https://", k.Download));
    }
}
