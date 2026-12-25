#nullable enable
using System.Globalization;

namespace PhoneNumbers
{
    /// <summary>
    /// One entry of a country picker: a region, its country calling code and its name in the language
    /// the list was asked for. Get the whole list from <see cref="PhoneNumberRegions.GetAll"/>.
    /// </summary>
    public sealed class PhoneNumberRegion
    {
        internal PhoneNumberRegion(string regionCode, int countryCallingCode, string displayName)
        {
            RegionCode = regionCode;
            CountryCallingCode = countryCallingCode;
            DisplayName = displayName;
        }

        /// <summary>
        /// The two-letter (CLDR) region code, e.g. <c>"GB"</c>. This identifies the entry, and is what
        /// <see cref="PhoneNumberUtil.Parse(string, string)"/> takes as its default region. The calling
        /// code does not identify it: the US, Canada and others all share +1.
        /// </summary>
        public string RegionCode { get; }

        /// <summary>The country calling code without its plus sign, e.g. <c>44</c>.</summary>
        public int CountryCallingCode { get; }

        /// <summary>
        /// The region's name, e.g. <c>"United Kingdom"</c>. Never empty: a region the language has no
        /// name for has its English name here, or failing that its <see cref="RegionCode"/>.
        /// </summary>
        public string DisplayName { get; }

        /// <summary>
        /// Gets a valid number of the given type for this region, e.g. to format as an input's
        /// placeholder once the region is selected.
        /// </summary>
        /// <param name="type">
        /// The type of number wanted, e.g. <see cref="PhoneNumberType.MOBILE"/>.
        /// </param>
        /// <returns>
        /// The example number, or <see langword="null"/> when the region has none of that type.
        /// </returns>
        /// <remarks>
        /// Calls <see cref="PhoneNumberUtil.GetExampleNumberForType(string, PhoneNumberType)"/>. This is
        /// a method rather than part of the list because it loads the region's metadata, which listing
        /// the regions does not.
        /// </remarks>
        public PhoneNumber? GetExampleNumberForType(PhoneNumberType type)
            => PhoneNumberUtil.GetInstance().GetExampleNumberForType(RegionCode, type);

        /// <summary>
        /// The name and calling code, e.g. <c>"United Kingdom (+44)"</c>, which is what a list control
        /// shows for the entry by default.
        /// </summary>
        /// <returns>The name and calling code.</returns>
        public override string ToString()
            => DisplayName + " (+" + CountryCallingCode.ToString(CultureInfo.InvariantCulture) + ")";
    }
}
