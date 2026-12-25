using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using PhoneNumbers.Demo.Pages;
using Xunit;

namespace PhoneNumbers.Demo.Tests.Pages;

public class ParseValidatePageTests : BunitContext
{
    public ParseValidatePageTests()
    {
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider()); // the code sample's copy button
    }

    [Fact]
    public void lower_case_region_in_link_parses_and_selects_that_region()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/parse?n=020%207946%200958&r=gb");

        var cut = Render<ParseValidate>();

        Assert.Empty(cut.FindAll("[role='alert']"));
        Assert.Equal("GB", cut.Find("#parse-region option[selected]").GetAttribute("value"));
    }

    [Fact]
    public void lower_case_region_in_link_is_upper_cased_in_the_address_bar()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/parse?n=020%207946%200958&r=gb");

        Render<ParseValidate>();

        Assert.EndsWith("&r=GB", nav.Uri);
    }

    [Fact]
    public void unknown_region_in_link_falls_back_to_the_default_region()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/parse?n=020%207946%200958&r=XX");

        var cut = Render<ParseValidate>();

        Assert.Empty(cut.FindAll("[role='alert']"));
        Assert.Equal("GB", cut.Find("#parse-region option[selected]").GetAttribute("value"));
    }

    [Fact]
    public void shows_valid_badge_for_default_uk_number()
    {
        var cut = Render<ParseValidate>();

        var badge = cut.Find(".badge--success");
        Assert.Equal("Valid", badge.TextContent.Trim());
    }

    [Fact]
    public void shows_parsed_properties_for_valid_number()
    {
        var cut = Render<ParseValidate>();

        var rows = cut.FindAll(".data-table__row");
        Assert.NotEmpty(rows);

        var keys = rows.Select(r => r.QuerySelector(".data-table__key")?.TextContent.Trim()).ToList();
        Assert.Contains("Country Code", keys);
        Assert.Contains("National Number", keys);
        Assert.Contains("Region", keys);
    }

    [Fact]
    public void shows_region_info_section_for_valid_number()
    {
        var cut = Render<ParseValidate>();

        var cardTitles = cut.FindAll(".card__title").Select(t => t.TextContent.Trim()).ToList();
        Assert.Contains(cardTitles, t => t.StartsWith("Region Info:"));
    }

    [Fact]
    public void shows_error_message_for_unparseable_input()
    {
        var cut = Render<ParseValidate>();

        cut.Find("#parse-phone").Input("NOT_A_NUMBER");

        var alert = cut.Find("[role='alert']");
        Assert.NotEmpty(alert.TextContent.Trim());
    }

    [Fact]
    public void shows_empty_state_when_input_is_blank()
    {
        var cut = Render<ParseValidate>();

        cut.Find("#parse-phone").Input("");

        cut.Find(".empty-state__message");
        Assert.Empty(cut.FindAll(".data-table__row"));
    }

    [Fact]
    public void shows_invalid_badge_for_invalid_number()
    {
        var cut = Render<ParseValidate>();

        cut.Find("#parse-phone").Input("+1 555");

        var badge = cut.Find(".badge--error");
        Assert.Equal("Invalid", badge.TextContent.Trim());
    }

    [Fact]
    public void shows_number_type_in_info_badge()
    {
        var cut = Render<ParseValidate>();

        var infoBadge = cut.Find(".badge--info");
        Assert.NotEmpty(infoBadge.TextContent.Trim());
    }

    [Fact]
    public void region_is_shown_by_name_with_its_code()
    {
        var cut = Render<ParseValidate>();

        Assert.Equal("United Kingdom (GB)", Property(cut, "Region"));
    }

    // Each chip shows what its label says.
    [Theory]
    [InlineData("Landline", "Valid", "Right length IS_POSSIBLE", "Fixed Line")]
    [InlineData("Mobile", "Valid", "Right length IS_POSSIBLE", "Mobile")]
    [InlineData("National format", "Valid", "Right length IS_POSSIBLE", "Fixed Line")]
    [InlineData("Vanity", "Valid", "Right length IS_POSSIBLE", "Toll Free")]
    [InlineData("With extension", "Valid", "Right length IS_POSSIBLE", "Fixed/Mobile")]
    [InlineData("Too short", "Invalid", "Too short TOO_SHORT", "Unknown")]
    [InlineData("Possible, not valid", "Invalid", "Right length IS_POSSIBLE", "Unknown")]
    public void each_example_shows_what_its_label_says(string chip, string valid, string reason, string type)
    {
        var cut = Render<ParseValidate>();

        cut.FindAll("button").Single(b => b.TextContent.Trim() == chip).Click();

        Assert.Equal(valid, Result(cut, "Is Valid"));
        Assert.Equal(reason, Result(cut, "Possible Reason"));
        Assert.Equal(type, Result(cut, "Number Type"));
    }

    [Fact]
    public void number_with_no_region_shows_unknown()
    {
        var cut = Render<ParseValidate>();

        cut.Find("#parse-phone").Input("+1 650 253");

        Assert.Equal("Unknown", Property(cut, "Region"));
    }

    [Fact]
    public void extension_example_shows_the_extension()
    {
        var cut = Render<ParseValidate>();

        cut.FindAll("button").Single(b => b.TextContent.Trim() == "With extension").Click();

        Assert.Equal("123", Property(cut, "Extension"));
    }

    [Fact]
    public void code_sample_parses_what_the_visitor_typed()
    {
        var cut = Render<ParseValidate>();

        cut.Find("#parse-phone").Input("1-800-FLOWERS");
        cut.Find("#parse-region").Change("US");

        Assert.Contains("util.Parse(\"1-800-FLOWERS\", \"US\")", cut.Find("pre").TextContent);
    }

    [Fact]
    public void code_sample_is_hidden_when_there_is_nothing_to_parse()
    {
        var cut = Render<ParseValidate>();

        cut.Find("#parse-phone").Input("  ");

        Assert.Empty(cut.FindAll("pre"));
    }

    private static string Property(IRenderedComponent<ParseValidate> cut, string key) =>
        cut.FindAll(".data-table__row").First(r => r.QuerySelector(".data-table__key")!.TextContent.Trim() == key)
            .QuerySelector(".data-table__value")!.TextContent.Trim();

    private static string Result(IRenderedComponent<ParseValidate> cut, string label) =>
        cut.FindAll(".result-grid__item").Single(i => i.QuerySelector(".result-grid__label")!.TextContent.Trim() == label)
            .QuerySelector(".result-grid__value")!.TextContent.Trim();

    [Fact]
    public void shows_validation_section_with_is_valid_and_is_possible()
    {
        var cut = Render<ParseValidate>();

        var labels = cut.FindAll(".result-grid__label").Select(l => l.TextContent.Trim()).ToList();
        Assert.Contains("Is Valid", labels);
        Assert.Contains("Is Possible", labels);
    }

    [Fact]
    public void header_links_parse_in_the_api_reference()
    {
        var cut = Render<ParseValidate>();

        var link = cut.Find("a[aria-label='PhoneNumberUtil.Parse in the API reference']");

        Assert.Equal(
            "http://localhost/docs/api/PhoneNumbers.PhoneNumberUtil.html#PhoneNumbers_PhoneNumberUtil_Parse_System_String_System_String_",
            link.GetAttribute("href"));
    }
}
