namespace PhoneNumbers.Demo;

/// <summary>
/// The English name of a region, as the library's own country-name data gives it, for the region
/// dropdown and every result that names a region.
/// </summary>
public static class RegionNames
{
    /// <summary>The country name, or the code itself for a region the library has no name for.</summary>
    public static string For(string regionCode)
    {
        var name = new Locale("", regionCode).GetDisplayCountry("en");
        return name.Length > 0 ? name : regionCode;
    }

    /// <summary>
    /// The name with its code, e.g. <c>United States (US)</c>: the code is what a caller passes to
    /// the library. "Unknown" for <c>null</c>, which is how the library reports no region.
    /// </summary>
    public static string WithCode(string? regionCode)
    {
        if (regionCode is null) return "Unknown";
        var name = For(regionCode);
        return name == regionCode ? regionCode : $"{name} ({regionCode})";
    }
}
