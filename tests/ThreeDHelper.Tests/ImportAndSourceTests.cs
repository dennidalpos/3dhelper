using System.IO.Compression;
using System.Net;
using System.Text;
using ThreeDHelper.Core.Sources;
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
        Assert.Equal(@"Vasi\Bear paw vase", result.RelativePath);
        var project = Assert.Single(LibraryScanner.Scan(temp.Library).Projects);
        Assert.Equal("https://www.thingiverse.com/thing:991400", project.Metadata.SourceUrl);
        Assert.Equal([@"docs\README.txt", @"files\_con.stl", @"files\a b.stl", @"images\x.jpg"], project.Files.Select(f => f.RelativePath).Order(StringComparer.Ordinal));
        Assert.False(Directory.Exists(Path.Combine(temp.Library, LibraryScanner.StagingFolder)));
        Assert.True(File.Exists(zip));
        Assert.Equal(@"Vasi\Bear paw vase (2)", new ProjectImporter().Import(temp.Library, zip, null, []).RelativePath);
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

    [Fact]
    public void Folder_import_copies_and_keeps_the_original()
    {
        using var temp = new TempFolder();
        var source = Directory.CreateDirectory(Path.Combine(temp.Root, "Il_mio_pezzo")).FullName;
        File.WriteAllBytes(Path.Combine(source, "p.stl"), Model);
        Assert.Equal(@"Ricambi\Il mio pezzo", new ProjectImporter().Import(temp.Library, source, "Ricambi", []).RelativePath);
        Assert.True(File.Exists(Path.Combine(source, "p.stl")));
        Assert.Throws<InvalidDataException>(() => new ProjectImporter().Import(temp.Library, temp.Root, null, []));
    }

    private static ImportResult Auto(TempFolder temp, string zip) =>
        new ProjectImporter().ImportAutomatically(temp.Library, zip, LibraryScanner.Scan(temp.Library).Projects);

    private static string[] Files(TempFolder temp) =>
        [.. Assert.Single(LibraryScanner.Scan(temp.Library).Projects).Files.Select(f => f.RelativePath).Order(StringComparer.Ordinal)];

    [Fact]
    public void Automatic_import_completes_the_same_project_without_duplicates()
    {
        using var temp = new TempFolder();
        var other = Shapes.BinaryStl(Shapes.Box(4, 5, 6));
        Auto(temp, Zip(temp, "Vase - 1234567.zip", ("files/a.stl", Model)));
        var same = Auto(temp, Zip(temp, "Vase_1234567.zip", ("files/rinominato.stl", Model)));
        Assert.Equal((true, 0), (same.Merged, same.Added));
        var more = Auto(temp, Zip(temp, "Vase - 1234567 (1).zip", ("files/a.stl", other), ("README.txt", "Vase by Ada on Thingiverse: https://www.thingiverse.com/thing:1234567"u8.ToArray())));
        Assert.Equal((true, 2, @"Vasi\Vase"), (more.Merged, more.Added, more.RelativePath));
        Assert.Equal([@"docs\README.txt", @"files\a (2).stl", @"files\a.stl"], Files(temp));
        Assert.Equal(Model, File.ReadAllBytes(Path.Combine(temp.Library, @"Vasi\Vase\files\a.stl")));
    }

    [Fact]
    public void Automatic_import_follows_the_folder_of_the_archive()
    {
        using var temp = new TempFolder();
        Auto(temp, Zip(temp, "Spice rack.zip", ("a.stl", Model)));
        var inside = Path.Combine(temp.Library, @"Cucina\Spice rack\variante.zip");
        File.Move(Zip(temp, "v.zip", ("b.stl", Shapes.BinaryStl(Shapes.Box(4, 5, 6)))), inside);
        Assert.True(Auto(temp, inside).Merged);
        File.Delete(inside);
        Assert.Equal([@"files\a.stl", @"files\b.stl"], Files(temp));
        var beside = Path.Combine(temp.Library, @"Cucina\Vase.zip");
        File.Move(Zip(temp, "w.zip", ("c.stl", Model)), beside);
        Assert.Equal(@"Cucina\Vase", Auto(temp, beside).RelativePath);
    }

    [Fact]
    public void Only_archives_with_printable_models_are_recognized()
    {
        using var temp = new TempFolder();
        Assert.True(ProjectImporter.HasModels(Zip(temp, "a.zip", ("x/A.STL", Model))));
        Assert.False(ProjectImporter.HasModels(Zip(temp, "b.zip", ("disegno.dwg", [1]), ("__MACOSX/a.stl", [1]))));
    }

    [Fact]
    public async Task Downloads_are_reported_even_if_they_arrived_while_closed()
    {
        using var temp = new TempFolder();
        var old = Zip(temp, "vecchio.zip", ("a.stl", Model));
        File.SetCreationTimeUtc(old, DateTime.UtcNow.AddDays(-2));
        var missed = Zip(temp, "perso.zip", ("a.stl", Model));
        var found = new System.Collections.Concurrent.ConcurrentBag<string>();
        using var watcher = new DownloadsWatcher(temp.Root, DateTime.UtcNow.AddDays(-1), found.Add);
        File.Move(Zip(temp, "nuovo.tmp", ("a.stl", Model)), Path.Combine(temp.Root, "nuovo.zip"));
        for (var i = 0; i < 100 && found.Count < 2; i++) await Task.Delay(100);
        Assert.Equal([Path.Combine(temp.Root, "nuovo.zip"), missed], found.Order(StringComparer.Ordinal));
    }
}

public class ThingiverseTests
{
    private sealed class FakeTokens(string? token) : ITokenStore
    {
        public string? Read() => token;
        public void Save(string value) { }
        public void Delete() { }
    }

    private sealed class FakeHttp(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(reply(request));
        }
    }

    private static (ThingiverseSource Source, FakeHttp Http) Create(HttpStatusCode status, string body, string? token = "test-token")
    {
        var http = new FakeHttp(_ => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        return (new ThingiverseSource(new HttpClient(http), new FakeTokens(token)), http);
    }

    [Fact]
    public async Task Search_is_parsed()
    {
        var (source, http) = Create(HttpStatusCode.OK, """{"total":31,"hits":[{"id":7,"name":"Vaso","thumbnail":"https://cdn/x.jpg","creator":{"name":"Ada"}}]}""");
        var page = await source.SearchAsync("vaso & co", 1, default);
        Assert.True(page.HasMore);
        Assert.Equal(new SourceModel("7", "Vaso", "Ada", "https://cdn/x.jpg", "https://www.thingiverse.com/thing:7"), Assert.Single(page.Items));
        Assert.Contains("vaso%20%26%20co", http.Requests[0].RequestUri!.AbsoluteUri);
        Assert.Equal("Bearer test-token", http.Requests[0].Headers.Authorization!.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{}", SourceError.InvalidToken)]
    [InlineData(HttpStatusCode.Forbidden, "{}", SourceError.AccessDenied)]
    [InlineData(HttpStatusCode.Forbidden, "<html>", SourceError.AccessDenied)]
    [InlineData(HttpStatusCode.TooManyRequests, "{}", SourceError.RateLimited)]
    [InlineData(HttpStatusCode.NotFound, "{}", SourceError.NotFound)]
    [InlineData(HttpStatusCode.BadGateway, "", SourceError.Network)]
    [InlineData(HttpStatusCode.OK, "<html>", SourceError.InvalidResponse)]
    [InlineData(HttpStatusCode.OK, "{}", SourceError.InvalidResponse)]
    public async Task Failures_are_classified(HttpStatusCode status, string body, SourceError expected)
    {
        var (source, _) = Create(status, body);
        Assert.Equal(expected, (await Assert.ThrowsAsync<SourceException>(() => source.SearchAsync("x", 1, default))).Error);
    }

    [Fact]
    public async Task Rejected_token_reports_the_api_code()
    {
        var (source, _) = Create(HttpStatusCode.Unauthorized, """{"error":"Unauthorized access.","code":401,"type":"INVALID_ACCESS_TOKEN"}""");
        var error = await Assert.ThrowsAsync<SourceException>(() => source.SearchAsync("x", 1, default));
        Assert.Contains("INVALID_ACCESS_TOKEN", error.Message);
        Assert.DoesNotContain("test-token", error.Message);
    }

    [Fact]
    public async Task Bot_challenge_is_not_blamed_on_the_token()
    {
        var http = new FakeHttp(_ =>
        {
            var reply = new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("<html>", Encoding.UTF8, "text/html") };
            reply.Headers.Add("cf-mitigated", "challenge");
            return reply;
        });
        var error = await Assert.ThrowsAsync<SourceException>(() => new ThingiverseSource(new HttpClient(http), new FakeTokens("test-token")).SearchAsync("x", 1, default));
        Assert.Equal(SourceError.AccessDenied, error.Error);
        Assert.Contains("anti-bot", error.Message);
    }

    [Fact]
    public async Task Missing_token_sends_nothing()
    {
        var (source, http) = Create(HttpStatusCode.OK, "{}", token: null);
        Assert.Equal(SourceError.MissingToken, (await Assert.ThrowsAsync<SourceException>(() => source.SearchAsync("x", 1, default))).Error);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task Token_is_only_sent_to_the_api()
    {
        var (source, http) = Create(HttpStatusCode.OK, "dati");
        await source.DownloadAsync(new SourceFile("1", "a", 4, "https://cdn.thingiverse.com/a"), Stream.Null, null, default);
        Assert.Null(http.Requests[0].Headers.Authorization);
        await source.DownloadAsync(new SourceFile("1", "a", 4, "https://api.thingiverse.com/files/1/download"), Stream.Null, null, default);
        Assert.NotNull(http.Requests[1].Headers.Authorization);
        await Assert.ThrowsAsync<SourceException>(() => source.DownloadAsync(new SourceFile("1", "a", 4, "https://evil.example/a"), Stream.Null, null, default));
        await Assert.ThrowsAsync<SourceException>(() => source.DownloadAsync(new SourceFile("1", "a", 4, "http://api.thingiverse.com/a"), Stream.Null, null, default));
        Assert.Equal(2, http.Requests.Count);
    }

    private sealed class FakeSource(byte[] data, bool fail = false) : IModelSource
    {
        public string Name => "Finto";
        public Task<SearchPage> SearchAsync(string query, int page, CancellationToken ct) => throw new NotSupportedException();
        public Task<SourceDetails> GetDetailsAsync(string id, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<SourceFile>> GetFilesAsync(string id, CancellationToken ct) => throw new NotSupportedException();
        public async Task DownloadAsync(SourceFile file, Stream destination, IProgress<long>? progress, CancellationToken ct)
        {
            await destination.WriteAsync(data, ct);
            progress?.Report(data.Length);
            if (fail) throw new SourceException(SourceError.Network, "interrotto");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Download_imports_complete_projects_only(bool fail)
    {
        using var temp = new TempFolder();
        var data = Shapes.BinaryStl(Shapes.Box(1, 2, 3));
        var details = new SourceDetails(new SourceModel("7", "Vaso: bello", "Ada", null, "https://www.thingiverse.com/thing:7"), "", "CC BY", ["vaso"]);
        SourceFile[] files = [new("1", "a.stl", data.Length, ""), new("2", "a.stl", data.Length, ""), new("3", "../b.stl", data.Length, "")];
        var run = new OnlineImporter(temp.Paths, new ProjectImporter()).DownloadAsync(new FakeSource(data, fail), details, files, temp.Library, "", [], null, default);
        if (fail)
        {
            await Assert.ThrowsAsync<SourceException>(() => run);
            Assert.Empty(Directory.EnumerateFileSystemEntries(temp.Library));
        }
        else
        {
            Assert.Equal(@"Vasi\Vaso bello", (await run).RelativePath);
            var project = Assert.Single(LibraryScanner.Scan(temp.Library).Projects);
            Assert.Equal(("CC BY", "Ada", 3), (project.Metadata.License, project.Metadata.Author, project.Files.Count));
        }
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(temp.Paths.Root, "downloads")));
    }

    [Fact]
    public void Credentials_round_trip()
    {
        var store = new CredentialStore($"3dhelper-test/{Guid.NewGuid():N}");
        try
        {
            Assert.Null(store.Read());
            store.Save("prova-è-1");
            Assert.Equal("prova-è-1", store.Read());
        }
        finally
        {
            store.Delete();
        }
        Assert.Null(store.Read());
    }
}
