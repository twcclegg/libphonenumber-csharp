using PhoneNumbers.Demo.E2E.Infrastructure;
using PhoneNumbers.Demo.E2E.Pages;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace PhoneNumbers.Demo.E2E;

/// <summary>
/// One flow per library feature, run in the trimmed WebAssembly build. bUnit runs the library
/// untrimmed on .NET, so code or embedded data the trimmer strips is only caught here. Expected
/// values come from the library itself, so a metadata sync never breaks these tests.
/// </summary>
[Collection(SiteCollection.Name)]
public sealed class LibraryInWasmTests(SiteFixture site)
{
    private static readonly PhoneNumberUtil Util = PhoneNumberUtil.GetInstance();

    [Fact]
    public async Task parse_link_shows_the_number_as_valid()
    {
        var number = Util.GetExampleNumber("GB");
        await using var session = await site.OpenAsync();

        var layout = await session.GoToAsync(ParseValidatePage.Route(Util.Format(number, PhoneNumberFormat.INTERNATIONAL), "GB"));

        await Expect(ParseValidatePage.ValidBadge(session.Page)).ToBeVisibleAsync();
        await Expect(layout.Main).ToContainTextAsync(number.NationalNumber.ToString());
        session.AssertNoProblems();
    }

    [Fact]
    public async Task formatting_page_shows_the_library_formats()
    {
        var number = Util.GetExampleNumber("GB");
        await using var session = await site.OpenAsync();

        var layout = await session.GoToAsync(FormattingPage.Route(Util.Format(number, PhoneNumberFormat.NATIONAL), "GB"));

        await Expect(layout.Main).ToContainTextAsync(Util.Format(number, PhoneNumberFormat.E164));
        await Expect(layout.Main).ToContainTextAsync(Util.Format(number, PhoneNumberFormat.INTERNATIONAL));
        await Expect(layout.Main).ToContainTextAsync(Util.Format(number, PhoneNumberFormat.RFC3966));
        session.AssertNoProblems();
    }

    [Fact]
    public async Task find_numbers_lists_the_number_in_typed_text()
    {
        var number = Util.GetExampleNumber("GB");
        await using var session = await site.OpenAsync();
        var layout = await session.GoToAsync(FindNumbersPage.Route("GB"));

        await FindNumbersPage.Text(session.Page).FillAsync($"Call the office on {Util.Format(number, PhoneNumberFormat.NATIONAL)} after nine.");

        await Expect(layout.Main).ToContainTextAsync("Found 1 number");
        await Expect(layout.Main).ToContainTextAsync(Util.Format(number, PhoneNumberFormat.E164));
        session.AssertNoProblems();
    }

    [Fact]
    public async Task geo_page_paints_a_loading_message_then_shows_the_embedded_data()
    {
        var number = Util.GetExampleNumber("US");
        var description = PhoneNumberOfflineGeocoder.GetInstance().GetDescriptionForNumber(number, Locale.English);
        var zones = PhoneNumberToTimeZonesMapper.GetInstance().GetTimeZonesForNumber(number);
        Assert.False(string.IsNullOrEmpty(description), "The example number has no geocoding data: pick another.");
        var london = PhoneNumberOfflineGeocoder.GetInstance().GetDescriptionForNumber(Util.Parse("+44 20 7946 0958", "GB"), Locale.English);
        await using var session = await site.OpenAsync();
        // Reading the data blocks the browser, so the page has to get its loading message painted
        // first (phoneDemo.afterPaint). An animation frame callback sees what is about to be painted.
        await session.Page.AddInitScriptAsync($$"""
            window.paintedLoadingMessage = false;
            requestAnimationFrame(function check() {
                if (document.body?.textContent.includes('{{GeoTimezonePage.LoadingMessage}}')) window.paintedLoadingMessage = true;
                requestAnimationFrame(check);
            });
            """);

        var layout = await session.GoToAsync(GeoTimezonePage.Route(Util.Format(number, PhoneNumberFormat.E164), "US"));

        await Expect(layout.Main).ToContainTextAsync(description);
        foreach (var zone in zones)
            await Expect(layout.Main).ToContainTextAsync(zone);
        Assert.True(await session.Page.EvaluateAsync<bool>("window.paintedLoadingMessage"), "The data was read before the loading message was painted.");

        // Another country's data is read on demand.
        await GeoTimezonePage.LondonExample(session.Page).ClickAsync();
        await Expect(GeoTimezonePage.Description(session.Page, london)).ToBeVisibleAsync();
        session.AssertNoProblems();
    }

    [Fact]
    public async Task live_formatter_formats_digits_as_they_are_typed()
    {
        var digits = Util.GetExampleNumber("US").NationalNumber.ToString();
        var formatter = Util.GetAsYouTypeFormatter("US");
        var expected = "";
        foreach (var digit in digits)
            expected = formatter.InputDigit(digit);
        await using var session = await site.OpenAsync();
        await session.GoToAsync(LiveFormatterPage.Route("US"));

        // The page opens on an example number, so start from an empty box.
        await LiveFormatterPage.Digits(session.Page).ClearAsync();
        await LiveFormatterPage.Digits(session.Page).PressSequentiallyAsync(digits);

        await Expect(LiveFormatterPage.Output(session.Page)).ToHaveTextAsync(expected);
        session.AssertNoProblems();
    }
}
