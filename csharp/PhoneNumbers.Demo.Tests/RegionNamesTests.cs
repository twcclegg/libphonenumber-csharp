using PhoneNumbers.Demo;
using Xunit;

namespace PhoneNumbers.Demo.Tests;

public class RegionNamesTests
{
    [Fact]
    public void names_a_region_in_english_with_its_code()
    {
        Assert.Equal("Germany", RegionNames.For("DE"));
        Assert.Equal("Germany (DE)", RegionNames.WithCode("DE"));
    }

    // 001 is what the library reports for a number that belongs to no country, such as +800.
    [Fact]
    public void falls_back_to_the_code_when_the_library_has_no_name()
    {
        Assert.Equal("001", RegionNames.For("001"));
        Assert.Equal("001", RegionNames.WithCode("001"));
    }

    // The published app runs with InvariantGlobalization, where a culture comparer is ordinal and
    // would put these after Z. The key is what RegionSelect sorts by instead.
    [Theory]
    [InlineData("Åland Islands", "Aland Islands")]
    [InlineData("Côte d’Ivoire", "Cote d’Ivoire")]
    [InlineData("São Tomé & Príncipe", "Sao Tome & Principe")]
    [InlineData("Türkiye", "Turkiye")]
    [InlineData("Germany", "Germany")]
    public void sort_key_drops_the_accents_from_a_name(string name, string key)
    {
        Assert.Equal(key, RegionNames.SortKey(name));
    }

    [Fact]
    public void no_region_is_unknown()
    {
        Assert.Equal("Unknown", RegionNames.WithCode(null));
    }
}
