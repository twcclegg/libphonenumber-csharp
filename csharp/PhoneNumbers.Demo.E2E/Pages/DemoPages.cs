using Microsoft.Playwright;

namespace PhoneNumbers.Demo.E2E.Pages;

// One small class per demo page: its route and the controls a test drives. Locators only, by
// label or role; when the markup changes, the fix is here rather than in every test.

public static class HomePage
{
    public const string Route = "";
    public const string Heading = "Phone numbers, handled.";
}

public static class ParseValidatePage
{
    public const string Heading = "Parse & Validate";

    public static string Route(string number, string region) => $"parse?n={Uri.EscapeDataString(number)}&r={region}";

    public static ILocator ValidBadge(IPage page) => page.GetByText("Valid", new PageGetByTextOptions { Exact = true });
}

public static class FormattingPage
{
    public const string Heading = "Formatting";

    public static string Route(string number, string region) => $"format?n={Uri.EscapeDataString(number)}&r={region}";
}

public static class FindNumbersPage
{
    public const string Heading = "Find Numbers";

    public static string Route(string region) => $"find?r={region}";

    public static ILocator Text(IPage page) => page.GetByLabel("Text", new PageGetByLabelOptions { Exact = true });
}

public static class GeoTimezonePage
{
    public const string Heading = "Geocoding & Timezone";

    public const string LoadingMessage = "Loading geocoding data";

    public static string Route(string number, string region) => $"geo?n={Uri.EscapeDataString(number)}&r={region}";

    public static ILocator LondonExample(IPage page) => page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "UK (London)" });

    /// <summary>A looked-up description. Exact, because the example buttons name places too.</summary>
    public static ILocator Description(IPage page, string text) => page.GetByText(text, new PageGetByTextOptions { Exact = true });
}

public static class ShortNumbersPage
{
    public const string Heading = "Short Numbers";

    public static string Route(string number, string region) => $"short?n={Uri.EscapeDataString(number)}&r={region}";
}

public static class LiveFormatterPage
{
    public const string Heading = "Live Formatter";

    public static string Route(string region) => $"live?r={region}";

    public static ILocator Digits(IPage page) => page.GetByLabel("Phone digits");

    /// <summary>The formatted output, which the digits input names as its description.</summary>
    public static ILocator Output(IPage page) => page.Locator("#live-output");
}
