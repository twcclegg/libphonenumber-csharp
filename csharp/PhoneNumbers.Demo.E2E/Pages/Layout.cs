using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace PhoneNumbers.Demo.E2E.Pages;

/// <summary>
/// Locators for what every page shares (MainLayout.razor). Locators only: assertions stay in the
/// tests. Located by role and accessible name, never by CSS class.
/// </summary>
public sealed partial class Layout(IPage page)
{
    public ILocator Html => page.Locator("html");

    public ILocator Main => page.GetByRole(AriaRole.Main);

    /// <summary>The tab icon, which index.html's script swaps with the theme.</summary>
    public ILocator Favicon => page.Locator("link[rel='icon']");

    /// <summary>
    /// The routed page's heading. Scoped to the main landmark because index.html's loading screen
    /// has an h1 too: only the booted app has a main landmark.
    /// </summary>
    public ILocator Heading => Main.GetByRole(AriaRole.Heading, new LocatorGetByRoleOptions { Level = 1 });

    /// <summary>Blazor's own "An unhandled error has occurred" banner (index.html).</summary>
    public ILocator ErrorBanner => page.Locator("#blazor-error-ui");

    public ILocator Navigation => page.GetByRole(AriaRole.Navigation, new PageGetByRoleOptions { Name = "Main navigation" });

    public ILocator NavLink(string title)
        => Navigation.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = title, Exact = true });

    public ILocator OpenNavigation => page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Open navigation" });

    public ILocator SidebarToggle => page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { NameRegex = SidebarToggleName() });

    // The share and theme buttons are rendered twice, in the sidebar and in the mobile topbar,
    // and CSS shows one of the pair for the viewport.
    public ILocator ThemeToggle => Visible(page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { NameRegex = ThemeToggleName() }));

    public ILocator ShareLink => Visible(page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { NameRegex = ShareLinkName() }));

    public ILocator Button(string name) => page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = name, Exact = true });

    private static ILocator Visible(ILocator locator) => locator.Filter(new LocatorFilterOptions { Visible = true });

    [GeneratedRegex("^(Collapse|Expand) sidebar$")]
    private static partial Regex SidebarToggleName();

    [GeneratedRegex("^Switch to (dark|light) mode$")]
    private static partial Regex ThemeToggleName();

    [GeneratedRegex("^(Copy shareable link|Link copied)$")]
    private static partial Regex ShareLinkName();
}
