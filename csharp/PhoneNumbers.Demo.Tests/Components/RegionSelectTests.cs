using Bunit;
using PhoneNumbers.Demo.Components;
using Xunit;

namespace PhoneNumbers.Demo.Tests.Components;

public class RegionSelectTests : BunitContext
{
    [Fact]
    public void lists_every_supported_region_by_country_name_with_its_codes()
    {
        var cut = Render<RegionSelect>(p => p.Add(s => s.Value, "US"));

        var options = cut.FindAll("option").Select(o => o.TextContent).ToList();

        Assert.Equal(PhoneNumberUtil.GetInstance().GetSupportedRegions().Count, options.Count);
        Assert.Contains("United Kingdom (GB) +44", options);
        Assert.All(new[] { "Åland Islands (AX) +358", "Germany (DE) +49", "Türkiye (TR) +90" }, o => Assert.Contains(o, options));
        // By name, not code (DE, ES, GB, US), with an accented initial among its plain letter.
        var picked = options.Where(o => o.StartsWith("Afgh", StringComparison.Ordinal) || o.StartsWith("Åland", StringComparison.Ordinal)
            || o.StartsWith("Albania", StringComparison.Ordinal) || o.StartsWith("Germany", StringComparison.Ordinal)
            || o.StartsWith("Spain", StringComparison.Ordinal) || o.StartsWith("United Kingdom", StringComparison.Ordinal));
        Assert.Equal(new[] { "AF", "AX", "AL", "DE", "ES", "GB" }, picked.Select(o => o[(o.IndexOf('(') + 1)..o.IndexOf(')')]));
    }

    [Fact]
    public void marks_the_current_value_as_selected()
    {
        var cut = Render<RegionSelect>(p => p.Add(s => s.Value, "JP"));

        Assert.Equal("JP", cut.Find("option[selected]").GetAttribute("value"));
    }

    [Fact]
    public void reports_the_region_the_user_picks()
    {
        string? picked = null;
        var cut = Render<RegionSelect>(p => p
            .Add(s => s.Value, "US")
            .Add(s => s.ValueChanged, (string r) => picked = r));

        cut.Find("select").Change("DE");

        Assert.Equal("DE", picked);
    }

    [Fact]
    public void a_change_with_no_value_reports_the_current_value()
    {
        string? picked = null;
        var cut = Render<RegionSelect>(p => p
            .Add(s => s.Value, "GB")
            .Add(s => s.ValueChanged, (string r) => picked = r));

        cut.Find("select").Change((object?)null);

        Assert.Equal("GB", picked);
    }

    [Fact]
    public void forwards_its_id_to_the_select_so_a_label_can_target_it()
    {
        var cut = Render<RegionSelect>(p => p
            .Add(s => s.Value, "US")
            .AddUnmatched("id", "some-region"));

        Assert.NotNull(cut.Find("select#some-region"));
    }
}
