using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using PhoneNumbers.Demo.Pages;
using Xunit;

namespace PhoneNumbers.Demo.Tests.Pages;

public class LiveFormatterPageTests : BunitContext
{
    public LiveFormatterPageTests()
    {
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider()); // the code sample's copy button
    }

    [Fact]
    public void opens_with_a_us_example_already_formatted()
    {
        var cut = Render<LiveFormatter>();

        Assert.Equal("6502530000", cut.Find("#live-input").GetAttribute("value"));
        Assert.Contains("(650) 253-0000", cut.Find("#live-output").TextContent);
        Assert.Equal(10, cut.FindAll("#live-steps .format-list__item").Count);
    }

    [Fact]
    public void link_to_another_region_opens_with_an_example_from_that_region()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/live?r=GB");
        var util = PhoneNumberUtil.GetInstance();
        var national = util.Format(util.GetExampleNumber("GB"), PhoneNumberFormat.NATIONAL);

        var cut = Render<LiveFormatter>();

        Assert.Equal(national.Replace(" ", ""), cut.Find("#live-input").GetAttribute("value"));
    }

    [Fact]
    public void code_sample_feeds_the_typed_digits_to_the_chosen_regions_formatter()
    {
        var cut = Render<LiveFormatter>();

        cut.Find("#live-input").Input("0412");
        cut.Find("#live-region").Change("AU");

        var code = cut.Find("pre").TextContent;
        Assert.Contains("GetAsYouTypeFormatter(\"AU\")", code);
        Assert.Contains("foreach (var digit in \"0412\")", code);
    }

    [Fact]
    public void shows_placeholder_when_no_digits_entered()
    {
        var cut = Render<LiveFormatter>();

        cut.Find("#live-input").Input("");

        var placeholder = cut.Find(".live-formatter__placeholder");
        Assert.Equal("Formatted output will appear here", placeholder.TextContent.Trim());
    }

    [Fact]
    public void output_has_no_active_modifier_when_empty()
    {
        var cut = Render<LiveFormatter>();

        cut.Find("#live-input").Input("");

        var output = cut.Find(".live-formatter__output");
        Assert.False(output.ClassList.Contains("live-formatter__output--active"));
    }

    [Fact]
    public void output_gains_active_modifier_after_typing_digits()
    {
        var cut = Render<LiveFormatter>();

        cut.Find("#live-input").Input("1650");

        var output = cut.Find(".live-formatter__output--active");
        Assert.NotEmpty(output.TextContent.Trim());
    }

    [Fact]
    public void shows_step_by_step_formatting_after_input()
    {
        var cut = Render<LiveFormatter>();

        cut.Find("#live-input").Input("1650");

        var steps = cut.FindAll("#live-steps .format-list__item");
        Assert.Equal(4, steps.Count);
    }

    [Fact]
    public void each_step_shows_the_character_that_was_input()
    {
        var cut = Render<LiveFormatter>();

        cut.Find("#live-input").Input("123");

        var stepNames = cut.FindAll(".format-list__name").Select(n => n.TextContent.Trim()).ToList();
        Assert.Contains(stepNames, n => n.Contains("'1'"));
        Assert.Contains(stepNames, n => n.Contains("'2'"));
        Assert.Contains(stepNames, n => n.Contains("'3'"));
    }

    [Fact]
    public void strips_non_digit_non_plus_characters_from_input()
    {
        var cut = Render<LiveFormatter>();

        // Input contains letters and spaces which should be stripped
        cut.Find("#live-input").Input("abc 123 def");

        // Only 3 digit steps should appear (letters and spaces stripped)
        var steps = cut.FindAll("#live-steps .format-list__item");
        Assert.Equal(3, steps.Count);
    }

    [Fact]
    public void clearing_input_removes_steps_and_shows_placeholder()
    {
        var cut = Render<LiveFormatter>();

        cut.Find("#live-input").Input("1650");
        cut.Find("#live-input").Input("");

        cut.Find(".live-formatter__placeholder");
        Assert.Empty(cut.FindAll(".format-list__item"));
    }

    [Fact]
    public void shows_region_selector()
    {
        var cut = Render<LiveFormatter>();

        var select = cut.Find("#live-region");
        Assert.NotNull(select);
    }

    [Fact]
    public void caret_tracking_prompts_to_start_typing_when_empty()
    {
        var cut = Render<LiveFormatter>();

        cut.Find("#live-input").Input("");

        Assert.Contains("Start typing to watch the remembered caret position",
            cut.Markup);
    }

    [Fact]
    public void caret_tracking_reports_a_remembered_position_after_typing()
    {
        var cut = Render<LiveFormatter>();

        cut.Find("#live-input").Input("1650");

        // The badge reads "index N of M", reported once the formatter has a position to remember.
        var badge = cut.Find(".result-grid .badge--accent").TextContent.Trim();
        Assert.Matches(@"^index \d+ of \d+$", badge);
    }

    [Fact]
    public void formatted_output_is_split_around_a_caret_marker()
    {
        var cut = Render<LiveFormatter>();

        cut.Find("#live-input").Input("1650");

        var output = cut.Find(".live-formatter__output--active");
        Assert.NotNull(output.QuerySelector(".live-formatter__caret"));
        Assert.Equal(2, output.QuerySelectorAll(".live-formatter__text").Length);
    }

    [Fact]
    public void remembered_caret_position_never_exceeds_the_formatted_length()
    {
        var cut = Render<LiveFormatter>();

        cut.Find("#live-input").Input("6502530000");

        var badge = cut.Find(".result-grid .badge--accent").TextContent.Trim();
        var parts = badge.Replace("index ", "").Split(" of ");
        var caret = int.Parse(parts[0]);
        var length = int.Parse(parts[1]);
        Assert.True(caret <= length, $"caret {caret} should not exceed length {length}");
    }

    [Fact]
    public void links_to_parse_validate_for_full_analysis()
    {
        var cut = Render<LiveFormatter>();

        var link = cut.FindAll("a").Single(a => a.TextContent.Trim() == "Parse & Validate");
        Assert.Equal("parse", link.GetAttribute("href"));
    }

    [Fact]
    public void example_chip_populates_input_and_formats_it()
    {
        var cut = Render<LiveFormatter>();

        cut.FindAll("button.btn--chip").First(b => b.TextContent.Contains("US number")).Click();

        var input = cut.Find("#live-input");
        Assert.Equal("6502530000", input.GetAttribute("value"));

        // The live formatter output should be populated (active) after the chip fills the input.
        var output = cut.Find(".live-formatter__output--active");
        Assert.NotEmpty(output.TextContent.Trim());
    }

    [Fact]
    public void header_links_as_you_type_formatter_in_the_api_reference()
    {
        var cut = Render<LiveFormatter>();

        var link = cut.Find("a[aria-label='AsYouTypeFormatter in the API reference']");

        Assert.Equal(
            "http://localhost/docs/api/PhoneNumbers.AsYouTypeFormatter.html",
            link.GetAttribute("href"));
    }
}
