using Deque.AxeCore.Commons;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;
using PhoneNumbers.Demo.E2E.Infrastructure;
using PhoneNumbers.Demo.E2E.Pages;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace PhoneNumbers.Demo.E2E;

/// <summary>
/// WCAG 2.1 AA, the demo's hard requirement, audited by axe on every page in both themes, with
/// results on screen so the result panels are audited too. No baseline and no ignored rules: a
/// violation is fixed in the demo, and a rule is disabled only for a confirmed axe false
/// positive, with a comment saying why.
/// </summary>
[Collection(SiteCollection.Name)]
public sealed class AccessibilityTests(SiteFixture site)
{
    private static readonly List<string> WcagTags = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];

    // Route, the text that shows the page has rendered its results, and the example button that
    // fills the page when the route alone leaves it empty.
    private static readonly (string Route, string Ready, string? Example)[] Pages = Build();

    public static TheoryData<string, string> Cases()
    {
        var data = new TheoryData<string, string>();
        foreach (var page in Pages)
        {
            data.Add(page.Route, "light");
            data.Add(page.Route, "dark");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task page_has_no_wcag_aa_violations(string route, string theme)
    {
        var page = Pages.Single(p => p.Route == route);
        var scheme = theme == "dark" ? ColorScheme.Dark : ColorScheme.Light;
        await using var session = await site.OpenAsync(new SessionOptions { ColorScheme = scheme }, variant: $"{route},{theme}");
        var layout = await session.GoToAsync(route);
        if (page.Example is not null)
            await layout.Button(page.Example).ClickAsync();
        await Expect(layout.Main).ToContainTextAsync(page.Ready);
        await Expect(layout.Html).ToHaveAttributeAsync("data-theme", theme);

        var result = await session.Page.RunAxe(new AxeRunOptions
        {
            RunOnly = new RunOnlyOptions { Type = "tag", Values = WcagTags },
        });

        Assert.True(result.Violations.Length == 0, Describe(result.Violations));
        session.AssertNoProblems();
    }

    private static (string, string, string?)[] Build()
    {
        var util = PhoneNumberUtil.GetInstance();
        var gb = util.Format(util.GetExampleNumber("GB"), PhoneNumberFormat.INTERNATIONAL);
        return
        [
            (HomePage.Route, HomePage.Heading, null),
            (ParseValidatePage.Route(gb, "GB"), "Parsed Properties", null),
            (FormattingPage.Route(gb, "GB"), "Contextual Formats", null),
            (FindNumbersPage.Route("US"), "Found", "Load Sample Text"),
            (GeoTimezonePage.Route(gb, "GB"), "Time Zones", null),
            (LiveFormatterPage.Route("US"), "Step-by-step formatting", "US number"),
        ];
    }

    private static string Describe(AxeResultItem[] violations)
        => "axe found WCAG violations:\n" + string.Join("\n", violations.Select(v =>
            $"- {v.Id} ({v.Impact}): {v.Help} {v.HelpUrl}\n" +
            string.Join("\n", v.Nodes.Select(n => $"    {n.Target}  {n.Html}"))));
}
