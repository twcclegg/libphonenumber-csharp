using Xunit;

namespace PhoneNumbers.Test
{
    /// <summary>
    /// <see cref="AsYouTypeFormatter"/> regressions reproduced with the shipped metadata, for real
    /// regions whose rules reach code paths the synthetic test metadata does not.
    /// </summary>
    public class TestAsYouTypeFormatterRegressions
    {
        private static readonly PhoneNumberUtil PhoneUtil = PhoneNumberUtil.GetInstance();

        /// <remarks>
        /// The shipped-metadata counterpart of upstream's
        /// <c>AsYouTypeFormatterTest.testAYTFAndRememberPositionAfterLateIddExtraction</c>
        /// (google/libphonenumber cf144d0), which needs a CL region that this repository's synthetic
        /// metadata gains only with the next sync. The expected values are what Java returns for the
        /// same input on the same metadata.
        /// </remarks>
        [Fact]
        public void InputDigit_AfterLateIddExtraction_ShouldKeepFormattingAndRememberedPosition()
        {
            var formatter = PhoneUtil.GetAsYouTypeFormatter(RegionCode.SB);

            // Formats as the IDD "01" followed by a NANPA number until that format overflows.
            Assert.Equal("0", formatter.InputDigit('0'));
            Assert.Equal("01", formatter.InputDigit('1'));
            Assert.Equal("01 1 ", formatter.InputDigit('1'));
            Assert.Equal("01 1 4", formatter.InputDigit('4'));
            Assert.Equal("01 1 49", formatter.InputDigit('9'));
            Assert.Equal("01 1 496", formatter.InputDigit('6'));
            Assert.Equal("01 1 496-6", formatter.InputDigit('6'));
            Assert.Equal("01 1 496-60", formatter.InputDigit('0'));
            Assert.Equal("01 1 496-601", formatter.InputDigit('1'));
            Assert.Equal("01 1 496-601-4", formatter.InputDigit('4'));
            Assert.Equal("01 1 496-601-41", formatter.InputDigit('1'));
            Assert.Equal("01 1 496-601-419", formatter.InputDigit('9'));
            Assert.Equal("01 1 496-601-4196", formatter.InputDigit('6'));
            Assert.Equal("01149660141964", formatter.InputDigit('4'));
            // Extracts the IDD "011" and DE's country code "49", and the rest matches a single
            // variable-length DE format at once, without a formatting template being built.
            Assert.Equal("011 49 6601 419643", formatter.InputDigitAndRememberPosition('3'));
            Assert.Equal(18, formatter.GetRememberedPosition());
            // Later digits must keep the formatting and the adjusted remembered position.
            Assert.Equal("011 49 6601 4196431", formatter.InputDigitAndRememberPosition('1'));
            Assert.Equal(19, formatter.GetRememberedPosition());
            Assert.Equal("011 49 6601 41964314", formatter.InputDigit('4'));
            Assert.Equal(19, formatter.GetRememberedPosition());
            Assert.Equal("011 49 6601 419643149", formatter.InputDigit('9'));
            Assert.Equal("011 49 6601 4196431490", formatter.InputDigit('0'));
            Assert.Equal(19, formatter.GetRememberedPosition());
        }
    }
}
