using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using PhoneNumbers.Demo.Pages;
using Xunit;

namespace PhoneNumbers.Demo.Tests.Pages;

public class FormattingPageTests : BunitContext
{
    public FormattingPageTests()
    {
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider()); // the code sample's copy button
    }

    [Fact]
    public void shows_all_four_standard_formats_on_init()
    {
        var cut = Render<Formatting>();

        var formatNames = cut.FindAll(".format-list__name").Select(n => n.TextContent.Trim()).ToList();
        Assert.Contains("E.164", formatNames);
        Assert.Contains("International", formatNames);
        Assert.Contains("National", formatNames);
        Assert.Contains("RFC 3966", formatNames);
    }

    [Fact]
    public void shows_e164_format_value_for_prepopulated_us_number()
    {
        var cut = Render<Formatting>();

        var items = cut.FindAll(".format-list__item");
        var e164Item = items.FirstOrDefault(i => i.QuerySelector(".format-list__name")?.TextContent.Trim() == "E.164");
        Assert.NotNull(e164Item);
        Assert.Contains("+16502530000", e164Item.QuerySelector(".format-list__value")?.TextContent ?? "");
    }

    [Fact]
    public void shows_contextual_formats_section()
    {
        var cut = Render<Formatting>();

        var cardTitles = cut.FindAll(".card__title").Select(t => t.TextContent.Trim()).ToList();
        Assert.Contains("Contextual Formats", cardTitles);
    }

    [Fact]
    public void changing_calling_from_reformats_for_that_region()
    {
        var cut = Render<Formatting>();

        cut.Find("#format-calling-from").Change("DE");

        Assert.Contains("Formatted for dialing from Germany (DE)", cut.Markup);
        var outOfCountry = cut.FindAll(".format-list__item")
            .First(i => i.QuerySelector(".format-list__name")?.TextContent.Trim() == "Out-of-Country");
        Assert.StartsWith("00 1", outOfCountry.QuerySelector(".format-list__value")!.TextContent.Trim());
    }

    [Fact]
    public void shows_out_of_country_and_mobile_dialing_formats()
    {
        var cut = Render<Formatting>();

        var formatNames = cut.FindAll(".format-list__name").Select(n => n.TextContent.Trim()).ToList();
        Assert.Contains("Out-of-Country", formatNames);
        Assert.Contains("Mobile Dialing", formatNames);
    }

    [Theory]
    [InlineData("911", "GB", "Not diallable from United Kingdom (GB)")]
    [InlineData("+55 11 96123 4567", "BR", "Needs a carrier code to dial within Brazil (BR)")]
    public void says_why_when_there_is_no_mobile_dialing_format(string number, string callingFrom, string why)
    {
        var cut = Render<Formatting>();

        cut.Find("#format-phone").Input(number);
        cut.Find("#format-calling-from").Change(callingFrom);

        Assert.Equal(why, Value(cut, "Mobile Dialing"));
        Assert.Equal(why, Value(cut, "Mobile (No Format)"));
    }

    // The library has no mobile dialing format for these, but the calls do connect.
    [Theory]
    [InlineData("911", "CA", "No mobile dialing format from Canada (CA)")]
    [InlineData("112", "KZ", "No mobile dialing format from Kazakhstan (KZ)")]
    [InlineData("999", "GG", "No mobile dialing format from Guernsey (GG)")]
    public void does_not_call_a_local_emergency_number_undiallable(string number, string region, string why)
    {
        var cut = Render<Formatting>();

        cut.Find("#format-phone").Input(number);
        cut.Find("#format-region").Change(region);
        cut.Find("#format-calling-from").Change(region);

        Assert.Equal(why, Value(cut, "Mobile Dialing"));
        Assert.Equal(why, Value(cut, "Mobile (No Format)"));
        Assert.DoesNotContain("Not diallable", cut.Markup);
    }

    [Theory]
    [InlineData("000", "AU", "+61000", "+61 000", "tel:+61-000")]
    [InlineData("+44 000", "GB", "+44000", "+44 000", "tel:+44-000")]
    public void number_that_is_all_zeros_is_formatted_not_echoed(
        string number, string region, string e164, string international, string rfc3966)
    {
        var cut = Render<Formatting>();

        cut.Find("#format-phone").Input(number);
        cut.Find("#format-region").Change(region);

        Assert.Equal(e164, Value(cut, "E.164"));
        Assert.Equal(international, Value(cut, "International"));
        Assert.Equal(rfc3966, Value(cut, "RFC 3966"));
        Assert.Equal(number, Value(cut, "Original Format"));
    }

    [Theory]
    [InlineData("6502530000", "(650) 253-0000")]
    [InlineData("+16502530000", "+1 650-253-0000")]
    [InlineData("1-800-FLOWERS", "1-800-FLOWERS")]
    public void original_format_follows_how_the_number_was_written(string number, string expected)
    {
        var cut = Render<Formatting>();

        cut.Find("#format-phone").Input(number);

        Assert.Equal(expected, Value(cut, "Original Format"));
    }

    [Fact]
    public void code_sample_carries_the_number_and_both_regions()
    {
        var cut = Render<Formatting>();

        cut.Find("#format-calling-from").Change("DE");

        var code = cut.Find("pre").TextContent;
        Assert.Contains("var number = util.Parse(\"+1 650 253 0000\", \"US\");", code);
        Assert.Contains("FormatOutOfCountryCallingNumber(number, \"DE\")", code);
        Assert.Contains("var typed = util.ParseAndKeepRawInput(\"+1 650 253 0000\", \"US\");", code);
        Assert.Contains("FormatInOriginalFormat(typed, \"DE\")", code);
    }

    private static string Value(IRenderedComponent<Formatting> cut, string name) =>
        cut.FindAll(".format-list__item").Single(i => i.QuerySelector(".format-list__name")!.TextContent.Trim() == name)
            .QuerySelector(".format-list__value")!.TextContent.Trim();

    [Fact]
    public void shows_error_for_unparseable_input()
    {
        var cut = Render<Formatting>();

        cut.Find("#format-phone").Input("INVALID");

        cut.Find("[role='alert']");
    }

    [Fact]
    public void shows_empty_state_when_input_cleared()
    {
        var cut = Render<Formatting>();

        cut.Find("#format-phone").Input("");

        cut.Find(".empty-state__message");
        Assert.Empty(cut.FindAll(".format-list__item"));
    }

    [Fact]
    public void shows_national_significant_number_in_other_properties()
    {
        var cut = Render<Formatting>();

        var formatNames = cut.FindAll(".format-list__name").Select(n => n.TextContent.Trim()).ToList();
        Assert.Contains("National Significant", formatNames);
        Assert.Contains("Can Dial Intl.", formatNames);
    }

    [Fact]
    public void changing_phone_number_updates_all_formats()
    {
        var cut = Render<Formatting>();

        cut.Find("#format-phone").Input("+44 20 7946 0958");

        var items = cut.FindAll(".format-list__item");
        var e164Item = items.FirstOrDefault(i => i.QuerySelector(".format-list__name")?.TextContent.Trim() == "E.164");
        Assert.NotNull(e164Item);
        Assert.Contains("+442079460958", e164Item.QuerySelector(".format-list__value")?.TextContent ?? "");
    }

    [Fact]
    public void header_links_format_in_the_api_reference()
    {
        var cut = Render<Formatting>();

        var link = cut.Find("a[aria-label='PhoneNumberUtil.Format in the API reference']");

        Assert.Equal(
            "http://localhost/docs/api/PhoneNumbers.PhoneNumberUtil.html#PhoneNumbers_PhoneNumberUtil_Format_PhoneNumbers_PhoneNumber_PhoneNumbers_PhoneNumberFormat_",
            link.GetAttribute("href"));
    }
}
