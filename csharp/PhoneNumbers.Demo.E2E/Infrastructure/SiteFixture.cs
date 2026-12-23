using System.Runtime.CompilerServices;
using Microsoft.Playwright;
using Xunit;

namespace PhoneNumbers.Demo.E2E.Infrastructure;

/// <summary>Every E2E test class joins this collection: one site and one browser per run.</summary>
[CollectionDefinition(Name)]
public sealed class SiteCollection : ICollectionFixture<SiteFixture>
{
    public const string Name = "published demo site";
}

/// <summary>
/// The site under test and the browser that drives it. With <c>DEMO_BASE_URL</c> set (the
/// post-deploy smoke job) the tests run against that URL and nothing is published or hosted.
/// Otherwise the demo's Release publish output is served by <see cref="PagesHost"/>, under the
/// same path GitHub Pages serves it from.
/// </summary>
public sealed class SiteFixture : IAsyncLifetime
{
    /// <summary>
    /// GitHub Pages serves this project site under <c>/&lt;repository&gt;/</c>, and
    /// <c>deploy-demo.yml</c> publishes with that <c>PathBase</c>. The host is fixed to it rather
    /// than read from the published <c>&lt;base href&gt;</c>, so a publish with the wrong base fails
    /// here exactly as it would on Pages.
    /// </summary>
    public const string PathBase = "/libphonenumber-csharp/";

    private IPlaywright? _playwright;
    private PagesHost? _host;

    public IBrowser Browser { get; private set; } = null!;

    /// <summary>The demo's root URL, always ending in <c>/</c>.</summary>
    public Uri BaseUrl { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        // Every assertion auto-waits up to this long; a broken page fails fast, with a trace.
        Assertions.SetDefaultExpectTimeout(10_000);

        var external = Environment.GetEnvironmentVariable("DEMO_BASE_URL");
        if (!string.IsNullOrWhiteSpace(external))
        {
            BaseUrl = new Uri(external.EndsWith('/') ? external : external + "/");
        }
        else
        {
            var site = await PublishedSite.LocateAsync();
            _host = await PagesHost.StartAsync(site, PathBase);
            BaseUrl = new Uri(_host.Origin, PathBase);
        }

        Traces.Reset();
        _playwright = await Playwright.CreateAsync();
        Browser = await _playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
    }

    /// <summary>
    /// Opens a fresh, isolated browser context (its own storage) for one test. The trace is
    /// named after the calling test plus <paramref name="variant"/> for theory cases.
    /// </summary>
    public Task<BrowserSession> OpenAsync(
        SessionOptions? options = null,
        string? variant = null,
        [CallerMemberName] string test = "")
        => BrowserSession.OpenAsync(this, options ?? new SessionOptions(), variant is null ? test : $"{test}({variant})");

    public async Task DisposeAsync()
    {
        if (Browser is not null)
            await Browser.CloseAsync();
        _playwright?.Dispose();
        if (_host is not null)
            await _host.DisposeAsync();
    }
}
