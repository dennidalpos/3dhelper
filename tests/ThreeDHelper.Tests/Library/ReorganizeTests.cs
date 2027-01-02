using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Reorganize;

namespace ThreeDHelper.Tests;

public class ReorganizeTests
{
    private static IReadOnlyList<PlannedProject> Plan(TempFolder temp) => ReorganizePlanner.Plan(temp.Library, LibraryScanner.Scan(temp.Library).Projects);

    private static void Fill(TempFolder temp)
    {
        temp.AddModel(@"cucina\Paper_Towel_Holder_217916\files\a+b.stl");
        temp.AddModel(@"cucina\Paper_Towel_Holder_2919224\files\a.stl");
        temp.AddText(@"cucina\Paper_Towel_Holder_2919224\README.txt");
        temp.AddText(@"cucina\Paper_Towel_Holder_2919224\images\f.jpg");
        temp.AddModel(@"cucina\sciolto.stl");
        temp.AddText(@"cucina\da importare.zip");
        temp.AddModel(@"Soap+Dispenser\x.stl");
        temp.AddModel(@"Soap+Dispenser\pezzi\x.STL");
        Directory.CreateDirectory(Path.Combine(temp.Library, "vuota"));
    }

    [Fact]
    public void Plan_does_not_touch_the_disk_and_resolves_collisions()
    {
        using var temp = new TempFolder();
        Fill(temp);
        var before = TempFolder.Snapshot(temp.Library);
        var targets = Plan(temp).Select(p => p.Target).Order().ToArray();
        Assert.Equal(before, TempFolder.Snapshot(temp.Library));
        Assert.Contains(@"cucina\paper_towel_holder", targets);
        Assert.Contains(@"cucina\paper_towel_holder_2", targets);
        Assert.Contains(@"cucina\varie", targets);
    }

    [Fact]
    public void Apply_then_undo_restores_the_identical_state()
    {
        using var temp = new TempFolder();
        Fill(temp);
        MetadataStore.Write(Path.Combine(temp.Library, @"cucina\Paper_Towel_Holder_217916"), new ProjectMetadata { Notes = "mie note" });
        var before = TempFolder.Snapshot(temp.Library);
        var reorganizer = new Reorganizer(temp.Paths);

        var result = reorganizer.Apply(temp.Library, Plan(temp));
        Assert.Empty(result.Failures);
        Assert.True(File.Exists(Path.Combine(temp.Library, @"cucina\da importare.zip")));
        Assert.True(File.Exists(Path.Combine(temp.Library, @"cucina\paper_towel_holder\files\a_b.stl")));
        Assert.Equal("mie note", MetadataStore.TryRead(Path.Combine(temp.Library, @"cucina\paper_towel_holder"))!.Notes);
        Assert.Empty(Plan(temp)); // un secondo riordino non propone nulla

        Assert.Empty(reorganizer.UndoLast(temp.Library));
        // project.json viene riscritto: conta il contenuto, non la data.
        Assert.Equal(WithoutSidecarDates(before), WithoutSidecarDates(TempFolder.Snapshot(temp.Library)));
        Assert.False(reorganizer.CanUndo(temp.Library));

        static IEnumerable<string> WithoutSidecarDates(string[] s) => s.Select(l => l.Contains("project.json") ? string.Concat(l.Split(' ').Where((_, i) => i != l.Split(' ').Length - 2)) : l);
    }

    [Fact]
    public void A_locked_file_rolls_back_only_its_project()
    {
        using var temp = new TempFolder();
        temp.AddModel(@"cucina\Uno X\a.stl");
        var locked = temp.AddModel(@"cucina\Due X\b.stl");
        temp.AddModel(@"cucina\Due X\a.stl");
        ReorganizeResult result;
        using (File.Open(locked, FileMode.Open, FileAccess.Read, FileShare.None))
            result = new Reorganizer(temp.Paths).Apply(temp.Library, Plan(temp));
        Assert.Equal(1, result.Completed);
        Assert.Single(result.Failures);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(temp.Library, @"cucina\Due X")).Length);
        Assert.False(Directory.Exists(Path.Combine(temp.Library, @"cucina\due_x")));
        Assert.True(File.Exists(Path.Combine(temp.Library, @"cucina\uno_x\files\a.stl")));
    }

    [Fact]
    public void A_failed_reorganization_does_not_hide_the_previous_one()
    {
        using var temp = new TempFolder();
        Fill(temp);
        var before = TempFolder.Snapshot(temp.Library).Length;
        var reorganizer = new Reorganizer(temp.Paths);
        var plan = Plan(temp);
        reorganizer.Apply(temp.Library, plan);
        Assert.Equal(0, reorganizer.Apply(temp.Library, plan).Completed); // proposte non più valide
        Assert.Empty(reorganizer.UndoLast(temp.Library));
        Assert.Equal(before, TempFolder.Snapshot(temp.Library).Length);
        Assert.False(reorganizer.CanUndo(temp.Library));
    }

    [Fact]
    public void Undo_keeps_metadata_edited_after_the_reorganization()
    {
        using var temp = new TempFolder();
        temp.AddModel(@"cucina\Uno X\a.stl");
        var reorganizer = new Reorganizer(temp.Paths);
        reorganizer.Apply(temp.Library, Plan(temp));
        MetadataStore.Write(Path.Combine(temp.Library, @"cucina\uno_x"), new ProjectMetadata { Notes = "nuove" });
        Assert.Empty(reorganizer.UndoLast(temp.Library));
        Assert.Equal("nuove", MetadataStore.TryRead(Path.Combine(temp.Library, @"cucina\Uno X"))!.Notes);
        Assert.False(Directory.Exists(Path.Combine(temp.Library, @"cucina\uno_x")));
    }

    [Fact]
    public void Case_only_changes_reach_the_disk_and_can_be_undone()
    {
        using var temp = new TempFolder();
        temp.AddModel(@"Vasi\Planter\files\Sole\A.STL");
        temp.AddModel(@"Vasi\Cloth Vase\files\b.stl");
        MetadataStore.Write(Path.Combine(temp.Library, @"Vasi\Planter"), new ProjectMetadata { Name = "Planter" });
        var before = Names(temp);
        var reorganizer = new Reorganizer(temp.Paths);
        Assert.Empty(reorganizer.Apply(temp.Library, Plan(temp)).Failures);
        Assert.All(Names(temp), n => Assert.Equal(n.ToLowerInvariant(), n));
        Assert.Contains(@"vasi\planter\files\sole\a.stl", Names(temp));
        Assert.Equal(["Cloth Vase", "Planter"], LibraryScanner.Scan(temp.Library).Projects.Select(p => p.Name).Order()); // il titolo resta leggibile
        Assert.Empty(Plan(temp));
        Assert.Empty(reorganizer.UndoLast(temp.Library));
        Assert.Equal(before, Names(temp));

        static string[] Names(TempFolder t) => [.. Directory.EnumerateFileSystemEntries(t.Library, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(t.Library, f)).Order(StringComparer.Ordinal)];
    }

    [Fact]
    public void Names_that_become_equal_do_not_overwrite_each_other()
    {
        using var temp = new TempFolder();
        foreach (var name in new[] { "A-B.stl", "a b.stl", "a_b.stl", "A_B_2.stl" }) temp.AddModel($@"vasi\x\files\{name}");
        Assert.Empty(new Reorganizer(temp.Paths).Apply(temp.Library, Plan(temp)).Failures);
        Assert.Equal(["a_b.stl", "a_b_2.stl", "a_b_3.stl", "a_b_4.stl"], Directory.GetFiles(Path.Combine(temp.Library, @"vasi\x\files")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Empty(Plan(temp));
    }

    [Fact]
    public void Files_that_refer_to_each_other_keep_their_names()
    {
        using var temp = new TempFolder();
        foreach (var name in new[] { @"files\My Model.obj", @"files\My Model.mtl", @"files\My Skin.png", @"images\My Photo.png" }) temp.AddText($@"vasi\x\{name}");
        Assert.Empty(new Reorganizer(temp.Paths).Apply(temp.Library, Plan(temp)).Failures);
        Assert.True(File.Exists(Path.Combine(temp.Library, @"vasi\x\images\my_photo.png")));
        Assert.Equal(["My Model.mtl", "My Model.obj", "My Skin.png"], Directory.GetFiles(Path.Combine(temp.Library, @"vasi\x\files")).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }
}
