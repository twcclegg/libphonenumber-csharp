using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using PhoneNumbers.Demo.Pages;
using Xunit;

namespace PhoneNumbers.Demo.Tests.Pages;

public class GeoTimezonePageTests : BunitContext
{
    public GeoTimezonePageTests()
    {
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider()); // the code sample's copy button
    }

    [Fact]
    public void shows_geographic_description_for_us_mountain_view_number()
    {
        var cut = Render<GeoTimezone>();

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
        var cut = Render<GeoTimezone>();

        var timezoneBadges = cut.FindAll(".badge--accent");
        Assert.NotEmpty(timezoneBadges);
    }

    [Fact]
    public void links_to_parse_and_validate_for_the_same_number()
    {
        var cut = Render<GeoTimezone>();

        cut.Find("#geo-phone").Input("+44 20 7946 0958");

        var link = cut.FindAll("a").Single(a => a.TextContent.Contains("Parse & Validate"));
        Assert.Equal("parse?n=%2B44%2020%207946%200958&r=US", link.GetAttribute("href"));
    }

    [Theory]
    [InlineData("+61 412 345 678", "No geographic data available", "Mobile numbers aren't tied to a place.")]
    [InlineData("+49 1512 3456789", "Germany", "Mobile numbers aren't tied to a place, so only the country is known.")]
    [InlineData("+1 800 356 9377", "No geographic data available", "Toll Free numbers aren't tied to a place.")]
    [InlineData("+1 555 555 5555", "No geographic data available", "This number isn't valid, so it has no location.")]
    public void says_why_a_number_has_no_exact_place(string number, string description, string why)
    {
        var cut = Render<GeoTimezone>();

        cut.Find("#geo-phone").Input(number);

        Assert.Contains(description, DescriptionText(cut));
        Assert.Contains(why, cut.Markup.Replace("&#x27;", "'"));
    }

    [Fact]
    public void gives_no_reason_for_a_number_that_has_a_place()
    {
        var cut = Render<GeoTimezone>();

        Assert.DoesNotContain("tied to a place", cut.Markup);
    }

    [Fact]
    public void code_sample_looks_names_up_in_the_chosen_language()
    {
        var cut = Render<GeoTimezone>();

        cut.Find("#geo-locale").Change("zh");

        var code = cut.Find("pre").TextContent;
        Assert.Contains("GetDescriptionForNumber(number, Locale.SimplifiedChinese)", code);
        Assert.Contains("Parse(\"+1 650 253 0000\", \"US\")", code);
    }

    [Fact]
    public void shows_error_for_unparseable_input()
    {
        var cut = Render<GeoTimezone>();

        cut.Find("#geo-phone").Input("INVALID");

        Assert.NotEmpty(cut.Find("[role='alert']").TextContent.Trim());
    }

    // The page shows one of three things: an error, the results or the prompt to enter a number.
    [Fact]
    public void shows_only_the_results_for_a_valid_number()
    {
        var cut = Render<GeoTimezone>();

        Assert.Contains("Time Zones", cut.Markup);
        Assert.Empty(cut.FindAll("[role='alert']"));
        Assert.DoesNotContain("Enter a phone number above", cut.Markup);
        Assert.DoesNotContain("ParseError", cut.Markup);
    }

    [Fact]
    public void shows_only_the_error_for_unparseable_input()
    {
        var cut = Render<GeoTimezone>();

        cut.Find("#geo-phone").Input("INVALID");

        Assert.DoesNotContain("Time Zones", cut.Markup);
        Assert.DoesNotContain("Enter a phone number above", cut.Markup);
    }

    [Fact]
    public void shows_only_the_prompt_when_input_cleared()
    {
        var cut = Render<GeoTimezone>();

        cut.Find("#geo-phone").Input("");

        Assert.Contains("Enter a phone number above", cut.Markup);
        Assert.Empty(cut.FindAll("[role='alert']"));
        Assert.DoesNotContain("Time Zones", cut.Markup);
    }

    [Fact]
    public void shows_empty_state_when_input_cleared()
    {
        var cut = Render<GeoTimezone>();

        cut.Find("#geo-phone").Input("");

        cut.WaitForState(() => cut.FindAll(".empty-state__message").Any(), TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void clicking_uk_example_shows_london_description()
    {
        var cut = Render<GeoTimezone>();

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
        var cut = Render<GeoTimezone>();

        cut.Find("#geo-phone").Input("+800 1234 5678");

        Assert.Contains("No timezone data available for this number", cut.Markup);
        Assert.DoesNotContain("Etc/Unknown", cut.Markup);
    }

    [Fact]
    public void switching_language_shows_the_description_in_that_language()
    {
        var cut = Render<GeoTimezone>();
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
        var cut = Render<GeoTimezone>();

        var cardTitles = cut.FindAll(".card__title").Select(t => t.TextContent.Trim()).ToList();
        Assert.Contains("Carrier", cardTitles);
    }

    [Fact]
    public void shows_geographic_location_section()
    {
        var cut = Render<GeoTimezone>();

        var cardTitles = cut.FindAll(".card__title").Select(t => t.TextContent.Trim()).ToList();
        Assert.Contains("Geographic Location", cardTitles);
        Assert.Contains("Time Zones", cardTitles);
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
