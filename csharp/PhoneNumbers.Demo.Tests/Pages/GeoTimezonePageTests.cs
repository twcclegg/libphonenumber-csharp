using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Microsoft.JSInterop;
using PhoneNumbers.Demo.Pages;
using Xunit;

namespace PhoneNumbers.Demo.Tests.Pages;

public class GeoTimezonePageTests : BunitContext
{
    public GeoTimezonePageTests()
    {
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider()); // the code sample's copy button
        JSInterop.SetupVoid("phoneDemo.afterPaint", _ => true).SetVoidResult();
    }

    // Replaces the instant "the browser has painted" answer above with one the test gives itself,
    // through SetVoidResult() on the result.
    private JSRuntimeInvocationHandler HoldPaint() => JSInterop.SetupVoid("phoneDemo.afterPaint", _ => true);

    // The page loads its data once the browser has painted the loading message, so wait for the
    // message to clear before asserting on results.
    private static IRenderedComponent<GeoTimezone> RenderAndWaitForLoad(BunitContext ctx)
    {
        var cut = ctx.Render<GeoTimezone>();
        cut.WaitForState(() => !cut.Markup.Contains("Loading geocoding data"), TimeSpan.FromSeconds(15));
        return cut;
    }

    [Fact]
    public void shows_geographic_description_for_us_mountain_view_number()
    {
        var cut = RenderAndWaitForLoad(this);

        var labels = cut.FindAll(".result-grid__label").Select(l => l.TextContent.Trim()).ToList();
        Assert.Contains("Description", labels);

        var descriptionItem = cut.FindAll(".result-grid__item")
            .FirstOrDefault(i => i.QuerySelector(".result-grid__label")?.TextContent.Trim() == "Description");
        Assert.NotNull(descriptionItem);
        var descText = descriptionItem.QuerySelector(".result-grid__value")?.TextContent.Trim() ?? "";
        Assert.NotEmpty(descText);
    }

    [Fact]
    public void shows_timezone_badges_for_us_number()
    {
        var cut = RenderAndWaitForLoad(this);

        var timezoneBadges = cut.FindAll(".badge--accent");
        Assert.NotEmpty(timezoneBadges);
    }

    [Fact]
    public void links_to_parse_and_validate_for_the_same_number()
    {
        var cut = RenderAndWaitForLoad(this);

        cut.Find("#geo-phone").Input("+44 20 7946 0958");

        var link = cut.FindAll("a").Single(a => a.TextContent.Contains("Parse & Validate"));
        Assert.Equal("parse?n=%2B44%2020%207946%200958&r=US", link.GetAttribute("href"));
    }

    [Theory]
    [InlineData("+61 412 345 678", "No geographic data available", "Mobile numbers aren't tied to a place.")]
    [InlineData("+49 1512 3456789", "Germany", "Mobile numbers aren't tied to a place, so only the country is known.")]
    [InlineData("+1 800 356 9377", "No geographic data available", "Toll Free numbers aren't tied to a place.")]
    [InlineData("+1 555 555 5555", "No geographic data available", "This number isn't valid, so it has no location.")]
    [InlineData("+98 12345678901234567", "No geographic data available", "This number isn't valid, so it has no location.")]
    public void says_why_a_number_has_no_exact_place(string number, string description, string why)
    {
        var cut = RenderAndWaitForLoad(this);

        cut.Find("#geo-phone").Input(number);

        Assert.Contains(description, DescriptionText(cut));
        Assert.Contains(why, cut.Markup.Replace("&#x27;", "'"));
    }

    [Fact]
    public void gives_no_reason_for_a_number_that_has_a_place()
    {
        var cut = RenderAndWaitForLoad(this);

        Assert.DoesNotContain("tied to a place", cut.Markup);
    }

    [Fact]
    public void code_sample_looks_names_up_in_the_chosen_language()
    {
        var cut = RenderAndWaitForLoad(this);

        cut.Find("#geo-locale").Change("zh");

        var code = cut.Find("pre").TextContent;
        Assert.Contains("GetDescriptionForNumber(number, Locale.SimplifiedChinese)", code);
        Assert.Contains("Parse(\"+1 650 253 0000\", \"US\")", code);
    }

    [Fact]
    public void shows_error_for_unparseable_input()
    {
        var cut = RenderAndWaitForLoad(this);

        cut.Find("#geo-phone").Input("INVALID");

        cut.Find("[role='alert']");
    }

    [Fact]
    public void shows_empty_state_when_input_cleared()
    {
        var cut = RenderAndWaitForLoad(this);

        cut.Find("#geo-phone").Input("");

        cut.WaitForState(() => cut.FindAll(".empty-state__message").Any(), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void clicking_uk_example_shows_london_description()
    {
        var cut = RenderAndWaitForLoad(this);

        var ukButton = cut.FindAll("button").FirstOrDefault(b => b.TextContent.Contains("UK"));
        Assert.NotNull(ukButton);
        ukButton.Click();

        var descriptionItem = cut.FindAll(".result-grid__item")
            .FirstOrDefault(i => i.QuerySelector(".result-grid__label")?.TextContent.Trim() == "Description");
        Assert.NotNull(descriptionItem);
        var descText = descriptionItem.QuerySelector(".result-grid__value")?.TextContent.Trim() ?? "";
        Assert.NotEmpty(descText);
    }

    [Fact]
    public void number_with_no_timezone_data_says_so_instead_of_showing_etc_unknown()
    {
        var cut = RenderAndWaitForLoad(this);

        cut.Find("#geo-phone").Input("+800 1234 5678");

        Assert.Contains("No timezone data available for this number", cut.Markup);
        Assert.DoesNotContain("Etc/Unknown", cut.Markup);
    }

    [Fact]
    public void switching_language_shows_the_description_in_that_language()
    {
        var cut = RenderAndWaitForLoad(this);
        cut.Find("#geo-phone").Input("+82 2 2100 2114");
        Assert.Contains("Seoul", DescriptionText(cut));

        cut.Find("#geo-locale").Change("ko");

        Assert.Contains("서울", DescriptionText(cut));
        Assert.Equal("ko", cut.Find("#geo-locale option[selected]").GetAttribute("value"));
    }

    private static string DescriptionText(IRenderedComponent<GeoTimezone> cut) =>
        cut.FindAll(".result-grid__item")
            .First(i => i.QuerySelector(".result-grid__label")?.TextContent.Trim() == "Description")
            .QuerySelector(".result-grid__value")!.TextContent;

    [Fact]
    public void shows_carrier_section()
    {
        var cut = RenderAndWaitForLoad(this);

        var cardTitles = cut.FindAll(".card__title").Select(t => t.TextContent.Trim()).ToList();
        Assert.Contains("Carrier", cardTitles);
    }

    [Fact]
    public void shows_geographic_location_section()
    {
        var cut = RenderAndWaitForLoad(this);

        var cardTitles = cut.FindAll(".card__title").Select(t => t.TextContent.Trim()).ToList();
        Assert.Contains("Geographic Location", cardTitles);
        Assert.Contains("Time Zones", cardTitles);
    }

    [Fact]
    public void shows_loading_message_until_the_browser_has_painted_it()
    {
        var paint = HoldPaint();
        var cut = Render<GeoTimezone>();

        Assert.Contains("Loading geocoding data", cut.Markup);
        Assert.DoesNotContain("Geographic Location", cut.Markup);
        Assert.Equal("+1 650 253 0000", cut.Find("#geo-phone").GetAttribute("value"));

        paint.SetVoidResult();

        cut.WaitForAssertion(() => Assert.Contains("Mountain View", DescriptionText(cut)));
        Assert.DoesNotContain("Loading geocoding data", cut.Markup);
    }

    [Fact]
    public void number_in_a_country_not_loaded_yet_shows_loading_message_then_results()
    {
        var cut = RenderAndWaitForLoad(this);
        var paint = HoldPaint();

        cut.Find("#geo-phone").Input("+44 20 7946 0958");

        Assert.Contains("Loading geocoding data", cut.Markup);
        Assert.DoesNotContain("Geographic Location", cut.Markup);

        paint.SetVoidResult();

        cut.WaitForAssertion(() => Assert.Contains("London", DescriptionText(cut)));
    }

    [Fact]
    public void language_not_loaded_yet_shows_loading_message_then_results()
    {
        var cut = RenderAndWaitForLoad(this);
        cut.Find("#geo-phone").Input("+82 2 2100 2114");
        var paint = HoldPaint();

        cut.Find("#geo-locale").Change("ko");

        Assert.Contains("Loading geocoding data", cut.Markup);

        paint.SetVoidResult();

        cut.WaitForAssertion(() => Assert.Contains("서울", DescriptionText(cut)));
    }

    [Fact]
    public void typing_on_in_a_loaded_country_shows_results_without_the_loading_message()
    {
        var cut = RenderAndWaitForLoad(this);
        cut.Find("#geo-phone").Input("+44 20");
        HoldPaint();

        cut.Find("#geo-phone").Input("+44 20 7946 0958");

        Assert.Contains("London", DescriptionText(cut));
    }

    [Fact]
    public void finished_load_does_not_replace_the_results_of_a_newer_number()
    {
        var cut = RenderAndWaitForLoad(this);
        var paint = HoldPaint();
        cut.Find("#geo-phone").Input("+44 20 7946 0958");
        cut.Find("#geo-phone").Input("+1 650 253 0000");

        paint.SetVoidResult();
        cut.Render(); // queued behind the finished load, so it has had its chance to interfere

        Assert.Contains("Mountain View", DescriptionText(cut));
    }

    [Fact]
    public void number_typed_during_a_load_is_the_one_shown()
    {
        var cut = RenderAndWaitForLoad(this);
        var paint = HoldPaint();
        cut.Find("#geo-phone").Input("+44 20 7946 0958");
        cut.Find("#geo-phone").Input("+49 30 123456");

        paint.SetVoidResult();

        cut.WaitForAssertion(() => Assert.Contains("Berlin", DescriptionText(cut)));
    }

    [Fact]
    public void number_that_cannot_be_parsed_shows_the_error_without_loading_anything()
    {
        HoldPaint();
        Services.GetRequiredService<NavigationManager>().NavigateTo("/geo?n=INVALID&r=US");

        var cut = Render<GeoTimezone>();

        cut.Find("[role='alert']");
        Assert.DoesNotContain("Loading geocoding data", cut.Markup);
    }

    [Fact]
    public void results_still_appear_when_the_browser_cannot_report_a_paint()
    {
        HoldPaint().SetException(new JSException("phoneDemo.afterPaint is not a function"));

        var cut = Render<GeoTimezone>();

        cut.WaitForAssertion(() => Assert.Contains("Mountain View", DescriptionText(cut)));
    }

    [Fact]
    public void header_links_offline_geocoder_in_the_api_reference()
    {
        var cut = Render<GeoTimezone>();

        var link = cut.Find("a[aria-label='PhoneNumberOfflineGeocoder in the API reference']");

        Assert.Equal(
            "http://localhost/docs/api/PhoneNumbers.PhoneNumberOfflineGeocoder.html",
            link.GetAttribute("href"));
    }
}
