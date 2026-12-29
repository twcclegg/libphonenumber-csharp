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

    // The accented Latin letters and the plain letter each sorts under, position for position.
    private const string Accented = "ÀÁÂÃÄÅàáâãäåÇçÈÉÊËèéêëÌÍÎÏìíîïÑñÒÓÔÕÖØòóôõöøÙÚÛÜùúûüÝýÿ";
    private const string Plain = "AAAAAAaaaaaaCcEEEEeeeeIIIIiiiiNnOOOOOOooooooUUUUuuuuYyy";

    /// <summary>
    /// The name with its accents removed, to sort by with an ordinal comparer so that "Åland
    /// Islands" comes under A. Not a culture comparer: the app is published with
    /// <c>InvariantGlobalization</c>, where those compare ordinally and put Å after Z.
    /// </summary>
    public static string SortKey(string name)
        => string.Create(name.Length, name, static (key, source) =>
        {
            for (var i = 0; i < source.Length; i++)
            {
                var accented = Accented.IndexOf(source[i]);
                key[i] = accented < 0 ? source[i] : Plain[accented];
            }
        });
}
