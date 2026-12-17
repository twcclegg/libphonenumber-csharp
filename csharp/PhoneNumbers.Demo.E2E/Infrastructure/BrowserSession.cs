using Microsoft.Playwright;
using PhoneNumbers.Demo.E2E.Pages;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace PhoneNumbers.Demo.E2E.Infrastructure;

/// <summary>What a test may change about its browser. Everything else is pinned.</summary>
public sealed record SessionOptions
{
    public static readonly ViewportSize Desktop = new() { Width = 1280, Height = 800 };
    public static readonly ViewportSize Phone = new() { Width = 375, Height = 812 };

    public ColorScheme ColorScheme { get; init; } = ColorScheme.Light;
    public ViewportSize Viewport { get; init; } = Desktop;
    public bool Clipboard { get; init; }
}

/// <summary>
/// One test's isolated browser context and page. It pins every environment-dependent setting,
/// keeps the run off the network, records everything that went wrong in the page, and records a
/// Playwright trace. The trace is kept only for a test that failed: one that reached
/// <see cref="AssertNoProblems"/> cleanly discards it (each holds the ~5 MB runtime download).
/// </summary>
public sealed class BrowserSession : IAsyncDisposable
{
    // index.html loads its web fonts from here. They are answered locally with an empty
    // stylesheet: no network in the run, and text falls back to the system fonts.
    private static readonly string[] FontHosts = ["fonts.googleapis.com", "fonts.gstatic.com"];

    private readonly IBrowserContext _context;
    private readonly string _siteHost;
    private readonly string _name;
    private readonly List<string> _problems = [];
    private readonly HashSet<string> _fallbackDocuments = [];
    private bool _passed;

    private BrowserSession(IBrowserContext context, IPage page, string siteHost, string name)
    {
        _context = context;
        Page = page;
        _siteHost = siteHost;
        _name = name;
        Layout = new Layout(page);
    }

    public IPage Page { get; }

    public Layout Layout { get; }

    internal static async Task<BrowserSession> OpenAsync(SiteFixture site, SessionOptions options, string name)
    {
        var context = await site.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = site.BaseUrl.ToString(),
            Locale = "en-US",
            TimezoneId = "UTC",
            ReducedMotion = ReducedMotion.Reduce,
            ColorScheme = options.ColorScheme,
            ViewportSize = options.Viewport,
        });
        context.SetDefaultTimeout(10_000);
        context.SetDefaultNavigationTimeout(30_000);

        if (options.Clipboard)
        {
            await context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"],
                new BrowserContextGrantPermissionsOptions { Origin = site.BaseUrl.GetLeftPart(UriPartial.Authority) });
        }

        await context.RouteAsync("https://fonts.googleapis.com/**",
            route => route.FulfillAsync(new RouteFulfillOptions { Status = 200, ContentType = "text/css", Body = "" }));
        await context.RouteAsync("https://fonts.gstatic.com/**", route => route.AbortAsync());

        await context.Tracing.StartAsync(new TracingStartOptions { Title = name, Snapshots = true, Screenshots = true });

        var page = await context.NewPageAsync();
        var session = new BrowserSession(context, page, site.BaseUrl.Host, name);
        session.Watch(page);
        return session;
    }

    /// <summary>
    /// Opens <paramref name="route"/> (relative to the site root) and waits for the app to boot,
    /// i.e. for the routed page's <c>&lt;h1&gt;</c>. The WebAssembly runtime download is the slow
    /// part of a cold start, so this one wait gets longer than the default.
    /// </summary>
    public async Task<Layout> GoToAsync(string route)
    {
        await Page.GotoAsync(route);
        try
        {
            await Expect(Layout.Heading).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 30_000 });
        }
        catch (PlaywrightException)
        {
            // A heading timeout says nothing about why: the failed requests and errors do.
            lock (_problems)
            {
                Assert.Fail(_problems.Count == 0
                    ? $"The app did not boot at '{route}', with no error or failed request: was the page served at all (a deep link needs 404.html)?"
                    : $"The app did not boot at '{route}'. The page reported:\n" + string.Join("\n", _problems));
            }
        }

        return Layout;
    }

    /// <summary>
    /// Fails the test if the page logged a console error, threw, failed a request, got an error
    /// status, or contacted any host but the site's own and the font hosts. The last guards the
    /// demo's "static site, no third-party dependencies" rule. Call it last: passing it marks the
    /// test as passed, so its trace is discarded.
    /// </summary>
    public void AssertNoProblems()
    {
        lock (_problems)
            Assert.True(_problems.Count == 0, "The page reported problems:\n" + string.Join("\n", _problems));
        _passed = true;
    }

    private void Watch(IPage page)
    {
        page.Console += (_, message) =>
        {
            if (message.Type == "error" && !IsFallbackDocumentNotice(message))
                Report($"console error: {message.Text}");
        };
        page.PageError += (_, error) => Report($"uncaught exception: {error}");
        page.RequestFailed += (_, request) =>
        {
            if (!IsFontHost(request.Url))
                Report($"request failed: {request.Url} ({request.Failure})");
        };
        page.Response += (_, response) =>
        {
            // A deep link is answered 404 with 404.html: that is how the app boots on Pages.
            if (response.Request.IsNavigationRequest && response.Status == 404)
            {
                lock (_fallbackDocuments)
                    _fallbackDocuments.Add(response.Url);
            }
            else if (response.Status >= 400)
            {
                Report($"HTTP {response.Status}: {response.Url}");
            }
        };
        page.Request += (_, request) =>
        {
            if (Uri.TryCreate(request.Url, UriKind.Absolute, out var uri)
                && uri.Scheme is "http" or "https"
                && uri.Host != _siteHost
                && !IsFontHost(request.Url))
            {
                Report($"third-party request: {request.Url}");
            }
        };
    }

    private void Report(string problem)
    {
        lock (_problems)
            _problems.Add(problem);
    }

    // Chrome logs the 404 status of a deep link's document as a console error. That one is
    // expected; a 404 for anything the page itself loads is still reported.
    private bool IsFallbackDocumentNotice(IConsoleMessage message)
    {
        if (!message.Text.StartsWith("Failed to load resource", StringComparison.Ordinal))
            return false;
        lock (_fallbackDocuments)
            return _fallbackDocuments.Any(url => message.Location.StartsWith(url + ":", StringComparison.Ordinal));
    }

    private static bool IsFontHost(string url)
        => Uri.TryCreate(url, UriKind.Absolute, out var uri) && FontHosts.Contains(uri.Host);

    public async ValueTask DisposeAsync()
    {
        await _context.Tracing.StopAsync(_passed ? new TracingStopOptions() : new TracingStopOptions { Path = Traces.PathFor(_name) });
        await _context.CloseAsync();
    }
}
