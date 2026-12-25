using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace PhoneNumbers.Extensions.Test
{
    public class TestPhoneNumberRegions
    {
        private static readonly PhoneNumberUtil Util = PhoneNumberUtil.GetInstance();
        private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");

        [Fact]
        public void ListsEverySupportedRegionOnce()
        {
            var expected = Util.GetSupportedRegions().OrderBy(code => code, StringComparer.Ordinal);

            var actual = PhoneNumberRegions.GetAll(English)
                .Select(region => region.RegionCode)
                .OrderBy(code => code, StringComparer.Ordinal);

            Assert.Equal(expected, actual);
        }

        [Fact]
        public void CallingCodesAreTheOnesTheLibraryUses()
        {
            // GetAll reads the calling codes from a different table than GetCountryCodeForRegion does.
            Assert.All(PhoneNumberRegions.GetAll(English), region =>
                Assert.Equal(Util.GetCountryCodeForRegion(region.RegionCode), region.CountryCallingCode));
        }

        [Fact]
        public void LeavesOutCallingCodesThatBelongToNoCountry()
        {
            var regions = PhoneNumberRegions.GetAll(English);
            var callingCodes = regions.Select(region => region.CountryCallingCode).ToHashSet();

            Assert.DoesNotContain(regions, region => region.RegionCode == PhoneNumberUtil.REGION_CODE_FOR_NON_GEO_ENTITY);
            Assert.All(Util.GetSupportedGlobalNetworkCallingCodes(), code => Assert.DoesNotContain(code, callingCodes));
        }

        [Fact]
        public void RegionsSharingACallingCodeAreSeparateEntries()
        {
            var sharingOne = PhoneNumberRegions.GetAll(English)
                .Where(region => region.CountryCallingCode == 1)
                .Select(region => region.RegionCode)
                .ToList();

            Assert.Contains("US", sharingOne);
            Assert.Contains("CA", sharingOne);
        }

        [Theory]
        [InlineData("en", "Germany")]
        [InlineData("de", "Deutschland")]
        [InlineData("de-AT", "Deutschland")]
        [InlineData("fr", "Allemagne")]
        [InlineData("pt-BR", "Alemanha")]
        [InlineData("ja", "ドイツ")]
        public void NamesRegionsInTheCulturesLanguage(string culture, string expected)
        {
            Assert.Equal(expected, Find("DE", CultureInfo.GetCultureInfo(culture)).DisplayName);
        }

        [Theory]
        [InlineData("")] // the invariant culture
        [InlineData("fil")] // Filipino has no two-letter language code
        [InlineData("haw")] // nor does Hawaiian
        public void NamesRegionsInEnglishWhenTheLanguageHasNoNames(string culture)
        {
            // Under a German thread culture, so that falling back to the thread's language would show.
            WithThreadCulture("de", () =>
                Assert.Equal("Germany", Find("DE", CultureInfo.GetCultureInfo(culture)).DisplayName));
        }

        [Theory]
        [InlineData("eo", "XK", "Kosovo")] // Esperanto
        [InlineData("mg", "AC", "Ascension Island")] // Malagasy
        [InlineData("yi", "TA", "Tristan da Cunha")] // Yiddish
        public void NamesARegionInEnglishWhenTheLanguageHasNoNameForIt(string culture, string regionCode, string expected)
        {
            // Each of these languages has its own name for Germany, so only the one name is missing.
            Assert.NotEqual("Germany", Find("DE", CultureInfo.GetCultureInfo(culture)).DisplayName);
            WithThreadCulture("de", () =>
                Assert.Equal(expected, Find(regionCode, CultureInfo.GetCultureInfo(culture)).DisplayName));
        }

        [Theory]
        [InlineData("en")]
        [InlineData("sv")]
        [InlineData("ar")]
        [InlineData("zh-TW")]
        [InlineData("fil")]
        [InlineData("")]
        public void TheListDependsOnlyOnTheCulturePassedIn(string culture)
        {
            var cultureInfo = CultureInfo.GetCultureInfo(culture);
            List<string> List() => PhoneNumberRegions.GetAll(cultureInfo).Select(region => region.ToString()).ToList();

            List<string> underEnglish = [];
            List<string> underTurkish = [];
            WithThreadCulture("en", () => underEnglish = List());
            WithThreadCulture("tr", () => underTurkish = List());

            Assert.NotEmpty(underEnglish);
            Assert.Equal(underEnglish, underTurkish);
        }

        [Theory]
        [InlineData("en")]
        [InlineData("de")]
        [InlineData("sv")]
        [InlineData("ar")]
        [InlineData("ja")]
        [InlineData("zh")]
        [InlineData("")]
        public void EveryRegionHasAName(string culture)
        {
            Assert.All(PhoneNumberRegions.GetAll(CultureInfo.GetCultureInfo(culture)),
                region => Assert.False(string.IsNullOrWhiteSpace(region.DisplayName), region.RegionCode));
        }

        [Theory]
        [InlineData("en")]
        [InlineData("de")]
        [InlineData("sv")]
        [InlineData("ja")]
        [InlineData("")]
        public void SortsByNameInTheCulturesOrder(string culture)
        {
            var cultureInfo = CultureInfo.GetCultureInfo(culture);
            var names = PhoneNumberRegions.GetAll(cultureInfo).Select(region => region.DisplayName).ToList();

            Assert.All(names.Zip(names.Skip(1)), pair =>
                Assert.True(cultureInfo.CompareInfo.Compare(pair.First, pair.Second) <= 0,
                    $"'{pair.First}' is listed before '{pair.Second}'"));
        }

        [Fact]
        public void AccentedNamesSortWhereTheCultureExpectsThem()
        {
            // Austria is "Österreich" in German, which files Ö with O, and "Österrike" in Swedish, where
            // Ö is the last letter of the alphabet. An ordinal sort would put both after Z.
            var german = CodesInOrder("de");
            var swedish = CodesInOrder("sv");

            Assert.True(german.IndexOf("AT") < german.IndexOf("PL")); // Polen
            Assert.True(swedish.IndexOf("AT") > swedish.IndexOf("ZW")); // Zimbabwe
        }

        [Fact]
        public void TheListCannotBeModified()
        {
            var regions = PhoneNumberRegions.GetAll(English);

            var list = Assert.IsAssignableFrom<IList<PhoneNumberRegion>>(regions);
            Assert.Throws<NotSupportedException>(list.Clear);
        }

        [Fact]
        public void RejectsANullCulture()
        {
            Assert.Equal("culture", Assert.Throws<ArgumentNullException>(() => PhoneNumberRegions.GetAll(null!)).ParamName);
        }

        [Fact]
        public void ConcurrentCallsGetTheSameList()
        {
            var results = new List<string>[16];

            Parallel.For(0, results.Length, i =>
                results[i] = PhoneNumberRegions.GetAll(English).Select(region => region.ToString()).ToList());

            Assert.All(results, result => Assert.Equal(results[0], result));
        }

        [Fact]
        public void ToStringShowsTheNameAndCallingCode()
        {
            Assert.Equal("Germany (+49)", Find("DE", English).ToString());
        }

        [Fact]
        public void ExampleNumbersAreTheLibrarysForThatRegionAndType()
        {
            foreach (var region in PhoneNumberRegions.GetAll(English))
            {
                foreach (var type in Enum.GetValues<PhoneNumberType>())
                {
                    Assert.Equal(Util.GetExampleNumberForType(region.RegionCode, type), region.GetExampleNumberForType(type));
                }
            }
        }

        [Fact]
        public void EveryRegionHasAValidFixedLineExample()
        {
            Assert.All(PhoneNumberRegions.GetAll(English), region =>
            {
                var example = region.GetExampleNumberForType(PhoneNumberType.FIXED_LINE);

                Assert.NotNull(example);
                Assert.True(Util.IsValidNumberForRegion(example, region.RegionCode), region.RegionCode);
            });
        }

        [Fact]
        public void ExampleNumberIsNullWhenTheRegionHasNoneOfThatType()
        {
            var region = PhoneNumberRegions.GetAll(English)
                .First(r => !Util.GetSupportedTypesForRegion(r.RegionCode).Contains(PhoneNumberType.PAGER));

            Assert.Null(region.GetExampleNumberForType(PhoneNumberType.PAGER));
        }

        private static PhoneNumberRegion Find(string regionCode, CultureInfo culture)
            => PhoneNumberRegions.GetAll(culture).Single(region => region.RegionCode == regionCode);

        private static List<string> CodesInOrder(string culture)
            => PhoneNumberRegions.GetAll(CultureInfo.GetCultureInfo(culture)).Select(region => region.RegionCode).ToList();

        private static void WithThreadCulture(string culture, Action action)
        {
            var original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                action();
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }
    }
}
