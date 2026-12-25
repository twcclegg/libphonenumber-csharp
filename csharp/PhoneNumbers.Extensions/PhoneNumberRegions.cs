#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PhoneNumbers
{
    /// <summary>
    /// The regions the library supports, with what a country picker shows for each.
    /// </summary>
    public static class PhoneNumberRegions
    {
        private const string EnglishLanguage = "en";

        private static readonly PhoneNumberUtil Util = PhoneNumberUtil.GetInstance();

        /// <summary>
        /// Lists every supported region with its calling code and its name in
        /// <paramref name="culture"/>'s language, sorted by name in that culture's order.
        /// </summary>
        /// <param name="culture">
        /// The culture to name and sort the regions for, usually
        /// <see cref="CultureInfo.CurrentUICulture"/>.
        /// </param>
        /// <returns>
        /// A new read-only list with one entry for each of
        /// <see cref="PhoneNumberUtil.GetSupportedRegions"/>. Calling codes that belong to no country,
        /// such as +800, are not included.
        /// </returns>
        /// <remarks>
        /// <para>
        /// Names are chosen by language alone, so <c>zh-TW</c> gets the same names as <c>zh-CN</c>. A
        /// language the library has no names for, and the invariant culture, get English names, as
        /// does a single region the language has no name for.
        /// </para>
        /// <para>
        /// The list is built on every call; keep it rather than asking for it on every render.
        /// </para>
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
        public static IReadOnlyList<PhoneNumberRegion> GetAll(CultureInfo culture)
        {
            var compareInfo = (culture ?? throw new ArgumentNullException(nameof(culture))).CompareInfo;
            var language = GetNameLanguage(culture);
            var regions = new List<PhoneNumberRegion>();

            // From calling code to regions, not GetCountryCodeForRegion for each region: that loads and
            // keeps every region's metadata, only to read the calling code this map already has.
            foreach (var callingCode in Util.GetSupportedCallingCodes())
            {
                foreach (var regionCode in Util.GetRegionCodesForCountryCode(callingCode)
                    .Where(code => code != PhoneNumberUtil.REGION_CODE_FOR_NON_GEO_ENTITY))
                {
                    regions.Add(new PhoneNumberRegion(regionCode, callingCode, GetDisplayName(regionCode, language)));
                }
            }

            regions.Sort((x, y) =>
            {
                var byName = compareInfo.Compare(x.DisplayName, y.DisplayName, CompareOptions.None);
                return byName != 0 ? byName : string.CompareOrdinal(x.RegionCode, y.RegionCode);
            });
            return regions.AsReadOnly();
        }

        /// <summary>
        /// The language to ask <see cref="Locale.GetDisplayCountry"/> for. It has names for the
        /// two-letter ISO 639-1 languages, and answers any other in the current thread's language. Asking
        /// for English instead keeps the list a function of its argument.
        /// </summary>
        private static string GetNameLanguage(CultureInfo culture)
        {
            var language = culture.TwoLetterISOLanguageName;
            // The invariant culture has the two-letter placeholder "iv"; a language with no two-letter
            // code, such as Filipino, has its three-letter one.
            return culture.Name.Length == 0 || language.Length != 2 ? EnglishLanguage : language;
        }

        private static string GetDisplayName(string regionCode, string language)
        {
            var locale = new Locale("", regionCode);
            var name = locale.GetDisplayCountry(language);
            // Some languages have names for most regions but not all, e.g. Malagasy has none for
            // Kosovo, and the library's data then holds the region code as the name. The English name
            // reads better in a picker than a bare "XK".
            if (string.IsNullOrEmpty(name) || name == regionCode)
                name = locale.GetDisplayCountry(EnglishLanguage);
            return string.IsNullOrEmpty(name) ? regionCode : name;
        }
    }
}
