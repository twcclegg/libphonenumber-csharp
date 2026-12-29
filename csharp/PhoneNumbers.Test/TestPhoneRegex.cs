using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Xunit;

namespace PhoneNumbers.Test
{
    /// <summary>
    /// Covers <see cref="PhoneRegex"/>. Every pattern embeds a fresh GUID so tests never share or race
    /// on a cache entry -- the pattern cache is static and process-wide.
    /// </summary>
    public class TestPhoneRegex
    {
        /// <summary>Builds a (group name, literal marker, pattern) triple unique to the calling test.</summary>
        private static (string GroupName, string Marker, string Pattern) UniqueCase(string label)
        {
            var marker = $"{label}_{Guid.NewGuid():N}";
            var groupName = label + "g";
            return (groupName, marker, $"(?<{groupName}>\\d{{2,5}})_{marker}");
        }

        [Fact]
        public void PublicApiSurfaceStillWorks()
        {
            var (groupName, marker, pattern) = UniqueCase("basic");
#pragma warning disable CS0618 // intentionally exercising the obsolete ctor
            var regex = new PhoneRegex(pattern);
#pragma warning restore CS0618
            var value = $"12345_{marker}";

            Assert.True(regex.IsMatch(value));
            Assert.True(regex.Match(value).Success);
            Assert.Equal("replaced", regex.Replace(value, "replaced"));
            Assert.True(regex.IsMatchAll(value));
            Assert.True(regex.MatchAll(value).Success);
            Assert.True(regex.IsMatchBeginning(value));
            Assert.True(regex.MatchBeginning(value).Success);
            Assert.Equal("12345", regex.Match(value).Groups[groupName].Value);

            Assert.False(regex.IsMatch("no digits here"));
            Assert.False(regex.IsMatchAll(value + " trailing junk"));
            Assert.True(regex.IsMatchBeginning(value + " trailing junk"));
        }

        /// <summary>
        /// The regression guard this file exists for. Metadata-derived patterns must not be built with
        /// RegexOptions.Compiled: it costs ~1.5 ms of IL-emit per pattern and only repays after tens of
        /// thousands of matches of that same pattern, which metadata patterns rarely see.
        /// <para>
        /// This library has shipped that regression three times -- 8.8.0, 8.13.0 and 9.0.30 (PR #325) --
        /// and no test has ever caught it. Measured end-to-end on net8.0, compiling these costs 34x for
        /// 1,000 operations across 245 regions and is still 1.7x slower at 1,000,000. If this test
        /// fails, read <see cref="InternalRegexOptions.Interpreted"/> before changing it.
        /// </para>
        /// </summary>
        [Fact]
        public void MetadataPatternsAreNeverCompiled()
        {
            var (_, marker, pattern) = UniqueCase("notcompiled");
            var regex = PhoneRegex.Get(pattern);
            Assert.True(regex.IsMatch($"12_{marker}"));

            foreach (var options in regex.BuiltOptions)
            {
                Assert.False(options.HasFlag(RegexOptions.Compiled),
                    "metadata-derived patterns must be interpreted -- see InternalRegexOptions.Interpreted");
                Assert.Equal(InternalRegexOptions.Interpreted, options);
            }
        }

        /// <summary>
        /// The library's own fixed regexes are a different case and do stay compiled: a fixed handful,
        /// built once per process, hot for the life of it. The two option sets must differ by nothing
        /// except RegexOptions.Compiled, so that a semantic flag cannot be added to one and not the
        /// other.
        /// </summary>
        [Fact]
        public void FixedRegexOptionsDifferFromMetadataOnesOnlyByCompiled()
        {
            Assert.Equal(InternalRegexOptions.Interpreted | RegexOptions.Compiled, InternalRegexOptions.Default);
            Assert.Equal(InternalRegexOptions.Interpreted, InternalRegexOptions.Default & ~RegexOptions.Compiled);
            Assert.True(InternalRegexOptions.Default.HasFlag(RegexOptions.Compiled));
            Assert.True(InternalRegexOptions.Interpreted.HasFlag(RegexOptions.CultureInvariant));
        }

        [Fact]
        public void CachedGetReturnsSameInstanceForSamePattern()
        {
            var (_, _, pattern) = UniqueCase("cache");
            Assert.Same(PhoneRegex.Get(pattern), PhoneRegex.Get(pattern));
        }

#pragma warning disable CS0618 // intentionally exercising the obsolete ctor
        /// <summary>
        /// Caller-supplied options are still honoured exactly. This is back-compat for a constructor
        /// that should never have been public, not a supported way to opt into compiled patterns.
        /// </summary>
        [Fact]
        public void ObsoleteOptionsConstructorStillHonorsCallerSuppliedOptions()
        {
            var (_, marker, pattern) = UniqueCase("obsolete");

            var ignoreCase = new PhoneRegex(pattern, RegexOptions.IgnoreCase);
            Assert.True(ignoreCase.IsMatch($"12345_{marker.ToUpperInvariant()}"));

            var compiled = new PhoneRegex(pattern, RegexOptions.Compiled);
            Assert.True(compiled.IsMatch($"12345_{marker}"));
            Assert.All(compiled.BuiltOptions, o => Assert.True(o.HasFlag(RegexOptions.Compiled)));
        }
#pragma warning restore CS0618

        /// <summary>
        /// A cache entry is shared process-wide, so concurrent first touches of the same pattern must
        /// build it exactly once and every caller must get correct results throughout. Half the workers
        /// hold one instance and half re-fetch through <see cref="PhoneRegex.Get"/>.
        /// </summary>
        [Fact]
        public async Task ConcurrentFirstUseOfASharedCacheEntryStaysCorrect()
        {
            var (groupName, marker, pattern) = UniqueCase("concurrent");
            var regex = PhoneRegex.Get(pattern);

            var matchingValue = $"999_{marker}";
            var nonMatchingValue = $"999_{marker}_nope";

            const int workers = 8;
            const int iterationsPerWorker = 200;

            var tasks = new List<Task>();
            for (var w = 0; w < workers; w++)
            {
                var reFetchEachTime = w % 2 == 0;
                tasks.Add(Task.Run(() =>
                {
                    for (var i = 0; i < iterationsPerWorker; i++)
                    {
                        var r = reFetchEachTime ? PhoneRegex.Get(pattern) : regex;

                        Assert.True(r.IsMatch(matchingValue));
                        Assert.True(r.IsMatchAll(matchingValue));
                        Assert.True(r.IsMatchBeginning(matchingValue));
                        Assert.False(r.IsMatchAll(nonMatchingValue));
                        Assert.True(r.IsMatchBeginning(nonMatchingValue));

                        var m = r.MatchAll(matchingValue);
                        Assert.True(m.Success);
                        Assert.Equal("999", m.Groups[groupName].Value);
                    }
                }));
            }

            await Task.WhenAll(tasks);

            Assert.True(regex.IsMatch(matchingValue));
            Assert.False(regex.IsMatch($"abc_{marker}_nope"));
        }

        /// <summary>
        /// A NumberFormat remembers the regexes for its patterns. Its pattern list is publicly
        /// mutable, so what it remembers has to follow a change rather than outlive it.
        /// </summary>
        [Fact]
        public void RememberedFormatRegexesFollowAChangedPattern()
        {
            var util = PhoneNumberUtil.GetInstance();
            var format = new NumberFormat.Builder()
                .SetPattern("(\\d{3})(\\d{4})")
                .SetFormat("$1-$2")
                .AddLeadingDigitsPattern("2")
                .Build();
            var formats = new List<NumberFormat> { format };

            // Twice, so the second call is answered from what the first one remembered.
            Assert.Same(format, util.ChooseFormattingPatternForNumber(formats, "2345678"));
            Assert.Same(format, util.ChooseFormattingPatternForNumber(formats, "2345678"));
            Assert.Null(util.ChooseFormattingPatternForNumber(formats, "3345678"));

            format.LeadingDigitsPatternList[0] = "3";
            Assert.Null(util.ChooseFormattingPatternForNumber(formats, "2345678"));
            Assert.Same(format, util.ChooseFormattingPatternForNumber(formats, "3345678"));

            format.Pattern = "(\\d{2})(\\d{5})";
            Assert.Equal("33-45678", util.FormatNsnUsingPattern("3345678", format, PhoneNumberFormat.INTERNATIONAL));
        }

        [Fact]
        public void RememberedNationalPrefixRuleFollowsAChangedRuleOrFormat()
        {
            var util = PhoneNumberUtil.GetInstance();
            var format = new NumberFormat.Builder()
                .SetPattern("(\\d{3})(\\d{4})")
                .SetFormat("$1-$2")
                .SetNationalPrefixFormattingRule("0$1")
                .Build();

            Assert.Equal("0234-5678", util.FormatNsnUsingPattern("2345678", format, PhoneNumberFormat.NATIONAL));
            Assert.Equal("0234-5678", util.FormatNsnUsingPattern("2345678", format, PhoneNumberFormat.NATIONAL));
            // The rule only applies to the national format.
            Assert.Equal("234-5678", util.FormatNsnUsingPattern("2345678", format, PhoneNumberFormat.INTERNATIONAL));

            format.NationalPrefixFormattingRule = "(8) $1";
            Assert.Equal("(8) 234-5678", util.FormatNsnUsingPattern("2345678", format, PhoneNumberFormat.NATIONAL));

            format.Format = "$1 $2";
            Assert.Equal("(8) 234 5678", util.FormatNsnUsingPattern("2345678", format, PhoneNumberFormat.NATIONAL));
        }

        /// <summary>
        /// A region's metadata remembers the regexes for its IDD prefix, its national prefix for
        /// parsing and its leading digits. Each has to follow a change to its pattern rather than
        /// outlive it. The patterns here are all real regexes, not literals, because a literal
        /// prefix is compared as text and never reaches a regex.
        /// </summary>
        [Fact]
        public void RememberedMetadataRegexesFollowAChangedPattern()
        {
            var util = PhoneNumberUtil.GetInstance();
            var metadata = new PhoneMetadata.Builder().Build();
            metadata.CountryCode = 64;
            metadata.GeneralDesc = new PhoneNumberDesc.Builder().SetNationalNumberPattern("\\d{4,8}").Build();
            metadata.InternationalPrefix = "00[39]";
            metadata.NationalPrefixForParsing = "0[12]";
            metadata.LeadingDigits = "5[01]";

            // Twice each, so the second call is answered from what the first one remembered.
            Assert.Equal(1, CountryCodeAfterIdd(util, metadata, "00316502530000"));
            Assert.Equal(1, CountryCodeAfterIdd(util, metadata, "00316502530000"));
            Assert.Equal("12345", WithoutNationalPrefix(util, metadata, "0112345"));
            Assert.Equal("12345", WithoutNationalPrefix(util, metadata, "0112345"));
            Assert.True(metadata.IsMatchLeadingDigits("501"));
            Assert.True(metadata.IsMatchLeadingDigits("501"));
            Assert.False(metadata.IsMatchLeadingDigits("521"));

            metadata.InternationalPrefix = "9[89]";
            Assert.Equal(0, CountryCodeAfterIdd(util, metadata, "00316502530000"));
            Assert.Equal(1, CountryCodeAfterIdd(util, metadata, "9816502530000"));

            metadata.NationalPrefixForParsing = "9[12]";
            Assert.Equal("0112345", WithoutNationalPrefix(util, metadata, "0112345"));
            Assert.Equal("12345", WithoutNationalPrefix(util, metadata, "9112345"));

            metadata.LeadingDigits = "5[23]";
            Assert.False(metadata.IsMatchLeadingDigits("501"));
            Assert.True(metadata.IsMatchLeadingDigits("521"));
        }

        private static int CountryCodeAfterIdd(PhoneNumberUtil util, PhoneMetadata metadata, string number) =>
            util.MaybeExtractCountryCode(number, metadata, new StringBuilder(), false, new PhoneNumber.Builder());

        private static string WithoutNationalPrefix(PhoneNumberUtil util, PhoneMetadata metadata, string number)
        {
            var digits = new StringBuilder(number);
            util.MaybeStripNationalPrefixAndCarrierCode(digits, metadata, null);
            return digits.ToString();
        }
    }
}
