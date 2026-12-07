using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Xunit;

namespace PhoneNumbers.Test
{
    /// <summary>
    /// The ported tests check behaviour on valid input, which is what the Java originals cover. These
    /// check that hostile input fails in a documented way rather than crashing. Two bugs of exactly
    /// that kind turned up by accident - an unbounded stackalloc reachable from the public Normalize
    /// entry points, and a KeyNotFoundException geocoding an Ascension Island number - and neither
    /// was visible to a suite that only feeds in well-formed numbers.
    ///
    /// Driven by [Fact] over an array rather than [Theory] with [MemberData]: xunit serialises theory
    /// arguments for discovery, and some of these strings (lone surrogates, NUL) do not survive that.
    ///
    /// Uses the production metadata rather than the test file, since that is what ships and is where
    /// the awkward regions live.
    /// </summary>
    public class TestPublicApiRobustness
    {
        private static readonly PhoneNumberUtil PhoneUtil = PhoneNumberUtil.GetInstance();

        /// <summary>
        /// Chosen to break assumptions rather than to be plausible: encoding edges, digits that are
        /// not ASCII, characters carrying a numeric value that is not a decimal digit, and shapes
        /// that resemble a phone number without being one.
        /// </summary>
        private static readonly string[] HostileInputs =
        {
            "",
            " ",
            "\t\n\r",
            "\0",
            "\u0001\u007f",                 // control characters
            new string('9', 10_000),
            new string('(', 2_000),
            "\ud800",                       // lone high surrogate
            "\udc00",                       // lone low surrogate
            "\ud83d\ude00",                 // astral pair
            "\u202e123456\u202c",           // right-to-left override
            "\u200b\u200c\u200d",           // zero-width characters
            "\u0660\u0661\u0662\u0663",     // Arabic-Indic digits
            "\u0966\u0967\u0968\u0969",     // Devanagari digits
            "\uff10\uff11\uff12\uff13",     // fullwidth digits
            "\u00bd\u00be\u2167",           // numeric value, but not decimal digits
            "\u0bf1",                       // Tamil one hundred: numeric value 100
            "+",
            "+++++",
            "\uff0b\uff0b",                 // fullwidth plus
            "-",
            "()",
            "...",
            "tel:",
            "tel:;phone-context=",
            "tel:+1;ext=",
            "tel:+1;phone-context=",
            "1-800-FLOWERS",
            "abc",
            "+1 (650) 253-0000 ext. " + new string('1', 500),
        };

        /// <summary>Region codes a caller might plausibly pass, valid or not.</summary>
        private static readonly string[] HostileRegions =
        {
            "",
            " ",
            "ZZ",
            "XX",
            "us",
            "001",
            "USA",
            new string('U', 500),
        };

        [Fact]
        public void NationalSignificantNumbersPreserveAllDigitsWithLeadingZeros()
        {
            foreach (var nationalNumber in new[] { 0UL, 12345678901UL, ulong.MaxValue })
            {
                foreach (var zeros in new[] { 0, 1, 10, 255 })
                {
                    var number = PhoneNumber.CreateBuilder().SetCountryCode(39)
                        .SetNationalNumber(nationalNumber).SetNumberOfLeadingZeros(zeros).Build();
                    var expected = new string('0', Math.Min(zeros, 10))
                        + nationalNumber.ToString(CultureInfo.InvariantCulture);
                    Assert.Equal(expected, PhoneUtil.GetNationalSignificantNumber(number));
                    Assert.Equal("+39" + expected, PhoneUtil.Format(number, PhoneNumberFormat.E164));
                }
            }
        }

        [Fact]
        public void ParseFailsOnlyWithNumberParseException()
        {
            AssertOverInputs("Parse", input => PhoneUtil.Parse(input, "US"), typeof(NumberParseException));
            AssertOverInputs("ParseAndKeepRawInput",
                input => PhoneUtil.ParseAndKeepRawInput(input, "US"), typeof(NumberParseException));
        }

        [Fact]
        public void ParseWithAnOddRegionFailsOnlyWithNumberParseException()
        {
            var failures = new List<string>();
            foreach (var region in HostileRegions)
            {
                Record("Parse(national)", region, failures,
                    () => PhoneUtil.Parse("6502530000", region), typeof(NumberParseException));
                // An international number carries its own country code, so the region is not consulted.
                Record("Parse(international)", region, failures,
                    () => PhoneUtil.Parse("+16502530000", region), typeof(NumberParseException));
            }

            Assert.Empty(failures);
        }

        [Fact]
        public void NormalizersNeverThrow()
        {
            AssertOverInputs("Normalize", input => PhoneNumberUtil.Normalize(input));
            AssertOverInputs("NormalizeDigitsOnly", input => PhoneNumberUtil.NormalizeDigitsOnly(input));
            AssertOverInputs("NormalizeDiallableCharsOnly",
                input => PhoneNumberUtil.NormalizeDiallableCharsOnly(input));
            AssertOverInputs("ConvertAlphaCharactersInNumber",
                input => PhoneNumberUtil.ConvertAlphaCharactersInNumber(input));
        }

        [Fact]
        public void OutOfCountryFormattingAcceptsLongRawInput()
        {
            var rawInput = "+1" + new string(' ', 100) + "6502530000";
            var number = PhoneUtil.ParseAndKeepRawInput(rawInput, RegionCode.US);
            Assert.True(PhoneUtil.IsValidNumber(number));
            Assert.Equal("00 1 6502530000",
                PhoneUtil.FormatOutOfCountryKeepingAlphaChars(number, RegionCode.GB));

            // Builders can supply raw input longer than the parser's input limit, too. That is
            // ignored as if absent; see OutOfCountryFormattingIgnoresRawInputBeyondTheParserLimit.
            number = number.ToBuilder().SetRawInput("+1" + new string(' ', 10_000) + "6502530000").Build();
            Assert.Equal("00 1 650-253-0000",
                PhoneUtil.FormatOutOfCountryKeepingAlphaChars(number, RegionCode.GB));
        }

        [Fact]
        public void FormattingPreservesLongExtensions()
        {
            foreach (var extension in new[] { 70, 80, 90, 100, 10_000 }
                         .Select(length => new string('1', length)))
            {
                var number = PhoneUtil.Parse("+16502530000", RegionCode.US)
                    .ToBuilder().SetExtension(extension).Build();
                Assert.Equal("+1 650-253-0000 ext. " + extension,
                    PhoneUtil.Format(number, PhoneNumberFormat.INTERNATIONAL));
                Assert.Equal("(650) 253-0000 ext. " + extension,
                    PhoneUtil.Format(number, PhoneNumberFormat.NATIONAL));
                Assert.Equal("tel:+1-650-253-0000;ext=" + extension,
                    PhoneUtil.Format(number, PhoneNumberFormat.RFC3966));
                Assert.Equal("+16502530000", PhoneUtil.Format(number, PhoneNumberFormat.E164));
                Assert.Equal("+1 6502530000 ext. " + extension,
                    PhoneUtil.FormatByPattern(number, PhoneNumberFormat.INTERNATIONAL, new List<NumberFormat>()));
                Assert.Equal("(650) 253-0000 ext. " + extension,
                    PhoneUtil.FormatNationalNumberWithCarrierCode(number, ""));
                Assert.Equal("00 1 650-253-0000 ext. " + extension,
                    PhoneUtil.FormatOutOfCountryCallingNumber(number, RegionCode.GB));
                Assert.Equal("1 (650) 253-0000 ext. " + extension,
                    PhoneUtil.FormatOutOfCountryCallingNumber(number, RegionCode.US));
            }
        }

        [Fact]
        public void FormattingAcceptsLongCustomPatterns()
        {
            var number = PhoneUtil.Parse("+16502530000", RegionCode.US);
            var padding = new string(' ', 100);
            var formats = new List<NumberFormat>
            {
                NumberFormat.CreateBuilder().SetPattern("(\\d{10})").SetFormat(padding + "$1").Build()
            };
            Assert.Equal("+1 " + padding + "6502530000",
                PhoneUtil.FormatByPattern(number, PhoneNumberFormat.INTERNATIONAL, formats));
        }

        [Fact]
        public void ViabilityHelpersNeverThrow()
        {
            AssertOverInputs("IsViablePhoneNumber", input => PhoneNumberUtil.IsViablePhoneNumber(input));
            AssertOverInputs("ExtractPossibleNumber", input => PhoneNumberUtil.ExtractPossibleNumber(input));
        }

        [Fact]
        public void FindNumbersNeverThrows()
        {
            AssertOverInputs("FindNumbers", input =>
            {
                var count = 0;
                foreach (var _ in PhoneUtil.FindNumbers(input, "US"))
                    count++;
                return count;
            });
        }

        [Fact]
        public void AsYouTypeFormatterNeverThrows()
        {
            AssertOverInputs("AsYouTypeFormatter", input =>
            {
                var formatter = PhoneUtil.GetAsYouTypeFormatter("US");
                var last = "";
                // The formatter is per-keystroke and the long inputs are covered by the normalizers,
                // so a bounded prefix is enough to reach every branch.
                for (var i = 0; i < input.Length && i < 200; i++)
                    last = formatter.InputDigit(input[i]);
                return last;
            });
        }

        /// <summary>
        /// The stackalloc behind these used to be sized from the input, so a large enough string
        /// killed the process with an uncatchable StackOverflowException.
        /// </summary>
        [Fact]
        public void NormalizersHandleInputFarBeyondAnyPlausibleNumber()
        {
            var huge = new string('7', 200_000);

            Assert.Equal(huge, PhoneNumberUtil.Normalize(huge));
            Assert.Equal(huge, PhoneNumberUtil.NormalizeDigitsOnly(huge));
            Assert.Equal(huge, PhoneNumberUtil.NormalizeDiallableCharsOnly(huge));
            Assert.Equal(huge, PhoneNumberUtil.ConvertAlphaCharactersInNumber(huge));
        }

        /// <summary>
        /// Runs the read-only surface over an example number from every supported region. This is the
        /// shape that would have caught the geocoder throwing KeyNotFoundException for Ascension
        /// Island, whose region code has no entry in the locale table.
        /// </summary>
        [Fact]
        public void EveryRegionSurvivesTheReadOnlySurface()
        {
            var geocoder = PhoneNumberOfflineGeocoder.GetInstance();
            var carrierMapper = PhoneNumberToCarrierMapper.GetInstance();
            var timeZonesMapper = PhoneNumberToTimeZonesMapper.GetInstance();
            var shortInfo = ShortNumberInfo.GetInstance();
            var failures = new List<string>();

            foreach (var regionCode in PhoneUtil.GetSupportedRegions())
            {
                var example = PhoneUtil.GetExampleNumber(regionCode);
                if (example is null)
                    continue;

                try
                {
                    PhoneUtil.IsValidNumber(example);
                    PhoneUtil.GetNumberType(example);
                    PhoneUtil.Format(example, PhoneNumberFormat.INTERNATIONAL);
                    PhoneUtil.Format(example, PhoneNumberFormat.RFC3966);
                    PhoneUtil.FormatOutOfCountryCallingNumber(example, "US");
                    geocoder.GetDescriptionForNumber(example, Locale.English);
                    carrierMapper.GetNameForNumber(example, Locale.English);
                    timeZonesMapper.GetTimeZonesForNumber(example);
                    shortInfo.IsPossibleShortNumber(example);
                }
                catch (Exception e)
                {
                    failures.Add($"{regionCode}: {e.GetType().Name}: {e.Message}");
                }
            }

            Assert.Empty(failures);
        }

        [Fact]
        public void DigitNormalizationIgnoresNonDecimalNumericCharacters()
        {
            // Java's Character.digit(c, 10) accepts decimal digits, not numeric values such as
            // Tamil hundred, fractions, Roman numerals, superscripts or circled numbers.
            var buffer = new StringBuilder();
            foreach (var numeric in new[] { '\u0bf1', '\u00bd', '\u2167', '\u00b2', '\u246b', '\u0f33' })
            {
                foreach (var padding in new[] { "", new string('1', 300) })
                {
                    var input = padding + numeric + "123";
                    Assert.Equal(padding + "123", PhoneNumberUtil.NormalizeDigitsOnly(input));
                    Assert.Equal(padding + "123", PhoneNumberUtil.Normalize(input));
                    buffer.Clear().Append(input);
                    Assert.Equal(padding + "123",
                        PhoneNumberUtil.NormalizeDigits(buffer, false).ToString());
                    buffer.Clear().Append(input);
                    Assert.Equal(input,
                        PhoneNumberUtil.NormalizeDigits(buffer, true).ToString());
                }
            }
        }

        [Fact]
        public void DigitNormalizationPreservesUnicodeDecimalDigits()
        {
            const string digits = "\u0661\u0662\u0663\u096a\u096b\u096c\uff17\uff18\uff19";
            var buffer = new StringBuilder();
            foreach (var padding in new[] { "", new string('1', 300) })
            {
                Assert.Equal(padding + "123456789", PhoneNumberUtil.NormalizeDigitsOnly(padding + digits));
                Assert.Equal(padding + "123456789", PhoneNumberUtil.Normalize(padding + digits));
                buffer.Clear().Append(padding).Append(digits);
                Assert.Equal(padding + "123456789",
                    PhoneNumberUtil.NormalizeDigits(buffer, true).ToString());
            }
        }

        /// <summary>
        /// Every miss used to be cached forever and passed to the loader as a file name, so a caller
        /// cycling through junk region codes grew the metadata cache without bound. Uses a private
        /// PhoneNumberUtil with its own cache and a recording loader, so the shared instance is
        /// neither inspected nor touched.
        /// </summary>
        [Fact]
        public void UnsupportedRegionCodesNeverReachTheMetadataLoader()
        {
            var loader = new RecordingMetadataLoader();
            var util = new PhoneNumberUtil(loader, CountryCodeToRegionCodeMap.GetCountryCodeToRegionCodeMap());
            var international = util.Parse("+16502530000", RegionCode.US);
            var keepingRaw = util.ParseAndKeepRawInput("+1 650 253 0000", RegionCode.US);

            for (var i = 0; i < 5_000; i++)
            {
                var region = "junk" + i.ToString(CultureInfo.InvariantCulture);
                Assert.Equal(international, util.Parse("+16502530000", region));
                Assert.Null(util.GetMetadataForRegion(region));
                Assert.False(util.IsMobileNumberPortableRegion(region));
                Assert.Equal("+1 650 253 0000", util.FormatOutOfCountryKeepingAlphaChars(keepingRaw, region));
                if (i % 100 == 0)
                {
                    Assert.Empty(util.FindNumbers("Call 650 253 0000 now", region));
                    util.GetAsYouTypeFormatter(region).InputDigit('6');
                }
            }
            foreach (var region in HostileRegions)
                Assert.Null(util.GetMetadataForRegion(region));

            Assert.DoesNotContain(loader.RequestedFiles, f => f.Contains("junk", StringComparison.Ordinal));
            Assert.All(loader.RequestedFiles, f => Assert.Matches("^PhoneNumberMetadata_([A-Z]{2}|[0-9]{1,3})$", f));
            Assert.True(loader.RequestedFiles.Count < 300, $"{loader.RequestedFiles.Count} loader requests");

            // Non-geographical entities are still reached through their calling code, as in Java,
            // where "001" is not a region code that has metadata of its own.
            Assert.Null(util.GetMetadataForRegion(PhoneNumberUtil.REGION_CODE_FOR_NON_GEO_ENTITY));
            Assert.NotNull(util.GetMetadataForNonGeographicalRegion(800));
            var tollFree = util.Parse("+80012345678", "junk");
            Assert.True(util.IsValidNumber(tollFree));
            Assert.Equal(PhoneNumberUtil.REGION_CODE_FOR_NON_GEO_ENTITY, util.GetRegionCodeForNumber(tollFree));
            Assert.Equal("+800 1234 5678", util.Format(tollFree, PhoneNumberFormat.INTERNATIONAL));
        }

        /// <summary>
        /// A three-digit country code plus a 17-digit national number does not fit in a long; the
        /// prefix lookups used to throw OverflowException parsing it.
        /// </summary>
        [Fact]
        public void PrefixLookupsTreatAnOverlongNumberAsUnmatched()
        {
            var iran = PhoneUtil.Parse("+9899999999999999999", RegionCode.ZZ);
            var israel = PhoneUtil.Parse("+97299999999999999999", RegionCode.ZZ);
            Assert.Equal("99999999999999999", PhoneUtil.GetNationalSignificantNumber(iran));

            Assert.Equal(new[] { "Etc/Unknown" },
                PhoneNumberToTimeZonesMapper.GetInstance().GetTimeZonesForGeographicalNumber(iran));
            Assert.Equal(new[] { "Etc/Unknown" },
                PhoneNumberToTimeZonesMapper.GetInstance().GetTimeZonesForGeographicalNumber(israel));
            // An unmatched prefix falls back to the country name, as it does for any other number.
            Assert.Equal("Iran", PhoneNumberOfflineGeocoder.GetInstance()
                .GetDescriptionForValidNumber(iran, Locale.English));
            Assert.Equal("", PhoneNumberToCarrierMapper.GetInstance()
                .GetNameForValidNumber(israel, Locale.English));
        }

        /// <summary>
        /// The viability pattern backtracks quadratically over a long run of punctuation, so this
        /// input used to take seconds. Anything longer than Parse accepts is now not viable, which
        /// leaves every result within that limit unchanged.
        /// </summary>
        [Fact]
        public void ViabilityIsBoundedByTheParserInputLimit()
        {
            var limit = PhoneNumberUtil.MAX_INPUT_STRING_LENGTH;
            Assert.True(PhoneNumberUtil.IsViablePhoneNumber(new string('1', limit)));
            Assert.True(PhoneNumberUtil.IsViablePhoneNumber("111" + new string(' ', limit - 3)));
            Assert.False(PhoneNumberUtil.IsViablePhoneNumber("111" + new string(' ', limit - 4) + "!"));
            Assert.False(PhoneNumberUtil.IsViablePhoneNumber(new string('1', limit + 1)));

            // Reached only once the limit above holds, so this returns without running the pattern.
            Assert.False(PhoneNumberUtil.IsViablePhoneNumber("111" + new string(' ', 400_000) + "!"));
        }

        /// <summary>
        /// A builder can set raw input far longer than Parse accepts, and the extension pattern run
        /// over it backtracked quadratically. Such raw input is now ignored as if absent.
        /// </summary>
        [Fact]
        public void OutOfCountryFormattingIgnoresRawInputBeyondTheParserLimit()
        {
            var parsed = PhoneUtil.ParseAndKeepRawInput("+1 650 253 0000", RegionCode.US);
            var formatted = PhoneUtil.FormatOutOfCountryCallingNumber(parsed, RegionCode.GB);

            // Raw input at the limit is still used.
            var atLimit = parsed.ToBuilder()
                .SetRawInput("+1" + new string(' ', PhoneNumberUtil.MAX_INPUT_STRING_LENGTH - 12) + "6502530000")
                .Build();
            Assert.Equal("00 1 6502530000", PhoneUtil.FormatOutOfCountryKeepingAlphaChars(atLimit, RegionCode.GB));
            Assert.NotEqual("00 1 6502530000", formatted);

            // One character longer and it is ignored.
            var overLimit = parsed.ToBuilder()
                .SetRawInput("+1" + new string(' ', PhoneNumberUtil.MAX_INPUT_STRING_LENGTH - 11) + "6502530000")
                .Build();
            Assert.Equal(formatted, PhoneUtil.FormatOutOfCountryKeepingAlphaChars(overLimit, RegionCode.GB));

            // Reached only once the limit above holds, so this returns without running the pattern.
            var hostile = parsed.ToBuilder()
                .SetRawInput("+1 650 253 0000" + new string(' ', 400_000) + "!").Build();
            Assert.Equal(formatted, PhoneUtil.FormatOutOfCountryKeepingAlphaChars(hostile, RegionCode.GB));
        }

        /// <summary>
        /// The geocoder's file-name cache is keyed on the caller's locale strings, so it used to keep
        /// one entry per distinct string forever. Uses a private reader, not the shared geocoder.
        /// </summary>
        [Fact]
        public void PrefixFileNameCacheIsBounded()
        {
            var reader = new PrefixFileReader("geocoding.");
            var number = PhoneUtil.Parse("+16502530000", RegionCode.US);
            var expected = reader.GetDescriptionForNumber(number, "en", "", "");
            Assert.NotEqual("", expected);

            for (var i = 0; i < PrefixFileReader.MaxCachedFileNames + 1_000; i++)
            {
                var region = "R" + i.ToString(CultureInfo.InvariantCulture);
                Assert.Equal(expected, reader.GetDescriptionForNumber(number, "en", "", region));
            }

            Assert.True(reader.CachedFileNameCount <= PrefixFileReader.MaxCachedFileNames,
                $"{reader.CachedFileNameCount} cached file names");
        }

#pragma warning disable CS0618 // IMetadataLoader is obsolete for external callers only.
        private sealed class RecordingMetadataLoader : IMetadataLoader
        {
            private readonly EmbeddedResourceMetadataLoader inner = new();
            private readonly System.Collections.Concurrent.ConcurrentQueue<string> requested = new();

            public IReadOnlyCollection<string> RequestedFiles => requested.ToArray();

            public System.IO.Stream? LoadMetadata(string fileName)
            {
                requested.Enqueue(fileName);
                return inner.LoadMetadata(fileName);
            }
        }
#pragma warning restore CS0618

        private static void AssertOverInputs(string what, Func<string, object> call, Type? allowed = null)
        {
            var failures = new List<string>();
            foreach (var input in HostileInputs)
                Record(what, Describe(input), failures, () => call(input), allowed);

            Assert.Empty(failures);
        }

        private static void Record(string what, string input, ICollection<string> failures,
            Func<object> call, Type? allowed)
        {
            try
            {
                call();
            }
            catch (Exception e) when (allowed is null || e.GetType() != allowed)
            {
                failures.Add($"{what}({input}) threw {e.GetType().Name}: {e.Message}");
            }
            catch (Exception)
            {
                // The documented failure for this entry point.
            }
        }

        /// <summary>Renders an input for a failure message without pasting control characters into it.</summary>
        private static string Describe(string input)
        {
            if (input.Length > 40)
                return FormattableString.Invariant($"<{input.Length} chars starting {(int)input[0]:x4}>");

            var text = new System.Text.StringBuilder(input.Length + 2);
            foreach (var c in input)
            {
                if (c is >= ' ' and <= '~')
                    text.Append(c);
                else
                    text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
            }

            return text.ToString();
        }
    }
}
