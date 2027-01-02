using System.Numerics;
using ThreeDHelper.Core.Geometry;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Previews;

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

    [Theory]
    [InlineData("Vase - Pen Holder 80MM", "vase_pen_holder_80mm")]
    [InlineData("Shopping cart 1 euro € moneta (v2)", "shopping_cart_1_euro_moneta_v2")]
    [InlineData("LEDTeaLight", "led_tea_light")]
    [InlineData("BTicino iPhone STLs", "bticino_iphone_stls")]
    [InlineData("Giochi di società", "giochi_di_societa")]
    [InlineData("Grandma's lamp", "grandmas_lamp")]
    [InlineData("дом 1", "дом_1")]
    [InlineData("CON", "_con")]
    [InlineData("#?!", "senza_nome")]
    public void Names_on_disk_are_snake_case(string raw, string name)
    {
        Assert.Equal(name, NameNormalizer.Snake(raw));
        Assert.Equal(name, NameNormalizer.Snake(name)); // un secondo riordino non cambia nulla
    }

    [Fact]
    public void Category_titles_survive_the_folder_name()
    {
        Assert.Equal(@"Stampa 3D\Test di stampa", CategoryCatalog.TitleOf(@"stampa_3d\test_di_stampa"));
        Assert.Equal(@"Giochi\Giochi di società", CategoryCatalog.TitleOf(@"giochi\giochi_di_societa"));
        Assert.Equal("Placche elettriche", CategoryCatalog.TitleOf("placche_elettriche"));
        Assert.Equal(@"Casa\Le mie", CategoryCatalog.TitleOf(@"casa\le_mie"));
        Assert.True(CategoryCatalog.Contains(@"Stampa 3D\Altro"));
    }

    [Theory]
    [InlineData("https://www.thingiverse.com/thing:42", "42")]
    [InlineData("http://thingiverse.com/thing:42/files", "42")]
    [InlineData("https://www.printables.com/model/42", null)]
    [InlineData(null, null)]
    public void Thing_code_comes_from_the_source(string? url, string? code) => Assert.Equal(code, new ProjectMetadata { SourceUrl = url }.ThingCode);

    [Fact]
    public void Old_readme_format_is_read()
    {
        var m = ReadmeParser.Apply(new(), "  ::\r\nhttp://www.thingiverse.com/thing:3153460\r\nAll Letters A-Z by xSeeZx is licensed under the Creative Commons - Attribution license.\r\nhttp://x");
        Assert.Equal(("3153460", "xSeeZx", "Creative Commons - Attribution", true), (m.ThingCode, m.Author, m.License, m.SourceConfirmed));
    }

    [Fact]
    public void Long_names_are_limited() => Assert.True(NameNormalizer.Clean(new string('a', 300)).Length <= NameNormalizer.MaxLength);

    [Theory]
    [InlineData("Soap Dispenser", @"casa\bagno")]
    [InlineData("USB Cord Storage", @"casa\organizzazione")]
    [InlineData("Christmas star", "natale")]
    [InlineData("Baby vase", "vasi")]
    [InlineData("Qwerty", "altro")]
    public void Categories_are_suggested(string name, string expected) =>
        Assert.Equal(expected, CategorySuggester.Suggest(name, name.StartsWith("Baby", StringComparison.Ordinal) ? ["vasi"] : [], ["vasi", "natale"]));

    /// <summary>Errori trovati su una libreria reale: titoli pubblici di Thingiverse o parole generiche.</summary>
    [Theory]
    [InlineData("Cat key hook", @"casa\organizzazione")]
    [InlineData("Cable Buddy Sleeping Cat Desk Clip & Travel Cable Organizer", @"casa\organizzazione")]
    [InlineData("Derpy Tiger Halloween Candy Bucket (K-Pop Demon Hunters)", @"casa\contenitori")]
    [InlineData("Halloween Kittens", @"modelli\animali")]
    [InlineData("Parametric LED Tea Light", @"casa\decorazioni")]
    [InlineData("BMW M3 GTR E46", @"hobby\auto")]
    [InlineData("Mensole", @"casa\organizzazione")]
    [InlineData("Effector plate", @"stampa_3d\accessori_stampante")]
    [InlineData("War Cat Meme", @"modelli\animali")]
    public void Categories_follow_what_the_object_is_for(string name, string expected) => Assert.Equal(expected, CategorySuggester.Suggest(name, [], []));

    /// <summary>Casi dubbi decisi uno per uno (issue 16), con accanto i nomi simili che devono restare dove stavano.</summary>
    [Theory]
    [InlineData("Dino Clip (Chip Clip) print in place", @"casa\cucina")]
    [InlineData("Clip per sacchetti", @"casa\cucina")]
    [InlineData("Cable clip", @"hobby\elettronica")]
    [InlineData("Vase - Pen Holder 80MM", @"casa\ufficio")]
    [InlineData("Portapenne a forma di vaso", @"casa\ufficio")]
    [InlineData("Twisted vase", @"casa\decorazioni")]
    [InlineData("Cat Drinking Pond", @"casa\animali_domestici")]
    [InlineData("Abbeveratoio per gatti", @"casa\animali_domestici")]
    [InlineData("Delta Bed Test", @"stampa_3d\test_di_stampa")]
    [InlineData("Prova del piano di stampa", @"stampa_3d\test_di_stampa")]
    [InlineData("Tung Tung Tung Sahur", @"arte\sculture")]
    [InlineData("Meme guy", @"arte\sculture")]
    [InlineData("Low poly moon", @"casa\decorazioni")]
    [InlineData("Lune decorative", @"casa\decorazioni")]
    [InlineData("Organizer per cavi USB", @"casa\organizzazione")]
    [InlineData("USB hub", @"gadget\computer")]
    [InlineData("Extension cord", @"hobby\elettronica")]
    public void Doubtful_cases_follow_the_chosen_category(string name, string expected) => Assert.Equal(expected, CategorySuggester.Suggest(name, [], []));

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
    [InlineData("Toothbrush holder and soap dispenser", @"casa\bagno")]
    [InlineData("Spiral Vase - Wave decor", @"casa\decorazioni")]
    [InlineData("Paper Towel Holder", @"casa\cucina")]
    [InlineData("Vase mode Christmas tree baubles", @"casa\decorazioni")]
    [InlineData("Zip Tie Storage", @"utensili\utensili_a_mano")]
    [InlineData("Stackable Box V4", @"casa\contenitori")]
    [InlineData("BTicino Magic 503", @"casa\articoli_per_la_casa")]
    [InlineData("Coin Organizer", @"arte\monete_e_distintivi")]
    [InlineData("Lid holder for pots and pans", @"casa\cucina")]
    [InlineData("Geometric Pot", @"casa\giardino")]
    [InlineData("Stackable Box 80x64mm (Vase Mode)", @"casa\contenitori")]
    [InlineData("Low poly cat", @"modelli\animali")]
    public void Default_scheme_is_suggested(string name, string expected) => Assert.Equal(expected, CategorySuggester.Suggest(name, [], []));

    [Fact]
    public void File_names_help_only_when_the_name_says_nothing()
    {
        Assert.Equal(@"casa\decorazioni", CategorySuggester.Suggest("#300", [], [], ["VaseV300"]));
        Assert.Equal(@"casa\cucina", CategorySuggester.Suggest("Spoon", [], [], ["VaseV300"]));
        Assert.Equal("vasi", CategorySuggester.Suggest("Nice vases", ["vasi"], ["vasi"]));
    }

    [Fact]
    public void Every_suggestion_belongs_to_the_catalog()
    {
        Assert.Equal(CategoryCatalog.All.Count, CategoryCatalog.All.Select(c => c.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(CategoryCatalog.All, c => Assert.Equal(c.Path, NameNormalizer.SnakePath(c.Title)));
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
        Assert.Equal(@"casa\decorazioni", CategorySuggester.Convert(Of("Cat cup", "Vasi")));
    }

    [Fact]
    public void Category_folders_are_added_renamed_and_removed_without_losing_projects()
    {
        using var temp = new TempFolder();
        Assert.Equal(@"mie\sotto", CategoryFolders.Create(temp.Library, " Mie / Sotto "));
        temp.AddModel(@"Mie\Sotto\robot\files\a.stl");
        temp.AddText(@"Mie\Sotto\robot\images\a.jpg");
        MetadataStore.Write(Path.Combine(temp.Library, @"Mie\Sotto\robot"), new ProjectMetadata { Name = "robot", Category = @"Mie\Sotto", Notes = "n" });
        CategoryFolders.Create(temp.Library, "Vuota");
        var scan = LibraryScanner.Scan(temp.Library);
        Assert.Equal(["mie", @"mie\sotto", "vuota"], scan.Folders.Order());
        Assert.Throws<IOException>(() => CategoryFolders.Create(temp.Library, @"Mie\Sotto\robot\x"));
        Assert.Throws<IOException>(() => CategoryFolders.Remove(temp.Library, "Mie"));
        Assert.Throws<IOException>(() => CategoryFolders.Rename(temp.Paths, "Mie", "Vuota", [(temp.Library, scan.Projects)]));
        Assert.Throws<IOException>(() => CategoryFolders.Rename(temp.Paths, "Mie", @"Mie\Dentro", [(temp.Library, scan.Projects)]));
        Assert.Throws<ArgumentException>(() => CategoryFolders.Remove(temp.Library, ""));
        CategoryFolders.Rename(temp.Paths, "Mie", "Nuove", [(temp.Library, scan.Projects)]);
        var moved = Assert.Single(LibraryScanner.Scan(temp.Library).Projects);
        Assert.Equal((@"nuove\sotto\robot", @"nuove\Sotto", "n", 2), (moved.RelativePath, moved.Category, moved.Metadata.Notes, moved.Files.Count));
        CategoryFolders.Remove(temp.Library, "Vuota");
        Assert.False(Directory.Exists(Path.Combine(temp.Library, "Vuota")));
    }

    [Fact]
    public void Index_round_trips_and_recovers_from_corruption()
    {
        using var temp = new TempFolder();
        temp.AddModel(@"casa\gancio\a.stl");
        var projects = LibraryScanner.Scan(temp.Library).Projects;
        using (var index = new LibraryIndex(temp.Paths)) index.ReplaceProjects(temp.Library, projects);
        using var reopened = new LibraryIndex(temp.Paths);
        var loaded = Assert.Single(reopened.LoadProjects(temp.Library));
        Assert.Equal(projects[0].Name, loaded.Name);
        Assert.Equal(projects[0].Files, loaded.Files);

        reopened.Dispose();
        foreach (var file in Directory.GetFiles(temp.Paths.Root, "index.db*")) File.Delete(file);
        File.WriteAllText(temp.Paths.Database, new string('x', 5000));
        using var rebuilt = new LibraryIndex(temp.Paths);
        Assert.Empty(rebuilt.LoadProjects(temp.Library));
    }

    [Fact]
    public void Index_does_not_wait_for_the_disk_at_every_change()
    {
        using var temp = new TempFolder();
        var log = temp.Paths.Database + "-wal";
        using (var index = new LibraryIndex(temp.Paths))
        {
            var main = File.GetLastWriteTimeUtc(temp.Paths.Database);
            for (var i = 0; i < 3; i++)
            {
                index.ReplaceProjects(temp.Library, []);
                index.SavePreview($"{i}.stl", 1, DateTime.UtcNow, new PreviewInfo("ab", 1, 1, 1, 1, null));
                // Se il registro sparisce, SQLite lo ha riversato nell'indice aspettando il disco.
                Assert.True(new FileInfo(log) is { Exists: true, Length: > 0 });
            }
            Assert.Equal(main, File.GetLastWriteTimeUtc(temp.Paths.Database));
        }
        Assert.False(File.Exists(log));
        using var reopened = new LibraryIndex(temp.Paths);
        Assert.Equal(3, reopened.LoadHashes().Count);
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
        using var index = new LibraryIndex(temp.Paths);
        var service = new PreviewService(temp.Paths, index);
        var results = await Task.WhenAll(service.GetAsync(bad), service.GetAsync(good));
        Assert.NotNull(results[0].Error);
        Assert.Equal((12, 10f, 20f, 30f), (results[1].Triangles, results[1].SizeX, results[1].SizeY, results[1].SizeZ));
        var image = service.PathFor(results[1].Hash!, default);
        var written = File.GetLastWriteTimeUtc(image);
        await service.GetAsync(good);
        Assert.Equal(written, File.GetLastWriteTimeUtc(image));
    }

    [Fact]
    public async Task Cancelled_preview_leaves_no_temp_files()
    {
        using var temp = new TempFolder();
        // Abbastanza triangoli perché il render duri tanto da osservare il .tmp prima di annullare.
        var box = Shapes.Box(10, 20, 30);
        const int boxes = 30_000;
        var vertices = new Vector3[box.Vertices.Length * boxes];
        for (var i = 0; i < boxes; i++)
            for (var j = 0; j < box.Vertices.Length; j++)
                vertices[i * box.Vertices.Length + j] = box.Vertices[j] + new Vector3(i % 200 * 40, i / 200 * 40, 0);
        var file = Path.Combine(temp.Library, "big.stl");
        File.WriteAllBytes(file, Shapes.BinaryStl(new Mesh(vertices)));

        using var index = new LibraryIndex(temp.Paths);
        var service = new PreviewService(temp.Paths, index);
        using var cts = new CancellationTokenSource();
        var task = service.GetAsync(file, cts.Token);
        var previews = temp.Paths.Previews;
        while (!task.IsCompleted && (!Directory.Exists(previews) || !Directory.EnumerateFiles(previews, "*.tmp", SearchOption.AllDirectories).Any()))
            await Task.Delay(10);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.Empty(Directory.EnumerateFiles(previews, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public void Old_preview_temp_files_are_removed_at_startup()
    {
        using var temp = new TempFolder();
        var dir = Directory.CreateDirectory(Path.Combine(temp.Paths.Previews, "ab"));
        var leftover = Path.Combine(dir.FullName, "abc-Isometric-1.png.0123456789abcdef0123456789abcdef.tmp");
        File.WriteAllText(leftover, "x");
        var keep = Path.Combine(dir.FullName, "abc-Isometric-2.png");
        File.WriteAllText(keep, "y");
        using var index = new LibraryIndex(temp.Paths);
        new PreviewService(temp.Paths, index).CleanupTempFiles();
        Assert.False(File.Exists(leftover));
        Assert.True(File.Exists(keep));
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
