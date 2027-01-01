using System.IO.Compression;
using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Import;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Online;

namespace ThreeDHelper.Tests;

public class ImportTests
{
    private static string Zip(TempFolder temp, string name, params (string Path, byte[] Data)[] entries)
    {
        var path = Path.Combine(temp.Root, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var (entry, data) in entries)
        {
            using var stream = zip.CreateEntry(entry).Open();
            stream.Write(data);
        }
        return path;
    }

    private static readonly byte[] Model = Shapes.BinaryStl(Shapes.Box(1, 2, 3));

    [Fact]
    public void Zip_becomes_a_normalized_project()
    {
        using var temp = new TempFolder();
        var zip = Zip(temp, "Bear paw vase - 991400.zip", ("wrap/files/a+b.stl", Model), ("wrap/images/x.jpg", [1]), ("wrap/README.txt", "hi"u8.ToArray()), ("wrap/files/con.stl", Model));
        var result = new ProjectImporter().Import(temp.Library, zip, null, []);
        Assert.Equal(@"casa\decorazioni\bear_paw_vase", result.RelativePath);
        var project = Assert.Single(LibraryScanner.Scan(temp.Library).Projects);
        Assert.Equal("https://www.thingiverse.com/thing:991400", project.Metadata.SourceUrl);
        Assert.Equal([@"docs\readme.txt", @"files\_con.stl", @"files\a_b.stl", @"images\x.jpg"], project.Files.Select(f => f.RelativePath).Order(StringComparer.Ordinal));
        Assert.False(Directory.Exists(Path.Combine(temp.Library, LibraryScanner.StagingFolder)));
        Assert.True(File.Exists(zip));
        Assert.Equal(@"casa\decorazioni\bear_paw_vase_2", new ProjectImporter().Import(temp.Library, zip, null, []).RelativePath);
    }

    [Theory]
    [InlineData("../fuori.stl")]
    [InlineData("a/../../fuori.stl")]
    [InlineData("C:/fuori.stl")]
    [InlineData("/fuori.stl")]
    [InlineData("a.stl:flusso")]
    public void Unsafe_paths_are_blocked(string entry)
    {
        using var temp = new TempFolder();
        var zip = Zip(temp, "x.zip", ("ok.stl", Model), (entry, Model));
        Assert.Throws<InvalidDataException>(() => new ProjectImporter().Import(temp.Library, zip, null, []));
        Assert.Empty(Directory.EnumerateFileSystemEntries(temp.Library));
    }

    [Fact]
    public void Limits_are_enforced_and_nothing_is_left_behind()
    {
        using var temp = new TempFolder();
        var big = Zip(temp, "big.zip", ("a.stl", new byte[200_000]));
        Assert.Throws<InvalidDataException>(() => new ProjectImporter(new ImportLimits(MaxBytes: 100_000)).Import(temp.Library, big, null, []));
        var many = Zip(temp, "many.zip", ("a.stl", Model), ("b.stl", Model));
        Assert.Throws<InvalidDataException>(() => new ProjectImporter(new ImportLimits(MaxFiles: 1)).Import(temp.Library, many, null, []));
        var empty = Zip(temp, "empty.zip", ("a.jpg", [1]));
        Assert.Throws<InvalidDataException>(() => new ProjectImporter().Import(temp.Library, empty, null, []));
        Assert.Empty(Directory.EnumerateFileSystemEntries(temp.Library));
    }

    private static byte[] Inner(params (string Path, byte[] Data)[] entries)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (entry, data) in entries)
            {
                using var stream = zip.CreateEntry(entry).Open();
                stream.Write(data);
            }
        return memory.ToArray();
    }

    [Fact]
    public void Nested_zip_is_opened_one_level_and_kept()
    {
        using var temp = new TempFolder();
        var other = Shapes.BinaryStl(Shapes.Box(4, 5, 6));
        var deep = Inner(("fondo.stl", Shapes.BinaryStl(Shapes.Box(7, 8, 9))));
        var zip = Zip(temp, "Gancio.zip", ("a.stl", Model), ("parti.zip", Inner(("copia.stl", Model), ("b.stl", other), ("altro.zip", deep))));
        new ProjectImporter().Import(temp.Library, zip, "Ricambi", []);
        // Il modello già presente fuori non si ripete; lo ZIP di secondo livello resta chiuso.
        Assert.Equal([@"files\a.stl", @"files\parti\b.stl", @"source\parti.zip", @"source\parti\altro.zip"], Files(temp));
    }

    [Fact]
    public void An_archive_with_models_only_in_a_nested_zip_is_recognized()
    {
        using var temp = new TempFolder();
        var zip = Zip(temp, "Gancio.zip", ("parti.zip", Inner(("b.stl", Model))));
        Assert.True(ProjectImporter.HasModels(zip));
        Assert.Equal(1, ProjectImporter.Inspect(temp.Library, zip, [], []).Models);
        Assert.False(ProjectImporter.HasModels(Zip(temp, "fondo.zip", ("x.zip", Inner(("y.zip", Inner(("b.stl", Model))))))));
        // Danneggiato: resta un file qualunque e non blocca il resto.
        new ProjectImporter().Import(temp.Library, Zip(temp, "Rotto.zip", ("a.stl", Model), ("rotto.zip", [1, 2, 3])), "Ricambi", []);
        Assert.Equal([@"files\a.stl", @"source\rotto.zip"], Files(temp));
    }

    [Fact]
    public void Nested_zip_has_the_same_checks_and_a_shared_limit()
    {
        using var temp = new TempFolder();
        Assert.Throws<InvalidDataException>(() => new ProjectImporter().Import(temp.Library, Zip(temp, "x.zip", ("a.stl", Model), ("i.zip", Inner(("../../fuori.stl", Model)))), null, []));
        var data = new byte[60_000];
        var big = Zip(temp, "big.zip", ("a.stl", data), ("i.zip", Inner(("b.stl", data))));
        Assert.Throws<InvalidDataException>(() => new ProjectImporter(new ImportLimits(MaxBytes: 100_000)).Import(temp.Library, big, null, []));
        Assert.Throws<InvalidDataException>(() => new ProjectImporter(new ImportLimits(MaxFiles: 2)).Import(temp.Library, big, null, []));
        Assert.Empty(Directory.EnumerateFileSystemEntries(temp.Library));
    }

    [Fact]
    public void Folder_import_copies_and_keeps_the_original()
    {
        using var temp = new TempFolder();
        var source = Directory.CreateDirectory(Path.Combine(temp.Root, "Il_mio_pezzo")).FullName;
        File.WriteAllBytes(Path.Combine(source, "p.stl"), Model);
        Assert.Equal(@"ricambi\il_mio_pezzo", new ProjectImporter().Import(temp.Library, source, "Ricambi", []).RelativePath);
        Assert.True(File.Exists(Path.Combine(source, "p.stl")));
        Assert.Throws<InvalidDataException>(() => new ProjectImporter().Import(temp.Library, temp.Root, null, []));
    }

    private static ImportResult Auto(TempFolder temp, string zip) =>
        new ProjectImporter().Add(temp.Library, zip, LibraryScanner.Scan(temp.Library).Projects);

    private static string[] Files(TempFolder temp) =>
        [.. Assert.Single(LibraryScanner.Scan(temp.Library).Projects).Files.Select(f => f.RelativePath).Order(StringComparer.Ordinal)];

    [Fact]
    public void Adding_completes_the_same_project_without_duplicates()
    {
        using var temp = new TempFolder();
        var other = Shapes.BinaryStl(Shapes.Box(4, 5, 6));
        Auto(temp, Zip(temp, "Vase - 1234567.zip", ("files/a.stl", Model)));
        var same = Auto(temp, Zip(temp, "Vase_1234567.zip", ("files/rinominato.stl", Model)));
        Assert.Equal((true, 0), (same.Merged, same.Added));
        var more = Auto(temp, Zip(temp, "Vase - 1234567 (1).zip", ("files/a.stl", other), ("README.txt", "Vase by Ada on Thingiverse: https://www.thingiverse.com/thing:1234567"u8.ToArray())));
        Assert.Equal((true, 2, @"casa\decorazioni\vase"), (more.Merged, more.Added, more.RelativePath));
        Assert.Equal([@"docs\readme.txt", @"files\a.stl", @"files\a_2.stl"], Files(temp));
        Assert.Equal(Model, File.ReadAllBytes(Path.Combine(temp.Library, @"Casa\Decorazioni\Vase\files\a.stl")));
    }

    [Fact]
    public void Adding_follows_the_folder_of_the_archive()
    {
        using var temp = new TempFolder();
        Auto(temp, Zip(temp, "Spice rack.zip", ("a.stl", Model)));
        var inside = Path.Combine(temp.Library, @"casa\cucina\spice_rack\variante.zip");
        File.Move(Zip(temp, "v.zip", ("b.stl", Shapes.BinaryStl(Shapes.Box(4, 5, 6)))), inside);
        Assert.True(Auto(temp, inside).Merged);
        File.Delete(inside);
        Assert.Equal([@"files\a.stl", @"files\b.stl"], Files(temp));
        var beside = Path.Combine(temp.Library, @"Casa\Cucina\Vase.zip");
        File.Move(Zip(temp, "w.zip", ("c.stl", Model)), beside);
        Assert.Equal(@"casa\cucina\vase", Auto(temp, beside).RelativePath);
    }

    [Fact]
    public void Only_archives_with_printable_models_are_recognized()
    {
        using var temp = new TempFolder();
        Assert.True(ProjectImporter.HasModels(Zip(temp, "a.zip", ("x/A.STL", Model))));
        Assert.False(ProjectImporter.HasModels(Zip(temp, "b.zip", ("disegno.dwg", [1]), ("__MACOSX/a.stl", [1]))));
    }

    [Fact]
    public void Inspect_proposes_without_touching_anything()
    {
        using var temp = new TempFolder();
        var zip = Zip(temp, "pezzi - 1234567.zip", ("files/a.stl", Model), ("README.txt", "Soap Dispenser by Ada on Thingiverse: https://www.thingiverse.com/thing:1234567"u8.ToArray()));
        var info = ProjectImporter.Inspect(temp.Library, zip, [], []);
        Assert.Equal(("pezzi", "Ada", "https://www.thingiverse.com/thing:1234567", 1), (info.Name, info.Author, info.SourceUrl, info.Models));
        Assert.Empty(Directory.EnumerateFileSystemEntries(temp.Library));
        // I dati della pagina del sito valgono più del nome del file.
        var page = ThingiverseSite.ReadPage("https://www.thingiverse.com/thing:1234567/files", "Soap Dispenser by Ada - Thingiverse");
        Assert.Equal(("Soap Dispenser", @"casa\bagno"), (ProjectImporter.Inspect(temp.Library, zip, [], [], page).Name, ProjectImporter.Inspect(temp.Library, zip, [], [], page).Category));
        new ProjectImporter().Add(temp.Library, zip, [], "Mie cose", page);
        var project = Assert.Single(LibraryScanner.Scan(temp.Library).Projects);
        Assert.Equal((@"mie_cose\soap_dispenser", "Soap Dispenser", "Ada"), (project.RelativePath, project.Name, project.Metadata.Author));
        Assert.Equal(project.Name, ProjectImporter.Inspect(temp.Library, zip, [project], ["Mie cose"]).Existing!.Name);
    }

    [Fact]
    public void Same_name_is_told_apart_by_author()
    {
        using var temp = new TempFolder();
        string Add(string author, int id) => new ProjectImporter().Add(temp.Library, Zip(temp, $"{id}.zip", ("a.stl", Model)), LibraryScanner.Scan(temp.Library).Projects, "Vasi",
            new ProjectMetadata { Name = "Vase", Author = author, SourceUrl = $"https://www.thingiverse.com/thing:{id}" }).RelativePath;
        Assert.Equal(@"vasi\vase", Add("Ada", 1));
        Assert.Equal(@"vasi\vase_bob_b", Add("Bob_B", 2));
        Assert.Equal(@"vasi\vase_bob_b_2", Add("Bob_B", 3));
    }

    [Fact]
    public void Inbox_finds_only_what_is_new()
    {
        using var temp = new TempFolder();
        var folder = Directory.CreateDirectory(Path.Combine(temp.Root, "download")).FullName;
        string In(string name, params (string, byte[])[] entries)
        {
            var target = Path.Combine(folder, name);
            File.Move(Zip(temp, name, entries), target);
            return target;
        }
        In("vecchio.zip", ("a.stl", Model));
        var inbox = new Inbox(temp.Paths);
        inbox.Begin(folder);
        Assert.Empty(inbox.Find(folder).Items);

        var zip = In("nuovo.zip", ("a.stl", Model));
        In("foto.zip", ("a.jpg", [1]));
        File.WriteAllText(Path.Combine(folder, "rotto.zip"), "non è uno zip");
        var loose = Path.Combine(folder, "pezzo.stl");
        File.WriteAllBytes(loose, Model);
        var extracted = Directory.CreateDirectory(Path.Combine(folder, "estratto", "files")).Parent!.FullName;
        File.WriteAllBytes(Path.Combine(extracted, "files", "b.stl"), Model);
        Assert.True(inbox.Find(folder).Waiting); // la cartella è appena stata scritta
        File.SetCreationTimeUtc(Path.Combine(extracted, "files", "b.stl"), DateTime.UtcNow.AddMinutes(-1));
        using (File.Open(loose, FileMode.Open, FileAccess.Write, FileShare.None)) Assert.DoesNotContain(loose, inbox.Find(folder).Items);
        Assert.Equal([extracted, zip, loose], inbox.Find(folder).Items.Order(StringComparer.Ordinal));

        inbox.MarkSeen([zip, extracted]);
        Assert.Equal([loose], new Inbox(temp.Paths).Find(folder).Items); // ricordato anche dopo il riavvio
    }
}

public class ThingiverseSiteTests
{
    [Theory]
    [InlineData("https://www.thingiverse.com/thing:42", true)]
    [InlineData("https://thingiverse.com/", true)]
    [InlineData("http://www.thingiverse.com/", false)]
    [InlineData("https://thingiverse.com.evil.example/", false)]
    [InlineData("https://evilthingiverse.com/", false)]
    [InlineData(null, false)]
    public void Only_the_real_site_is_recognized(string? url, bool expected) => Assert.Equal(expected, ThingiverseSite.IsSite(url));

    [Fact]
    public void Pages_give_name_author_and_source()
    {
        var page = ThingiverseSite.ReadPage("https://www.thingiverse.com/thing:2376777/files?x=1", "Stand by me by eggnot - Thingiverse")!;
        Assert.Equal(("Stand by me", "eggnot", "https://www.thingiverse.com/thing:2376777"), (page.Name, page.Author, page.SourceUrl));
        Assert.Null(ThingiverseSite.ReadPage("https://www.thingiverse.com/search?q=a", "Search"));
        Assert.Null(ThingiverseSite.ReadPage("https://evil.example/thing:1", "a by b - Thingiverse"));
    }

    [Theory]
    [InlineData(".thingiverse.com", "session", true)]
    [InlineData("www.thingiverse.com", "token", true)]
    [InlineData(".thingiverse.com", "_cfuvid", false)]
    [InlineData(".thingiverse.com", "__cf_bm", false)]
    [InlineData(".evil.example", "session", false)]
    public void Only_sign_in_cookies_are_kept(string domain, string name, bool expected) => Assert.Equal(expected, ThingiverseSite.IsSessionCookie(domain, name));

    [Fact]
    public void Search_addresses_are_escaped()
    {
        Assert.Equal("https://www.thingiverse.com/search?q=vaso%20%26%20co&category_id=67&type=things", ThingiverseSite.SearchUrl(" vaso & co ", 67));
        Assert.Equal("https://www.thingiverse.com/search?type=things", ThingiverseSite.SearchUrl(""));
    }

    [Theory]
    [InlineData("\"in\"", SiteSession.SignedIn)]
    [InlineData("\"out\"", SiteSession.SignedOut)]
    [InlineData("\"check\"", SiteSession.Check)]
    [InlineData("null", SiteSession.Unknown)]
    public void Session_is_read(string json, SiteSession expected) => Assert.Equal(expected, ThingiverseSite.ParseSession(json));
}
