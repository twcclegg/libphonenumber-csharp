using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;

namespace PhoneNumbers.Extensions.Test
{
    /// <summary>
    /// In these tests a <c>|</c> marks the cursor, so <c>"(650) 2|53"</c> is the text "(650) 253" with
    /// the cursor after the 2.
    /// </summary>
    public class TestPhoneNumberInputFormatter
    {
        private static readonly PhoneNumberUtil Util = PhoneNumberUtil.GetInstance();

        [Theory]
        [InlineData("US", "6502532222", "6|", "65|", "650|", "650-2|", "650-25|", "650-253|", "650-2532|", "(650) 253-22|", "(650) 253-222|", "(650) 253-2222|")]
        [InlineData("US", "16502", "1|", "16|", "1 65|", "1 (650|", "1 (650) 2|")]
        [InlineData("GB", "02079460958", "0|", "02|", "020|", "020 7|", "020 79|", "020 794|", "020 7946|", "020 7946 0|", "020 7946 09|", "020 7946 095|", "020 7946 0958|")]
        [InlineData("US", "+442079", "+|", "+4|", "+44|", "+44 2|", "+44 20|", "+44 20 7|", "+44 20 79|")]
        [InlineData("US", "0114420", "0|", "01|", "011|", "011 4|", "011 44|", "011 44 2|", "011 44 20|")]
        public void FormatsAsEachDigitIsTyped(string region, string typed, params string[] expected)
        {
            var steps = new List<string>();
            var input = "|";
            foreach (var c in typed)
            {
                input = Type(input, c.ToString(), region);
                steps.Add(input);
            }

            Assert.Equal(expected, steps);
        }

        [Fact]
        public void TypingGivesWhatTheAsYouTypeFormatterGivesInEveryRegion()
        {
            foreach (var (region, digits) in ExampleNumbers())
            {
                var formatter = Util.GetAsYouTypeFormatter(region);
                var input = "|";
                foreach (var c in digits)
                {
                    input = Type(input, c.ToString(), region);

                    Assert.Equal(formatter.InputDigit(c).TrimEnd() + "|", input);
                }
            }
        }

        [Theory]
        [InlineData("(650) 253-2222|", "(650) 253-222|")]
        [InlineData("(650) 253-22|", "650-2532|")] // back to the format for a number without an area code
        [InlineData("(650) 2|53-2222", "(650|) 532-222")]
        [InlineData("(6|50) 253-2222", "|(502) 532-222")]
        [InlineData("6|", "|")]
        [InlineData("|(650) 253-2222", "|(650) 253-2222")]
        public void BackspaceDeletesTheDigitBeforeTheCursor(string before, string after)
        {
            Assert.Equal(after, Backspace(before, "US"));
        }

        [Fact]
        public void BackspaceOverASeparatorMovesToTheDigitBeforeIt()
        {
            var input = Backspace("(650) |253-2222", "US");
            Assert.Equal("(650|) 253-2222", input);

            input = Backspace(input, "US");
            Assert.Equal("(65|2) 532-222", input);
        }

        [Fact]
        public void HoldingBackspaceNeverSticksInAnyRegion()
        {
            foreach (var (region, digits) in ExampleNumbers())
            {
                var formatted = PhoneNumberInputFormatter.Format(digits, digits.Length, region).Text;
                for (var start = 0; start <= formatted.Length; start++)
                {
                    var digitsAfter = Significant(formatted.Substring(start));
                    var input = formatted.Insert(start, "|");
                    // At worst one press for each character that was before the cursor.
                    for (var press = 0; press < start; press++)
                        input = Backspace(input, region);

                    Assert.StartsWith("|", input, StringComparison.Ordinal);
                    Assert.Equal(digitsAfter, Significant(input));
                }
            }
        }

        [Fact]
        public void BackspaceAtTheEndAlwaysDeletesADigit()
        {
            // A calling code is followed by a space only once there is a digit after it, so backspace
            // never has just a space to delete.
            var input = "+44 2|";
            input = Backspace(input, "US");
            Assert.Equal("+44|", input);
            input = Backspace(input, "US");
            Assert.Equal("+4|", input);
        }

        [Theory]
        [InlineData("(650) |253-222", "9", "(650) 9|25-3222")]
        [InlineData("(650|) 253-222", "9", "(650) 9|25-3222")]
        [InlineData("|(650) 253-222", "9", "(9|65) 025-3222")]
        [InlineData("(|650) 253-222", "9", "(9|65) 025-3222")]
        [InlineData("|020 7946 0958", "+", "+|02079460958")]
        public void KeepsTheCursorAfterADigitTypedInTheMiddle(string before, string typed, string after)
        {
            Assert.Equal(after, Type(before, typed, "US"));
        }

        [Theory]
        [InlineData("|", "6502532222", "(650) 253-2222|")]
        [InlineData("|", "650.253.2222", "(650) 253-2222|")]
        [InlineData("|", "  650 253 2222\r\n", "(650) 253-2222|")]
        [InlineData("|", "+44 20 7946 0958", "+44 20 7946 0958|")]
        [InlineData("|", "(+44) 20-7946-0958", "+44 20 7946 0958|")]
        [InlineData("|", "\u202A+1\u00A0650\u2011253\u20112222\u202C", "+1 650-253-2222|")] // as copied from a contacts app
        [InlineData("(650) |22", "253-22", "(650) 253-22|22")]
        public void FormatsPastedText(string before, string pasted, string after)
        {
            Assert.Equal(after, Type(before, pasted, "US"));
        }

        [Fact]
        public void IgnoresEverySeparatorTheLibraryAcceptsInANumber()
        {
            // PhoneNumberUtil.VALID_PUNCTUATION without its "x".
            const string separators = "-\u2010\u2011\u2012\u2013\u2014\u2015\u2212\u30FC\uFF0D\uFF0E\uFF0F \u00A0\u00AD\u200B\u2060\u3000()\uFF08\uFF09\uFF3B\uFF3D.[]/~\u2053\u223C\uFF5E";

            foreach (var separator in separators)
                Assert.Equal("(650) 253|-2222", Format($"650{separator}253|{separator}2222", "US"));
        }

        [Theory]
        [InlineData("(020) 794-60|958", "GB", "020 7946 0|958")]
        [InlineData("(012) 345|-6789", "FR", "01 23 45| 67 89")]
        [InlineData("020 7946 0|958", "FR", "02079460|958")] // too long for a French number
        [InlineData("+44 20 79|46 0958", "FR", "+44 20 79|46 0958")] // the calling code outranks the region
        public void ReformatsWhenTheRegionChanges(string before, string newRegion, string after)
        {
            Assert.Equal(after, Format(before, newRegion));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("ZZ")]
        [InlineData("001")]
        [InlineData("not a region")]
        public void WithoutARegionOnlyInternationalNumbersAreFormatted(string? region)
        {
            Assert.Equal("6502532222|", Format("(650) 253-2222|", region));
            Assert.Equal("+1 650-253-2222|", Format("+16502532222|", region));
        }

        [Theory]
        [InlineData("(650) 253-2222 ext. 1|2")]
        [InlineData("(650) 253-2222x|")]
        [InlineData("1-800-FLO|WERS")]
        [InlineData("*67 650|2532222")]
        [InlineData("#31#|6502532222")]
        [InlineData("650|2532222,1")]
        [InlineData("650|+2532222")]
        [InlineData("(650) 253+|2222")]
        [InlineData("++1650|2532222")]
        [InlineData("tel:+16502532222|")]
        [InlineData("650\uD835\uDFCE|")] // a mathematical digit, which takes two chars
        public void ReturnsTextThatIsNotJustANumberUnchanged(string input)
        {
            Assert.Equal(input, Format(input, "US"));
        }

        [Fact]
        public void FormatsAgainOnceAStrayCharacterIsDeleted()
        {
            var input = Type("(650) 253-22|22", "q", "US");
            Assert.Equal("(650) 253-22q|22", input);

            Assert.Equal("(650) 253-22|22", Backspace(input, "US"));
        }

        [Theory]
        [InlineData("\u0666\u0665\u0660\u0662\u0665\u0663|\u0662\u0662\u0662\u0662")] // Arabic-Indic
        [InlineData("\uFF16\uFF15\uFF10\uFF12\uFF15\uFF13|\uFF12\uFF12\uFF12\uFF12")] // full-width
        public void ConvertsDigitsInOtherScriptsToAscii(string input)
        {
            Assert.Equal("(650) 253|-2222", Format(input, "US"));
        }

        [Fact]
        public void ConvertsDigitsInOtherScriptsFromTheFirstOne()
        {
            Assert.Equal("6|", Format("\u0666|", "US"));
            Assert.Equal("+1|", Format("\uFF0B\uFF11|", "US"));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        [InlineData("()")]
        public void TextWithNoDigitsBecomesEmpty(string? text)
        {
            var (formatted, cursor) = PhoneNumberInputFormatter.Format(text, 1, "US");

            Assert.Equal("", formatted);
            Assert.Equal(0, cursor);
        }

        [Theory]
        [InlineData(int.MinValue, 0)]
        [InlineData(-1, 0)]
        [InlineData(11, 14)]
        [InlineData(int.MaxValue, 14)]
        public void MovesACursorOutsideTheTextToTheNearestEnd(int cursor, int expected)
        {
            Assert.Equal(expected, PhoneNumberInputFormatter.Format("6502532222", cursor, "US").CursorPosition);
        }

        [Theory]
        [InlineData(-1, 0)]
        [InlineData(5, 4)]
        public void MovesACursorOutsideUnchangedTextToTheNearestEnd(int cursor, int expected)
        {
            Assert.Equal(expected, PhoneNumberInputFormatter.Format("12ab", cursor, "US").CursorPosition);
        }

        [Fact]
        public void KeepsEveryDigitOfALongInput()
        {
            var longest = new string('6', 250);
            Assert.Equal(longest + "|", Format(longest.Insert(100, " ") + "|", "US"));

            // One more than AsYouTypeFormatter takes, so not even the space is touched.
            var tooLong = longest.Insert(100, " ") + "6|";
            Assert.Equal(tooLong, Format(tooLong, "US"));
        }

#pragma warning disable CA5394 // Random is not used for security here
        [Fact]
        public void KeepsTheDigitsAndTheCursorsPlaceAmongThemForAnyNumber()
        {
            var random = new Random(42);
            foreach (var region in Util.GetSupportedRegions().OrderBy(code => code, StringComparer.Ordinal))
            {
                for (var n = 0; n < 40; n++)
                {
                    var text = RandomNumber(random, n % 2 == 0 ? "+" : "");
                    var cursor = random.Next(text.Length + 1);

                    var (formatted, newCursor) = PhoneNumberInputFormatter.Format(text, cursor, region);

                    Assert.Equal(Significant(text), Significant(formatted));
                    Assert.Equal(Significant(text.Substring(0, cursor)), Significant(formatted.Substring(0, newCursor)));
                    Assert.True(newCursor == 0 || IsSignificant(formatted[newCursor - 1]));
                    Assert.True(IsSignificant(formatted[formatted.Length - 1]));

                    // Putting the result back into the input can raise another change event.
                    var (again, cursorAgain) = PhoneNumberInputFormatter.Format(formatted, newCursor, region);
                    Assert.Equal(formatted, again);
                    Assert.Equal(newCursor, cursorAgain);
                }
            }
        }

        private static string RandomNumber(Random random, string prefix)
        {
            const string separators = " -.()/\u00A0";
            var text = new StringBuilder(prefix);
            for (var length = random.Next(1, 25); length > 0; length--)
            {
                if (random.Next(4) == 0)
                    text.Append(separators[random.Next(separators.Length)]);
                text.Append((char)('0' + random.Next(10)));
            }
            return text.ToString();
        }
#pragma warning restore CA5394

        [Fact]
        public void HostileTextNeverThrows()
        {
            // A Fact over an array, not a Theory: lone surrogates and NUL do not survive xunit's
            // serialisation of theory arguments.
            string[] hostile =
            [
                "\0", "\uD800", "\uDC00", "\uD83D\uDE00", "\uFFFF", "\u200E\u200F", "+", "\uFF0B", "+ +", "+0", "+999",
                "0", "00", "000000000000000000", "٠", "²", "½", "\u0967\u0968", "x", "-", "\r\n", "\t",
                new string('+', 1000), new string('9', 1000), new string('(', 100_000), new string('a', 100_000),
            ];

            foreach (var text in hostile)
            {
                foreach (var region in new[] { "US", "GB", "IT", "AR", "", null })
                {
                    foreach (var cursor in new[] { 0, 1, text.Length })
                    {
                        var (formatted, newCursor) = PhoneNumberInputFormatter.Format(text, cursor, region);

                        Assert.InRange(newCursor, 0, formatted.Length);
                    }
                }
            }
        }

        // One number in national and one in international format for each region, digits and plus only.
        private static IEnumerable<(string Region, string Digits)> ExampleNumbers()
        {
            foreach (var region in Util.GetSupportedRegions().OrderBy(code => code, StringComparer.Ordinal))
            {
                var number = Util.GetExampleNumber(region);
                Assert.NotNull(number);
                yield return (region, Significant(Util.Format(number, PhoneNumberFormat.NATIONAL)));
                yield return (region, Util.Format(number, PhoneNumberFormat.E164));
            }
        }

        private static string Type(string input, string typed, string? region)
            => Format(input.Replace("|", typed + "|", StringComparison.Ordinal), region);

        private static string Backspace(string input, string? region)
        {
            var cursor = input.IndexOf('|', StringComparison.Ordinal);
            return Format(cursor == 0 ? input : input.Remove(cursor - 1, 1), region);
        }

        private static string Format(string input, string? region)
        {
            var cursor = input.IndexOf('|', StringComparison.Ordinal);
            var (text, newCursor) = PhoneNumberInputFormatter.Format(input.Remove(cursor, 1), cursor, region);
            return text.Insert(newCursor, "|");
        }

        private static string Significant(string text) => string.Concat(text.Where(IsSignificant));

        private static bool IsSignificant(char c) => c == '+' || char.IsDigit(c);
    }
}
