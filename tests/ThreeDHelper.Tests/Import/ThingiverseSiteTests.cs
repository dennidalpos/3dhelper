using ThreeDHelper.Infrastructure.Online;

namespace ThreeDHelper.Tests;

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
