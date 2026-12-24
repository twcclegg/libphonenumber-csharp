#nullable enable
namespace PhoneNumbers
{
    /// <summary>
    /// What a phone number input should show after an edit, and where its cursor belongs. Returned by
    /// <see cref="PhoneNumberInputFormatter.Format"/>.
    /// </summary>
    public sealed class FormattedPhoneNumberInput
    {
        internal FormattedPhoneNumberInput(string text, int cursorPosition)
        {
            Text = text;
            CursorPosition = cursorPosition;
        }

        /// <summary>The text to show in the input.</summary>
        public string Text { get; }

        /// <summary>
        /// The cursor position in <see cref="Text"/>, as the number of characters before it: 0 is the
        /// start and the length of <see cref="Text"/> is the end.
        /// </summary>
        public int CursorPosition { get; }

        /// <summary>
        /// Splits the result, as in
        /// <c>var (text, cursor) = PhoneNumberInputFormatter.Format(input, cursorPosition, "US");</c>
        /// </summary>
        /// <param name="text">Receives <see cref="Text"/>.</param>
        /// <param name="cursorPosition">Receives <see cref="CursorPosition"/>.</param>
        public void Deconstruct(out string text, out int cursorPosition)
        {
            text = Text;
            cursorPosition = CursorPosition;
        }
    }
}
