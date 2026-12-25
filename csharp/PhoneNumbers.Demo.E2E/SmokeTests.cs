using PhoneNumbers.Demo.E2E.Infrastructure;
using PhoneNumbers.Demo.E2E.Pages;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace PhoneNumbers.Demo.E2E;

/// <summary>
/// Every page boots from a deep link under the Pages path base: proves the base href, the
/// 404.html fallback, the fingerprinted asset names and the trimmed WebAssembly runtime together.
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
}
