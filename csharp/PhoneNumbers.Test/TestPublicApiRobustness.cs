using System;
using System.Collections.Generic;
using System.ComponentModel;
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
            "+1 800 555 0100 ext. 1234",     // parses, with an extension
            "tel:+18005550100;ext=99",       // parses, RFC 3966 with an extension
            "+39 02 1234 5678",              // parses, with an Italian leading zero
            "+55 012 3121286979",            // parses, with a preferred domestic carrier code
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
                foreach (var zeros in new[] { -1, 0, 1, 10, 255, int.MaxValue })
                {
                    var number = PhoneNumber.CreateBuilder().SetCountryCode(39).SetNationalNumber(nationalNumber)
                        .SetItalianLeadingZero(true).SetNumberOfLeadingZeros(zeros).Build();
                    var expected = new string('0', Math.Max(0, Math.Min(zeros, 10)))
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

            // Builders can supply raw input longer than the parser's input limit, too.
            number = number.ToBuilder().SetRawInput("+1" + new string(' ', 10_000) + "6502530000").Build();
            Assert.Equal("00 1 6502530000",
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
        /// The framework hooks added in PhoneNumber.Framework.cs: the TypeConverter is handed raw
        /// strings by configuration binding and model binders, and ToString() runs on whatever came
        /// back from a parse - including in a debugger, where an exception is especially unwelcome.
        /// </summary>
        [Fact]
        public void TypeConverterFailsOnlyWithFormatException()
        {
            var converter = TypeDescriptor.GetConverter(typeof(PhoneNumber));

            AssertOverInputs("TypeConverter.ConvertFrom",
                input => converter.ConvertFrom(input)!, typeof(FormatException));
        }

        [Fact]
        public void ToStringNeverThrowsForAnythingThatParsed()
        {
            var failures = new List<string>();
            var sawExtension = false;
            var sawCountryCodeSource = false;
            var sawLeadingZeros = false;
            var sawCarrierCode = false;
            foreach (var input in HostileInputs)
            {
                PhoneNumber number;
                try
                {
                    number = PhoneUtil.ParseAndKeepRawInput(input, "US");
                }
                catch (NumberParseException)
                {
                    continue;
                }

                sawExtension |= number.HasExtension;
                sawCountryCodeSource |= number.HasCountryCodeSource;
                sawLeadingZeros |= number.HasNumberOfLeadingZeros;
                sawCarrierCode |= number.HasPreferredDomesticCarrierCode;

                Record("ToString", Describe(input), failures, () =>
                {
                    var text = number.ToString();
                    Assert.StartsWith("Country Code: ", text, StringComparison.Ordinal);
                    return text;
                }, null);
            }

            Assert.Empty(failures);
            // Without these the sweep only ever reaches the two unconditional fields, so a throw from
            // one of the optional branches slips through - which is what happened when this test was
            // first written: a ToString() mutated to throw on an extension still passed it.
            Assert.True(sawExtension, "no hostile input parsed into a number with an extension");
            Assert.True(sawCountryCodeSource, "no hostile input parsed into a number with a country code source");
            Assert.True(sawLeadingZeros, "no hostile input parsed into a number with leading zeros");
            Assert.True(sawCarrierCode, "no hostile input parsed into a number with a carrier code");
        }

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
