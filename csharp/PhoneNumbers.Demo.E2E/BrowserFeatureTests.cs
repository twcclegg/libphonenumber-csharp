using Microsoft.Playwright;
using PhoneNumbers.Demo.E2E.Infrastructure;
using PhoneNumbers.Demo.E2E.Pages;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace PhoneNumbers.Demo.E2E;

/// <summary>
/// What bUnit mocks away: the <c>window.phoneDemo</c> helpers in index.html, storage across a
/// reload, real keyboard focus and the viewport-driven layout.
/// </summary>
[Collection(SiteCollection.Name)]
public sealed class BrowserFeatureTests(SiteFixture site)
{
    [Fact]
    public async Task theme_toggle_switches_to_dark_and_survives_a_reload()
    {
        await using var session = await site.OpenAsync(new SessionOptions { ColorScheme = ColorScheme.Light });
        var layout = await session.GoToAsync(HomePage.Route);
        await Expect(layout.Html).ToHaveAttributeAsync("data-theme", "light");

        await layout.ThemeToggle.ClickAsync();

        await Expect(layout.Html).ToHaveAttributeAsync("data-theme", "dark");
        await Expect(layout.ThemeToggle).ToHaveAccessibleNameAsync("Switch to light mode");
        Assert.Equal("dark", await session.Page.EvaluateAsync<string>("localStorage.getItem('theme')"));

        await session.Page.ReloadAsync();

        // Set by the pre-paint script, before Blazor has booted.
        await Expect(layout.Html).ToHaveAttributeAsync("data-theme", "dark");
        await Expect(layout.ThemeToggle).ToHaveAccessibleNameAsync("Switch to light mode");
        session.AssertNoProblems();
    }

    // The icons come from assets/brand/, linked into wwwroot by the demo's csproj. Headless Chromium
    // never fetches a favicon by itself, so nothing else here would notice one missing.
    [Fact]
    public async Task favicon_follows_the_theme_and_every_icon_is_served()
    {
        await using var session = await site.OpenAsync(new SessionOptions { ColorScheme = ColorScheme.Light });
        var layout = await session.GoToAsync(HomePage.Route);
        await Expect(layout.Favicon).ToHaveAttributeAsync("href", "logo.svg");

        await layout.ThemeToggle.ClickAsync();

        await Expect(layout.Favicon).ToHaveAttributeAsync("href", "logo-dark.svg");
        foreach (var icon in new[] { "favicon.svg", "logo.svg", "logo-dark.svg" })
        {
            var response = await session.Page.APIRequest.GetAsync(icon);
            Assert.True(response.Ok, $"{icon}: HTTP {response.Status}");
            Assert.Contains("svg", response.Headers["content-type"], StringComparison.Ordinal);
        }

        session.AssertNoProblems();
    }

    [Fact]
    public async Task collapsed_sidebar_stays_collapsed_after_a_reload()
    {
        await using var session = await site.OpenAsync();
        var layout = await session.GoToAsync(HomePage.Route);

        await layout.SidebarToggle.ClickAsync();

        await Expect(layout.SidebarToggle).ToHaveAccessibleNameAsync("Expand sidebar");
        Assert.Equal("collapsed", await session.Page.EvaluateAsync<string>("localStorage.getItem('sidebar')"));

        await session.Page.ReloadAsync();

        await Expect(layout.SidebarToggle).ToHaveAccessibleNameAsync("Expand sidebar");
        session.AssertNoProblems();
    }

    [Fact]
    public async Task share_button_copies_the_current_link()
    {
        var util = PhoneNumberUtil.GetInstance();
        var number = util.Format(util.GetExampleNumber("GB"), PhoneNumberFormat.INTERNATIONAL);
        await using var session = await site.OpenAsync(new SessionOptions { Clipboard = true });
        var layout = await session.GoToAsync(ParseValidatePage.Route(number, "GB"));

        await layout.ShareLink.ClickAsync();

        // Shown once phoneDemo.copyText has resolved, so the clipboard is written by now.
        await Expect(layout.ShareLink).ToHaveAccessibleNameAsync("Link copied");
        Assert.Equal(session.Page.Url, await session.Page.EvaluateAsync<string>("navigator.clipboard.readText()"));
        session.AssertNoProblems();
    }

    [Fact]
    public async Task keyboard_navigation_moves_focus_to_the_new_page_heading()
    {
        await using var session = await site.OpenAsync();
        var layout = await session.GoToAsync(HomePage.Route);

        await layout.NavLink(ParseValidatePage.Heading).FocusAsync();
        await session.Page.Keyboard.PressAsync("Enter");

        await Expect(layout.Heading).ToHaveTextAsync(ParseValidatePage.Heading);
        await Expect(layout.Heading).ToBeFocusedAsync();
        session.AssertNoProblems();
    }

    [Fact]
    public async Task phone_layout_navigates_through_the_menu()
    {
        await using var session = await site.OpenAsync(new SessionOptions { Viewport = SessionOptions.Phone });
        var layout = await session.GoToAsync(HomePage.Route);

        await layout.OpenNavigation.ClickAsync();
        await Expect(layout.OpenNavigation).ToHaveAttributeAsync("aria-expanded", "true");
        await layout.NavLink(FormattingPage.Heading).ClickAsync();

        await Expect(layout.Heading).ToHaveTextAsync(FormattingPage.Heading);
        await Expect(layout.OpenNavigation).ToHaveAttributeAsync("aria-expanded", "false");
        session.AssertNoProblems();
    }
}
