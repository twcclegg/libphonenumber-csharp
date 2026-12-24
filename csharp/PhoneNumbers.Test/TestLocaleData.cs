using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace PhoneNumbers.Test
{
    /// <summary>
    /// The locale country names moved from a generated 48k-line C# dictionary to per-country
    /// binary resources built from resources/locale/country_names.txt. These check the pipeline
    /// end to end - text, to bin, to embedded resource, to lookup - since a mistake anywhere in it
    /// shows up as a geocoder that quietly stops naming countries rather than as a build failure.
    /// </summary>
    public class TestLocaleData
    {
        /// <summary>
        /// The 249 ISO 3166-1 countries plus AC, TA and XK; a wholesale loss of data would not be
        /// subtle.
        /// </summary>
        private const int ExpectedCountries = 252;

        [Fact]
        public void EveryCountryIsEmbedded()
        {
            Assert.Equal(ExpectedCountries, LocaleNames.SupportedCountries().Count());
        }

        [Fact]
        public void NamesLoadForAKnownCountry()
        {
            var names = LocaleNames.ForCountry("US");

            Assert.NotNull(names);
            Assert.Equal("United States", names["aa"]);
            // Most languages alias the first one that produced the same name, to store it once.
            Assert.Equal("*aa", names["en"]);
        }

        [Fact]
        public void NamesAreLocalised()
        {
            Assert.Equal("Deutschland", LocaleNames.ForCountry("DE")["de"]);
            Assert.Equal("France", LocaleNames.ForCountry("FR")["aa"]);
            Assert.Equal("iZimbabwe", LocaleNames.ForCountry("ZW")["zu"]);
        }

        /// <summary>A code with no entry must come back null rather than throwing.</summary>
        [Fact]
        public void UnknownCountriesReturnNull()
        {
            Assert.Null(LocaleNames.ForCountry("ZZ"));
            Assert.Null(LocaleNames.ForCountry(""));
        }

        /// <summary>
        /// The geocoder names a number by its region when it has no prefix data, so every region
        /// the library supports needs names, including the non-ISO ones (AC, TA, XK).
        /// </summary>
        [Fact]
        public void EverySupportedRegionHasAName()
        {
            var missing = PhoneNumberUtil.GetInstance().GetSupportedRegions()
                .Where(region => LocaleNames.ForCountry(region) == null
                    || new Locale("", region).GetDisplayCountry("en").Length == 0)
                .OrderBy(region => region)
                .ToList();

            Assert.Empty(missing);
        }

        [Fact]
        public void RepeatedLookupsReturnTheCachedInstance()
        {
            Assert.Same(LocaleNames.ForCountry("GB"), LocaleNames.ForCountry("GB"));
        }

        /// <summary>
        /// An alias points at another language in the same country, so that language must have an
        /// entry there. DumpLocale used to share one name-to-language map across every country,
        /// which let a name claimed by an earlier country alias out of the current one's map.
        /// </summary>
        [Fact]
        public void EveryAliasResolvesWithinItsCountry()
        {
            var dangling = new List<string>();

            foreach (var country in LocaleNames.SupportedCountries())
            {
                var names = LocaleNames.ForCountry(country);
                foreach (var entry in names.Where(entry => entry.Value.Length != 0 && entry.Value[0] == '*'))
                {
                    var target = entry.Value.Substring(1);
                    if (!names.TryGetValue(target, out var resolved) || resolved.Length == 0 || resolved[0] == '*')
                        dangling.Add($"{country}/{entry.Key} -> {entry.Value}");
                }
            }

            Assert.Empty(dangling);
        }

        /// <summary>
        /// The public dictionary is kept for callers outside the library, so it has to agree with
        /// the per-country path the library itself uses.
        /// </summary>
        [Fact]
        public void PublicDataMatchesThePerCountryLookup()
        {
            Assert.Equal(ExpectedCountries, LocaleData.Data.Count);

            foreach (var country in new[] { "US", "DE", "FR", "GB", "ZW" })
            {
                var expected = LocaleNames.ForCountry(country);
                var actual = LocaleData.Data[country];

                Assert.Equal(expected.Count, actual.Count);
                foreach (var entry in expected)
                    Assert.Equal(entry.Value, actual[entry.Key]);
            }
        }

        /// <summary>
        /// Locale.GetDisplayCountry is what reads this data, and it has to follow an alias to the
        /// language holding the name. Uses languages the table has, which resolve on the first
        /// attempt, so the assertion cannot be satisfied by the root-name fallback behind it.
        /// </summary>
        [Fact]
        public void DisplayCountryResolvesAliases()
        {
            Assert.Equal("United States", new Locale("en", "US").GetDisplayCountry("en"));
            Assert.Equal("Germany", new Locale("en", "DE").GetDisplayCountry("en"));
            Assert.Equal("Deutschland", new Locale("de", "DE").GetDisplayCountry("de"));
        }

        /// <summary>
        /// GetDisplayCountry stands in for Java's root locale with Locale.RootNamesLanguage, which
        /// works only while the JDK has no names of its own for that language. Java's root names
        /// are the English name for every ISO 3166-1 country and the bare code for AC, TA and XK;
        /// a regenerated table that gives the language real names fails here.
        /// </summary>
        [Fact]
        public void RootNamesLanguageHoldsJavaRootNames()
        {
            var nonIso = new HashSet<string> { "AC", "TA", "XK" };
            var wrong = LocaleNames.SupportedCountries()
                .Where(region =>
                {
                    var root = new Locale("", region).GetDisplayCountry(Locale.RootNamesLanguage);
                    var expected = nonIso.Contains(region)
                        ? region
                        : new Locale("", region).GetDisplayCountry("en");
                    return root != expected;
                })
                .ToList();

            Assert.Empty(wrong);
        }

        /// <summary>A region with no entry falls through to the empty description.</summary>
        [Fact]
        public void DisplayCountryIsEmptyForAnUnknownRegion()
        {
            Assert.Equal("", new Locale("en", "ZZ").GetDisplayCountry("en"));
        }
    }
}
