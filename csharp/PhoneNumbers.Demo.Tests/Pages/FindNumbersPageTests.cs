using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using PhoneNumbers.Demo.Pages;
using Xunit;

namespace PhoneNumbers.Demo.Tests.Pages;

public class FindNumbersPageTests : BunitContext
{
    public FindNumbersPageTests()
    {
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider()); // the code sample's copy button
    }

    [Fact]
    public void opens_with_sample_text_and_its_matches()
    {
        var cut = Render<FindNumbers>();

        Assert.Contains("+1 (650) 253-0000", cut.Find("#find-text").GetAttribute("value"));
        Assert.Contains("Found 6 numbers", cut.Markup);
    }

    [Fact]
    public void each_match_shows_its_international_format()
    {
        var cut = Render<FindNumbers>();

        cut.Find("#find-text").Input("Call (415) 555-2671 today.");

        Assert.Contains("+1 415-555-2671", cut.Find(".match-list__item").TextContent);
    }

    [Fact]
    public void code_sample_searches_the_visitors_text_at_the_chosen_leniency()
    {
        var cut = Render<FindNumbers>();

        cut.Find("#find-text").Input("Ring \"020 7946 0958\"\nnow");
        cut.Find("#find-region").Change("GB");
        cut.Find("#find-leniency").Change("VALID");

        var code = cut.Find("pre").TextContent;
        Assert.Contains("var text = \"Ring \\\"020 7946 0958\\\"\\nnow\";", code);
        Assert.Contains("util.FindNumbers(text, \"GB\", PhoneNumberUtil.Leniency.VALID, long.MaxValue)", code);
    }

    [Fact]
    public void shows_empty_state_when_text_has_no_phone_numbers()
    {
        var cut = Render<FindNumbers>();

        cut.Find("#find-text").Input("Hello world, no numbers here.");

        cut.Find(".empty-state__message");
        Assert.Empty(cut.FindAll(".match-list__item"));
    }

    [Fact]
    public void number_like_text_that_does_not_parse_shows_the_empty_state_not_an_error()
    {
        var cut = Render<FindNumbers>();

        cut.Find("#find-text").Input("Dial +999 12 or ++44 20 now.");

        Assert.Empty(cut.FindAll("[role='alert']"));
        cut.Find(".empty-state__message");
    }

    [Fact]
    public void finds_international_number_in_text()
    {
        var cut = Render<FindNumbers>();

        cut.Find("#find-text").Input("Call us at +1 650 253 0000 for support.");

        var items = cut.FindAll(".match-list__item");
        Assert.NotEmpty(items);
    }

    [Fact]
    public void shows_raw_matched_string_for_each_found_number()
    {
        var cut = Render<FindNumbers>();

        cut.Find("#find-text").Input("Call +1 650 253 0000 today.");

        var raw = cut.Find(".match-list__raw");
        Assert.NotEmpty(raw.TextContent.Trim());
    }

    [Fact]
    public void shows_correct_count_heading_for_single_match()
    {
        var cut = Render<FindNumbers>();

        cut.Find("#find-text").Input("Call +1 650 253 0000.");

        var titles = cut.FindAll(".card__title").Select(t => t.TextContent.Trim()).ToList();
        Assert.Contains(titles, t => t.Contains("1 number"));
    }

    [Fact]
    public void shows_plural_count_for_multiple_matches()
    {
        var cut = Render<FindNumbers>();

        cut.Find("#find-text").Input("Call +1 650 253 0000 or +44 20 7946 0958.");

        var titles = cut.FindAll(".card__title").Select(t => t.TextContent.Trim()).ToList();
        Assert.Contains(titles, t => t.Contains("numbers"));
    }

    [Fact]
    public void shows_valid_badge_for_valid_found_number()
    {
        var cut = Render<FindNumbers>();

        cut.Find("#find-text").Input("Call +1 650 253 0000.");

        cut.Find(".badge--success");
    }

    [Fact]
    public void shows_position_metadata_for_each_match()
    {
        var cut = Render<FindNumbers>();

        cut.Find("#find-text").Input("Call +1 650 253 0000 today.");

        var meta = cut.Find(".match-list__meta");
        Assert.Contains("Position", meta.TextContent);
    }

    [Fact]
    public void sample_text_can_be_brought_back_after_a_clear()
    {
        var cut = Render<FindNumbers>();
        Button(cut, "Clear").Click();

        Button(cut, "Use sample text").Click();

        Assert.NotEmpty(cut.Find("#find-text").GetAttribute("value")!);
        Assert.NotEmpty(cut.FindAll(".match-list__item"));
    }

    [Fact]
    public void clear_button_removes_text_and_results()
    {
        var cut = Render<FindNumbers>();

        Button(cut, "Clear").Click();

        Assert.Equal("", cut.Find("#find-text").GetAttribute("value"));
        Assert.Empty(cut.FindAll(".match-list__item"));
        Assert.Empty(cut.FindAll(".empty-state__message"));
    }

    private static AngleSharp.Dom.IElement Button(IRenderedComponent<FindNumbers> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text);

    [Fact]
    public void header_links_find_numbers_in_the_api_reference()
    {
        var cut = Render<FindNumbers>();

        var link = cut.Find("a[aria-label='PhoneNumberUtil.FindNumbers in the API reference']");

        Assert.Equal(
            "http://localhost/docs/api/PhoneNumbers.PhoneNumberUtil.html#PhoneNumbers_PhoneNumberUtil_FindNumbers_System_String_System_String_PhoneNumbers_PhoneNumberUtil_Leniency_System_Int64_",
            link.GetAttribute("href"));
    }
}
