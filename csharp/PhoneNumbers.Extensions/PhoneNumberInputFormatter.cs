#nullable enable
using System;
using System.Globalization;
using System.Text;

namespace PhoneNumbers
{
    /// <summary>
    /// Formats the whole text of a phone number input each time it changes, and works out where the
    /// cursor goes. <see cref="AsYouTypeFormatter"/> only accepts one new digit at the end; this also
    /// handles deleting, pasting, editing in the middle and switching region.
    /// </summary>
    public static class PhoneNumberInputFormatter
    {
        // AsYouTypeFormatter ignores everything after this many characters, so formatting a longer
        // input would drop digits. Same value as PhoneNumberUtil.MAX_INPUT_STRING_LENGTH.
        private const int MaxDigits = 250;

        // The punctuation PhoneNumberUtil accepts between digits, less two groups: spaces and invisible
        // characters, which IsSeparator recognises by category, and "x", which starts an extension.
        private static readonly char[] Punctuation =
            "-\u2010\u2011\u2012\u2013\u2014\u2015\u2212\u30FC\uFF0D.\uFF0E/\uFF0F~\u2053\u223C\uFF5E()\uFF08\uFF09[]\uFF3B\uFF3D".ToCharArray();

        /// <summary>
        /// Formats the text of a phone number input. Call it after every change to the text or to the
        /// selected region, with the text and cursor as the input now has them, then put the result
        /// back into the input.
        /// </summary>
        /// <param name="text">
        /// The input's whole text, with or without formatting. <see langword="null"/> is treated as empty.
        /// </param>
        /// <param name="cursorPosition">
        /// The cursor position in <paramref name="text"/>, as the number of characters before it. A
        /// position outside the text is moved to the nearest end.
        /// </param>
        /// <param name="regionCode">
        /// The region whose format applies to a number typed without a country calling code, e.g.
        /// <c>"GB"</c>. If it is <see langword="null"/> or not a supported region, only numbers starting
        /// with <c>+</c> are formatted.
        /// </param>
        /// <returns>The formatted text and the new cursor position.</returns>
        /// <remarks>
        /// <para>
        /// The cursor stays directly after the digit it followed. Backspacing over a space or bracket
        /// therefore moves the cursor back to the previous digit, and the next backspace deletes that
        /// digit. The Delete key cannot delete forwards past a space or bracket in the same way, because
        /// it leaves the same text and cursor as a backspace does.
        /// </para>
        /// <para>
        /// Digits are never added, removed or reordered. Existing spaces and punctuation are replaced,
        /// the result never ends in a separator, and digits in other scripts become ASCII digits.
        /// </para>
        /// <para>
        /// Text that is more than a number is returned unchanged rather than losing what was typed:
        /// letters (including extensions such as <c>x123</c>), <c>*</c>, <c>#</c>, a <c>+</c> after the
        /// first digit, or more than 250 digits.
        /// </para>
        /// </remarks>
        public static FormattedPhoneNumberInput Format(string? text, int cursorPosition, string? regionCode)
        {
            text ??= "";
            cursorPosition = Math.Max(0, Math.Min(cursorPosition, text.Length));

            var digits = new StringBuilder();
            var digitsBeforeCursor = 0;
            for (var i = 0; i < text.Length; i++)
            {
                if (IsSeparator(text[i]))
                    continue;

                var digit = ToDigitOrLeadingPlus(text[i], isFirst: digits.Length == 0);
                if (digit == null || digits.Length == MaxDigits)
                    return new FormattedPhoneNumberInput(text, cursorPosition);

                digits.Append(digit.Value);
                if (i < cursorPosition)
                    digitsBeforeCursor++;
            }

            var formatted = FormatDigits(digits, regionCode);
            return new FormattedPhoneNumberInput(formatted, PositionAfterDigit(formatted, digitsBeforeCursor));
        }

        private static string FormatDigits(StringBuilder digits, string? regionCode)
        {
            var formatter = PhoneNumberUtil.GetInstance().GetAsYouTypeFormatter(regionCode!);
            var formatted = "";
            for (var i = 0; i < digits.Length; i++)
                formatted = formatter.InputDigit(digits[i]);

            // The formatter puts a space after a calling code before the next digit is typed ("+44 ").
            // Without it, a cursor at the end of the text always follows a digit.
            return formatted.TrimEnd(' ');
        }

        // The digits and any leading plus come out of the formatter in the order they went in, so the
        // nth one marks the same place in the formatted text as in the original.
        private static int PositionAfterDigit(string formatted, int count)
        {
            var position = 0;
            while (count > 0 && position < formatted.Length)
            {
                if (!IsSeparator(formatted[position]))
                    count--;
                position++;
            }
            return position;
        }

        // Returns null for a character that has no place in a plain number.
        private static char? ToDigitOrLeadingPlus(char c, bool isFirst)
        {
            if (c is '+' or '\uFF0B')
                return isFirst ? '+' : (char?)null;

            var value = CharUnicodeInfo.GetDecimalDigitValue(c);
            return value < 0 ? (char?)null : (char)('0' + value);
        }

        // The Format category covers the invisible direction marks that come along when a number is
        // copied from a contacts app or a web page.
        private static bool IsSeparator(char c)
            => char.IsWhiteSpace(c)
                || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.Format
                || Array.IndexOf(Punctuation, c) >= 0;
    }
}
