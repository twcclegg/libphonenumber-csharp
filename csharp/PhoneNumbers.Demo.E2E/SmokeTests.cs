using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Playwright;
using PhoneNumbers.Demo.E2E.Infrastructure;
using PhoneNumbers.Demo.E2E.Pages;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace PhoneNumbers.Demo.E2E;

/// <summary>
/// Every page boots from a deep link under the Pages path base: proves the base href, the
/// HTML file published for each route, the fingerprinted asset names and the trimmed WebAssembly runtime together.
/// Also the post-deploy check against the live site (Category=Smoke).
/// </summary>
[Collection(SiteCollection.Name)]
[Trait("Category", "Smoke")]
public sealed class SmokeTests(SiteFixture site)
{
    public static TheoryData<string, string> Routes => new()
    {
        { HomePage.Route, HomePage.Heading },
        { "parse", ParseValidatePage.Heading },
        { "format", FormattingPage.Heading },
        { "find", FindNumbersPage.Heading },
        { "geo", GeoTimezonePage.Heading },
        { "short", ShortNumbersPage.Heading },
        { "live", LiveFormatterPage.Heading },
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task deep_link_boots_the_page_without_errors(string route, string heading)
    {
        await using var session = await site.OpenAsync(variant: route);

        var layout = await session.GoToAsync(route);

        await Expect(layout.Heading).ToHaveTextAsync(heading);
        await Expect(layout.ErrorBanner).ToBeHiddenAsync();
        session.AssertNoProblems();
    }

    /// <summary>
    /// What a search engine sees: StaticPages.targets publishes a file per route, so each answers
    /// 200 (a 404.html fallback boots the app but is never indexed) with metadata of its own.
    /// </summary>
    [Fact]
    public async Task every_route_is_a_page_search_engines_can_index()
    {
        const string siteUrl = "https://twcclegg.github.io/libphonenumber-csharp/";
        // Home last: a client-side navigation has to change the title for the comparison to mean
        // anything, and the session starts there.
        (string Route, string NavTitle)[] pages =
        [
            ("parse", ParseValidatePage.Heading),
            ("format", FormattingPage.Heading),
            ("live", LiveFormatterPage.Heading),
            ("find", FindNumbersPage.Heading),
            ("geo", GeoTimezonePage.Heading),
            ("short", ShortNumbersPage.Heading),
            (HomePage.Route, "Home"),
        ];
        await using var session = await site.OpenAsync();
        var layout = await session.GoToAsync(HomePage.Route);
        var request = session.Page.APIRequest;
        var descriptions = new HashSet<string>();

        foreach (var (route, navTitle) in pages)
        {
            var response = await request.GetAsync(route, new APIRequestContextOptions { MaxRedirects = 0 });
            Assert.True(response.Status == 200, $"'{route}': HTTP {response.Status}");
            var html = await response.TextAsync();
            Assert.Equal(siteUrl + route, Single(html, "<link rel=\"canonical\" href=\"([^\"]*)\""));
            Assert.True(descriptions.Add(Single(html, "<meta name=\"description\" content=\"([^\"]*)\"")),
                $"'{route}' repeats another page's description");

            // The app's own <PageTitle> has to agree with the title in the file.
            await layout.NavLink(navTitle).ClickAsync();
            await Expect(session.Page).ToHaveTitleAsync(Single(html, "<title>([^<]*)</title>"));
        }

        var sitemap = XDocument.Parse(await (await request.GetAsync("sitemap.xml")).TextAsync());
        Assert.Equal(
            pages.Select(p => siteUrl + p.Route).Order(),
            sitemap.Descendants().Where(e => e.Name.LocalName == "loc").Select(e => e.Value).Order());

        // The files can be opened by name as well: index.html drops the suffix before Blazor routes.
        await session.GoToAsync("parse.html?n=%2B442079460958&r=GB#top");
        await Expect(session.Page).ToHaveURLAsync(new Uri(site.BaseUrl, "parse?n=%2B442079460958&r=GB#top").ToString());
        await Expect(layout.Heading).ToHaveTextAsync(ParseValidatePage.Heading);
        await session.GoToAsync("index.html");
        await Expect(session.Page).ToHaveURLAsync(site.BaseUrl.ToString());
        await Expect(layout.Heading).ToHaveTextAsync(HomePage.Heading);

        // Any other path still gets the app, which says the page doesn't exist.
        var unknown = await request.GetAsync("no-such-page");
        Assert.Equal(404, unknown.Status);
        Assert.Contains("id=\"app\"", await unknown.TextAsync(), StringComparison.Ordinal);
        session.AssertNoProblems();
    }

    private static string Single(string html, string pattern)
        => WebUtility.HtmlDecode(Assert.Single(Regex.Matches(html, pattern)).Groups[1].Value);
}
