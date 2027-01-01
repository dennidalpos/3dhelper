using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Previews;
using ThreeDHelper.Infrastructure.Reorganize;

namespace ThreeDHelper.Tests;

public class LibraryTests
{
    [Theory]
    [InlineData("2870843_CD_Car_slot_for_Smartphone", "CD Car slot for Smartphone", 2870843L)]
    [InlineData("Baby_Rattle_2771410", "Baby Rattle", 2771410L)]
    [InlineData("Bear paw vase - 991400", "Bear paw vase", 991400L)]
    [InlineData("BTicino_Magic_503__5868687", "BTicino Magic 503", 5868687L)]
    [InlineData("Battery+dispenser+dual+_+AAA+&+AA", "Battery dispenser dual AAA & AA", null)]
    [InlineData("NUC5PPYB_V1", "NUC5PPYB V1", null)]
    [InlineData("Lucas Vase Series - 4068951 (1)", "Lucas Vase Series", 4068951L)]
    [InlineData("12345678", "12345678", null)]
    [InlineData("CON", "_CON", null)]
    [InlineData("com1.stl", "_com1.stl", null)]
    [InlineData("a:b<c>. ", "a b c", null)]
    [InlineData("___", "Senza nome", null)]
    public void Names_are_cleaned(string raw, string name, long? id) => Assert.Equal(new ParsedName(name, id), NameNormalizer.ParseFolder(raw));

    [Fact]
    public void Long_names_are_limited() => Assert.True(NameNormalizer.Clean(new string('a', 300)).Length <= NameNormalizer.MaxLength);

    [Theory]
    [InlineData("Soap Dispenser", @"Casa\Bagno")]
    [InlineData("USB Cord Storage", @"Gadget\Computer")]
    [InlineData("Christmas star", "natale")]
    [InlineData("Baby vase", "vasi")]
    [InlineData("Qwerty", "Altro")]
    public void Categories_are_suggested(string name, string expected) =>
        Assert.Equal(expected, CategorySuggester.Suggest(name, name.StartsWith("Baby") ? ["vasi"] : [], ["vasi", "natale"]));

    [Fact]
    public void Scan_finds_projects_loose_files_and_archives()
    {
        using var temp = new TempFolder();
        temp.AddModel(@"bimbi\Baby_Rattle_2771410\files\a.stl");
        temp.AddText(@"bimbi\Baby_Rattle_2771410\images\a.jpg");
        temp.AddText(@"bimbi\Baby_Rattle_2771410\README.txt", "Baby Rattle by chuck on Thingiverse: https://www.thingiverse.com/thing:2771410");
        temp.AddText(@"bimbi\Baby_Rattle_2771410\LICENSE.txt", "This thing was created by Thingiverse user chuck, and is licensed under cc.");
        temp.AddModel(@"bimbi\sciolto.stl");
        temp.AddText(@"bimbi\altro.zip");
        temp.AddModel(@"lampade\luna\pianeti\Sole\sole.stl");
        temp.AddText(@"lampade\luna\pianeti\Sole\foto\x.png");

        var scan = LibraryScanner.Scan(temp.Library);

        Assert.Equal(3, scan.Projects.Count);
        var rattle = scan.Projects.Single(p => p.Name == "Baby Rattle");
        Assert.Equal(("bimbi", "chuck", "cc", true), (rattle.Category, rattle.Metadata.Author, rattle.Metadata.License, rattle.Metadata.SourceConfirmed));
        Assert.Equal(4, rattle.Files.Count);
        var loose = scan.Projects.Single(p => p.IsLoose);
        Assert.Equal(("bimbi", "Varie", 1), (loose.Category, loose.Name, loose.Files.Count));
        var sun = scan.Projects.Single(p => p.Name == "Sole");
        Assert.Equal((@"lampade\luna\pianeti", 2), (sun.Category, sun.Files.Count));
        Assert.EndsWith("altro.zip", Assert.Single(scan.Archives));
    }

    [Fact]
    public void Subfolders_can_be_merged_and_split()
    {
        using var temp = new TempFolder();
        temp.AddModel(@"robot\testa\a.stl");
        temp.AddModel(@"robot\corpo\b.stl");
        Assert.Equal(2, LibraryScanner.Scan(temp.Library).Projects.Count);
        MetadataStore.Write(Path.Combine(temp.Library, "robot"), new ProjectMetadata { IncludeSubfolders = true });
        Assert.Equal(2, Assert.Single(LibraryScanner.Scan(temp.Library).Projects).Files.Count);
    }

    [Fact]
    public void Folders_added_to_a_saved_project_are_variants()
    {
        using var temp = new TempFolder();
        temp.AddModel(@"Vasi\robot\files\a.stl");
        temp.AddModel(@"Vasi\robot\versione 2\b.stl");
        MetadataStore.Write(Path.Combine(temp.Library, @"Vasi\robot"), new ProjectMetadata { Name = "robot" });
        Assert.Equal(2, Assert.Single(LibraryScanner.Scan(temp.Library).Projects).Files.Count);
        // Un progetto salvato più in basso resta separato.
        MetadataStore.Write(Path.Combine(temp.Library, @"Vasi\robot\versione 2"), new ProjectMetadata { Name = "due" });
        Assert.Equal(2, LibraryScanner.Scan(temp.Library).Projects.Count);
    }

    [Theory]
    [InlineData("Toothbrush holder and soap dispenser", @"Casa\Bagno")]
    [InlineData("Spiral Vase - Wave decor", @"Casa\Decorazioni")]
    [InlineData("Paper Towel Holder", @"Casa\Cucina")]
    [InlineData("Vase mode Christmas tree baubles", @"Casa\Decorazioni")]
    [InlineData("Zip Tie Storage", @"Utensili\Utensili a mano")]
    [InlineData("Stackable Box V4", @"Casa\Contenitori")]
    [InlineData("BTicino Magic 503", @"Casa\Articoli per la casa")]
    [InlineData("Coin Organizer", @"Arte\Monete e distintivi")]
    [InlineData("Lid holder for pots and pans", @"Casa\Cucina")]
    [InlineData("Geometric Pot", @"Casa\Giardino")]
    [InlineData("Stackable Box 80x64mm (Vase Mode)", @"Casa\Contenitori")]
    [InlineData("Low poly cat", @"Modelli\Animali")]
    public void Default_scheme_is_suggested(string name, string expected) => Assert.Equal(expected, CategorySuggester.Suggest(name, [], []));

    [Fact]
    public void File_names_help_only_when_the_name_says_nothing()
    {
        Assert.Equal(@"Casa\Decorazioni", CategorySuggester.Suggest("#300", [], [], ["VaseV300"]));
        Assert.Equal(@"Casa\Cucina", CategorySuggester.Suggest("Spoon", [], [], ["VaseV300"]));
        Assert.Equal("vasi", CategorySuggester.Suggest("Nice vases", ["vasi"], ["vasi"]));
    }

    [Fact]
    public void Every_suggestion_belongs_to_the_catalog()
    {
        Assert.Equal(CategoryCatalog.All.Count, CategoryCatalog.All.Select(c => c.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(CategoryCatalog.All, c => Assert.Equal(c.Path, NameNormalizer.CleanCategory(c.Path)));
        foreach (var former in new[] { "Bagno", "Bambini", "Casa", "Contenitori", "Cucina", "Elettronica", "Lampade", "Monete", "Stampante e utensili", "Vasi" })
            foreach (var name in new[] { "Qwerty", "Baby rattle", "USB hub", "Printer spool", "Door hook", "Screwdriver" })
                Assert.True(CategoryCatalog.IsFixed(CategorySuggester.Convert(Of(name, former))!), former + name);
    }

    private static Project Of(string name, string category) => new() { RelativePath = name, Name = name, Category = category, Metadata = new(), Files = [] };

    [Fact]
    public void Personal_categories_are_not_converted()
    {
        Assert.Null(CategorySuggester.Convert(Of("Christmas star", "Natale")));
        Assert.Null(CategorySuggester.Convert(Of("Vimar Plana", "Placche elettriche")));
        Assert.Null(CategorySuggester.Convert(Of("Vase", "Le mie cose")));
        Assert.Null(CategorySuggester.Convert(Of("Vase", @"Casa\Cucina")));
        Assert.Null(CategorySuggester.Convert(Of("Qwerty", "Altro")));
        Assert.Equal(@"Casa\Decorazioni", CategorySuggester.Convert(Of("Cat cup", "Vasi")));
    }

    [Fact]
    public void Category_folders_are_added_renamed_and_removed_without_losing_projects()
    {
        using var temp = new TempFolder();
        Assert.Equal(@"Mie\Sotto", CategoryFolders.Create(temp.Library, " Mie / Sotto "));
        temp.AddModel(@"Mie\Sotto\robot\files\a.stl");
        temp.AddText(@"Mie\Sotto\robot\images\a.jpg");
        MetadataStore.Write(Path.Combine(temp.Library, @"Mie\Sotto\robot"), new ProjectMetadata { Name = "robot", Category = @"Mie\Sotto", Notes = "n" });
        CategoryFolders.Create(temp.Library, "Vuota");
        var scan = LibraryScanner.Scan(temp.Library);
        Assert.Equal(["Mie", @"Mie\Sotto", "Vuota"], scan.Folders.Order());
        Assert.Throws<IOException>(() => CategoryFolders.Create(temp.Library, @"Mie\Sotto\robot\x"));
        Assert.Throws<IOException>(() => CategoryFolders.Remove(temp.Library, "Mie"));
        Assert.Throws<IOException>(() => CategoryFolders.Rename(temp.Library, "Mie", "Vuota", scan.Projects));
        Assert.Throws<IOException>(() => CategoryFolders.Rename(temp.Library, "Mie", @"Mie\Dentro", scan.Projects));
        Assert.Throws<ArgumentException>(() => CategoryFolders.Remove(temp.Library, ""));
        CategoryFolders.Rename(temp.Library, "Mie", "Nuove", scan.Projects);
        var moved = Assert.Single(LibraryScanner.Scan(temp.Library).Projects);
        Assert.Equal((@"Nuove\Sotto\robot", @"Nuove\Sotto", "n", 2), (moved.RelativePath, moved.Category, moved.Metadata.Notes, moved.Files.Count));
        CategoryFolders.Remove(temp.Library, "Vuota");
        Assert.False(Directory.Exists(Path.Combine(temp.Library, "Vuota")));
    }

    [Fact]
    public void Index_round_trips_and_recovers_from_corruption()
    {
        using var temp = new TempFolder();
        temp.AddModel(@"casa\gancio\a.stl");
        var projects = LibraryScanner.Scan(temp.Library).Projects;
        new LibraryIndex(temp.Paths).ReplaceProjects(temp.Library, projects);
        var loaded = Assert.Single(new LibraryIndex(temp.Paths).LoadProjects(temp.Library));
        Assert.Equal(projects[0].Name, loaded.Name);
        Assert.Equal(projects[0].Files, loaded.Files);

        foreach (var file in Directory.GetFiles(temp.Paths.Root, "index.db*")) File.Delete(file);
        File.WriteAllText(temp.Paths.Database, new string('x', 5000));
        Assert.Empty(new LibraryIndex(temp.Paths).LoadProjects(temp.Library));
    }

    [Fact]
    public void Unreadable_metadata_is_backed_up()
    {
        using var temp = new TempFolder();
        temp.AddModel(@"a\x.stl");
        var broken = temp.AddText(@"a\.3dhelper\project.json", "{ rotto");
        MetadataStore.Write(Path.Combine(temp.Library, "a"), new ProjectMetadata { Name = "A" });
        Assert.Equal("{ rotto", File.ReadAllText(broken + ".bak"));
    }

    [Fact]
    public async Task Previews_are_cached_and_errors_do_not_stop_the_queue()
    {
        using var temp = new TempFolder();
        var good = temp.AddModel("a.stl");
        var bad = temp.AddText("b.stl", "non è un modello");
        var service = new PreviewService(temp.Paths, new LibraryIndex(temp.Paths));
        var results = await Task.WhenAll(service.GetAsync(bad), service.GetAsync(good));
        Assert.NotNull(results[0].Error);
        Assert.Equal((12, 10f, 20f, 30f), (results[1].Triangles, results[1].SizeX, results[1].SizeY, results[1].SizeZ));
        var image = service.PathFor(results[1].Hash!, default);
        var written = File.GetLastWriteTimeUtc(image);
        await service.GetAsync(good);
        Assert.Equal(written, File.GetLastWriteTimeUtc(image));
    }

    [Fact]
    public async Task Watcher_groups_changes()
    {
        using var temp = new TempFolder();
        var count = 0;
        var signal = new TaskCompletionSource();
        using (new LibraryWatcher(temp.Library, () => { Interlocked.Increment(ref count); signal.TrySetResult(); }, TimeSpan.FromMilliseconds(300)))
        {
            for (var i = 0; i < 5; i++) temp.AddModel($"{i}.stl");
            await signal.Task.WaitAsync(TimeSpan.FromSeconds(10));
            await Task.Delay(500);
        }
        Assert.Equal(1, count);
    }
}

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
        Assert.Contains(@"cucina\Paper Towel Holder", targets);
        Assert.Contains(@"cucina\Paper Towel Holder (2)", targets);
        Assert.Contains(@"cucina\Varie", targets);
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
        Assert.True(File.Exists(Path.Combine(temp.Library, @"cucina\Paper Towel Holder\files\a b.stl")));
        Assert.Equal("mie note", MetadataStore.TryRead(Path.Combine(temp.Library, @"cucina\Paper Towel Holder"))!.Notes);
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
        temp.AddModel(@"cucina\uno_x\a.stl");
        var locked = temp.AddModel(@"cucina\due_x\b.stl");
        temp.AddModel(@"cucina\due_x\a.stl");
        ReorganizeResult result;
        using (File.Open(locked, FileMode.Open, FileAccess.Read, FileShare.None))
            result = new Reorganizer(temp.Paths).Apply(temp.Library, Plan(temp));
        Assert.Equal(1, result.Completed);
        Assert.Single(result.Failures);
        Assert.Equal(2, Directory.GetFiles(Path.Combine(temp.Library, @"cucina\due_x")).Length);
        Assert.False(Directory.Exists(Path.Combine(temp.Library, @"cucina\due x")));
        Assert.True(File.Exists(Path.Combine(temp.Library, @"cucina\uno x\files\a.stl")));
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
        temp.AddModel(@"cucina\uno_x\a.stl");
        var reorganizer = new Reorganizer(temp.Paths);
        reorganizer.Apply(temp.Library, Plan(temp));
        MetadataStore.Write(Path.Combine(temp.Library, @"cucina\uno x"), new ProjectMetadata { Notes = "nuove" });
        Assert.Empty(reorganizer.UndoLast(temp.Library));
        Assert.Equal("nuove", MetadataStore.TryRead(Path.Combine(temp.Library, @"cucina\uno_x"))!.Notes);
        Assert.False(Directory.Exists(Path.Combine(temp.Library, @"cucina\uno x")));
    }
}
