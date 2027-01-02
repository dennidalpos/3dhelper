using ThreeDHelper.Core.Library;
using ThreeDHelper.Infrastructure.Library;

namespace ThreeDHelper.Tests;

/// <summary>Regole con cui due progetti in cartelle diverse si considerano lo stesso.</summary>
public class DuplicateFinderTests
{
    private static Project Make(string root, string path, string? url, params string[] models) => new()
    {
        Root = root,
        RelativePath = path,
        Name = path,
        Category = "",
        Metadata = new ProjectMetadata { SourceUrl = url },
        Files = [.. models.Select(m => new ProjectFile(m, FileKind.Model, 1, default))],
    };

    // Nelle prove il nome del file fa da hash; "?" è un modello non ancora letto.
    private static Dictionary<string, IReadOnlyList<ProjectCopy>> Find(params Project[] projects) => DuplicateFinder.Find(projects, (_, f) => f.RelativePath == "?" ? null : f.RelativePath);

    [Fact]
    public void Same_source_matches_across_roots_only()
    {
        var (a, b, c) = (Make("A", "x", "https://www.thingiverse.com/thing:12", "1"), Make("B", "y", "http://thingiverse.com/thing:12/files", "2"), Make("A", "z", "https://www.thingiverse.com/thing:12", "3"));
        var found = Find(a, b, c);
        Assert.Equal([new(b)], found[DuplicateFinder.Key(a)]);
        Assert.Equal([new(a), new(c)], found[DuplicateFinder.Key(b)]);
        Assert.Empty(Find(a, c));
    }

    [Fact]
    public void Hashes_decide_only_when_a_source_is_missing()
    {
        Assert.Equal(2, Find(Make("A", "x", null, "1", "2"), Make("B", "y", "https://www.thingiverse.com/thing:12", "2", "1")).Count);
        Assert.Empty(Find(Make("A", "x", "https://www.thingiverse.com/thing:11", "1"), Make("B", "y", "https://www.thingiverse.com/thing:12", "1")));
    }

    [Fact]
    public void Partial_or_unknown_models_do_not_match()
    {
        Assert.Empty(Find(Make("A", "x", null, "1", "2"), Make("B", "y", null, "1")));
        Assert.Empty(Find(Make("A", "x", null, "?"), Make("B", "y", null, "?")));
        Assert.Empty(Find(Make("A", "x", null), Make("B", "y", null)));
    }

    [Fact]
    public void Incomplete_copies_are_only_a_hint_and_come_last()
    {
        var (full, part, same) = (Make("A", "x", null, "1", "2", "3"), Make("B", "y", null, "1", "3"), Make("C", "z", null, "3", "2", "1"));
        var found = Find(full, part, same);
        Assert.Equal([new(same), new(part, 2)], found[DuplicateFinder.Key(full)]);
        Assert.All(found[DuplicateFinder.Key(part)], c => Assert.Equal((2, false), (c.SharedModels, c.IsCertain)));
        // Due origini diverse non si confondono, e un solo modello generico in comune non basta.
        Assert.Empty(Find(Make("A", "x", "https://www.thingiverse.com/thing:1", "1", "2", "3"), Make("B", "y", "https://www.thingiverse.com/thing:2", "1", "3")));
        Assert.Empty(Find(Make("A", "x", null, "1", "2", "3"), Make("B", "y", null, "1", "9")));
    }

    [Fact]
    public void Filling_metadata_keeps_own_values_and_both_notes()
    {
        var merged = new ProjectMetadata { Author = "Ada", Notes = "mia" }.FillFrom(new ProjectMetadata { Author = "Bruno", License = "MIT", Notes = "sua", Favorite = true });
        Assert.Equal(("Ada", "MIT", "mia\n\nsua", true), (merged.Author, merged.License, merged.Notes, merged.Favorite));
    }
}
