using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using PhoneNumbers.Demo.Pages;
using Xunit;

namespace PhoneNumbers.Demo.Tests.Pages;

public class ShortNumbersPageTests : BunitContext
{
    public ShortNumbersPageTests()
    {
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider()); // the code sample's copy button
    }

    [Fact]
    public void opens_on_an_answered_emergency_number()
    {
        var cut = Render<ShortNumbers>();

        Assert.Equal("Emergency number in United Kingdom (GB)", Result(cut, "Result"));
        Assert.Equal("Yes", Result(cut, "Is Emergency Number"));
        Assert.Equal("Yes", Result(cut, "Is Valid"));
        Assert.Equal("Toll Free TOLL_FREE", Result(cut, "Expected Cost"));
    }

    [Fact]
    public void link_opens_on_its_number_and_region()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/short?n=911&r=US");

        var cut = Render<ShortNumbers>();

        Assert.Equal("Emergency number in United States (US)", Result(cut, "Result"));
    }

    [Theory]
    [InlineData("Emergency: 911 in US", "Emergency number in United States (US)", "TOLL_FREE")]
    [InlineData("Emergency: 112 in FR", "Emergency number in France (FR)", "TOLL_FREE")]
    [InlineData("Emergency: 000 in AU", "Emergency number in Australia (AU)", "TOLL_FREE")]
    [InlineData("Child helpline: 116 111 in DE", "Short number in Germany (DE)", "TOLL_FREE")]
    [InlineData("Carrier service: 611 in US", "Short number in United States (US)", "TOLL_FREE")]
    [InlineData("Premium: 36665 in FR", "Short number in France (FR)", "PREMIUM_RATE")]
    public void each_example_shows_what_its_label_says(string chip, string verdict, string cost)
    {
        var cut = Render<ShortNumbers>();

        Chip(cut, chip).Click();

        Assert.Equal(verdict, Result(cut, "Result"));
        Assert.EndsWith(cost, Result(cut, "Expected Cost"));
    }

    [Fact]
    public void carrier_service_example_is_carrier_specific()
    {
        var cut = Render<ShortNumbers>();
        Assert.Equal("No", Result(cut, "Carrier-Specific"));

        Chip(cut, "Carrier service: 611 in US").Click();

        Assert.Equal("Yes", Result(cut, "Carrier-Specific"));
    }

    [Fact]
    public void number_that_is_not_short_says_so_and_offers_the_full_number_page()
    {
        var cut = Render<ShortNumbers>();

        Chip(cut, "Not a short number: 999 in US").Click();

        Assert.Equal("Not a short number in United States (US)", Result(cut, "Result"));
        Assert.Equal("No", Result(cut, "Is Valid"));
        Assert.DoesNotContain("Expected Cost", cut.Markup);
        var link = cut.FindAll("a").Single(a => a.TextContent.Contains("Parse & Validate"));
        Assert.Equal("parse?n=999&r=US", link.GetAttribute("href"));
    }

    [Fact]
    public void extra_digits_after_an_emergency_number_still_connect()
    {
        var cut = Render<ShortNumbers>();
        cut.Find("#short-region").Change("US");

        cut.Find("#short-phone").Input("9111");

        Assert.Equal("Connects to emergency services in United States (US)", Result(cut, "Result"));
        Assert.Equal("No", Result(cut, "Is Emergency Number"));
    }

    [Fact]
    public void changing_region_changes_the_answer()
    {
        var cut = Render<ShortNumbers>();
        cut.Find("#short-phone").Input("000");
        Assert.Equal("Not a short number in United Kingdom (GB)", Result(cut, "Result"));

        cut.Find("#short-region").Change("AU");

        Assert.Equal("Emergency number in Australia (AU)", Result(cut, "Result"));
    }

    // Uzbekistan's 003 does not parse as a phone number, but it is still an emergency number.
    [Fact]
    public void emergency_number_that_does_not_parse_still_gets_its_verdict()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("/short?n=003&r=UZ");

        var cut = Render<ShortNumbers>();

        Assert.Equal("Emergency number in Uzbekistan (UZ)", Result(cut, "Result"));
        Assert.Empty(cut.FindAll("[role='alert']"));
        var labels = cut.FindAll(".result-grid__label").Select(l => l.TextContent.Trim());
        Assert.Equal(new[] { "Result", "Is Emergency Number", "Connects to Emergency" }, labels);
        Assert.Equal("Yes", Result(cut, "Is Emergency Number"));
        Assert.Equal("Yes", Result(cut, "Connects to Emergency"));
        Assert.DoesNotContain("try another region", cut.Markup);
    }

    [Theory]
    [InlineData("help", "GB")]
    [InlineData("004", "UZ")] // fails to parse as 003 does, but is no emergency number
    public void shows_error_for_unparseable_input(string number, string region)
    {
        var cut = Render<ShortNumbers>(); // opens on an emergency number, whose verdict must not linger
        cut.Find("#short-region").Change(region);

        cut.Find("#short-phone").Input(number);

        Assert.NotEmpty(cut.Find("[role='alert']").TextContent.Trim());
        Assert.Empty(cut.FindAll(".result-grid__item"));
    }

    [Fact]
    public void shows_empty_state_when_input_cleared()
    {
        var cut = Render<ShortNumbers>();

        cut.Find("#short-phone").Input("");

        Assert.Contains("Enter a short number above", cut.Markup);
        Assert.Empty(cut.FindAll(".result-grid__item"));
        Assert.Empty(cut.FindAll("pre"));
    }

    [Fact]
    public void code_sample_checks_the_visitors_number_in_their_region()
    {
        var cut = Render<ShortNumbers>();

        Chip(cut, "Child helpline: 116 111 in DE").Click();

        Assert.Contains("info.IsEmergencyNumber(\"116 111\", \"DE\")", cut.Find("pre").TextContent);
    }

    [Fact]
    public void header_links_short_number_info_in_the_api_reference()
    {
        var cut = Render<ShortNumbers>();

        var link = cut.Find("a[aria-label='ShortNumberInfo in the API reference']");

        Assert.Equal("http://localhost/docs/api/PhoneNumbers.ShortNumberInfo.html", link.GetAttribute("href"));
    }

    private static AngleSharp.Dom.IElement Chip(IRenderedComponent<ShortNumbers> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text);

    private static string Result(IRenderedComponent<ShortNumbers> cut, string label)
    {
        var item = cut.FindAll(".result-grid__item").Single(i => i.QuerySelector(".result-grid__label")!.TextContent.Trim() == label);
        return item.QuerySelector(".result-grid__value")!.TextContent.Trim();
    }
}
