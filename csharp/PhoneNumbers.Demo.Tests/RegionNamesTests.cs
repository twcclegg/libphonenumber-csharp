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

    [Fact]
    public void no_region_is_unknown()
    {
        Assert.Equal("Unknown", RegionNames.WithCode(null));
    }
}
