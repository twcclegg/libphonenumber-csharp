using System.Globalization;
using System.Text;

namespace PhoneNumbers.Demo;

/// <summary>
/// The C# each feature page shows for its own result, with the visitor's input substituted in.
/// Each makes the calls the page itself makes, so pasting one into a project gives what the page
/// shows; change the two together.
/// </summary>
public static class CodeSnippets
{
    public static string Parse(string number, string region) => Lines($"""
        using PhoneNumbers;

        var util = PhoneNumberUtil.GetInstance();
        // Throws NumberParseException when the text is not a phone number.
        var number = util.Parse({Literal(number)}, {Literal(region)});

        var valid = util.IsValidNumber(number);
        var reason = util.IsPossibleNumberWithReason(number);
        var type = util.GetNumberType(number);
        var regionCode = util.GetRegionCodeForNumber(number);
        """);

    public static string Format(string number, string region, string callingFrom) => Lines($"""
        using PhoneNumbers;

        var util = PhoneNumberUtil.GetInstance();
        var number = util.Parse({Literal(number)}, {Literal(region)});

        var e164 = util.Format(number, PhoneNumberFormat.E164);
        var national = util.Format(number, PhoneNumberFormat.NATIONAL);
        var fromAbroad = util.FormatOutOfCountryCallingNumber(number, {Literal(callingFrom)});
        var onMobile = util.FormatNumberForMobileDialing(number, {Literal(callingFrom)}, withFormatting: true);

        // The original format depends on how the number was written, so keep that text.
        var typed = util.ParseAndKeepRawInput({Literal(number)}, {Literal(region)});
        var original = util.FormatInOriginalFormat(typed, {Literal(callingFrom)});
        """);

    public static string AsYouType(string digits, string region) => Lines($"""
        using PhoneNumbers;

        var formatter = PhoneNumberUtil.GetInstance().GetAsYouTypeFormatter({Literal(region)});
        var formatted = "";
        foreach (var digit in {Literal(digits)})
            formatted = formatter.InputDigitAndRememberPosition(digit);

        var caret = formatter.GetRememberedPosition();
        """);

    public static string FindNumbers(string text, string region, PhoneNumberUtil.Leniency leniency) => Lines($$"""
        using PhoneNumbers;

        var util = PhoneNumberUtil.GetInstance();
        var text = {{Literal(text)}};

        foreach (var match in util.FindNumbers(text, {{Literal(region)}}, PhoneNumberUtil.Leniency.{{leniency}}, long.MaxValue))
        {
            var found = match.RawString;
            var e164 = util.Format(match.Number, PhoneNumberFormat.E164);
        }
        """);

    /// <param name="locale">The <see cref="Locale"/> field to look names up in, e.g. <c>English</c>.</param>
    public static string Geocode(string number, string region, string locale) => Lines($"""
        using PhoneNumbers;

        var number = PhoneNumberUtil.GetInstance().Parse({Literal(number)}, {Literal(region)});

        var place = PhoneNumberOfflineGeocoder.GetInstance().GetDescriptionForNumber(number, Locale.{locale});
        var timeZones = PhoneNumberToTimeZonesMapper.GetInstance().GetTimeZonesForNumber(number);
        var carrier = PhoneNumberToCarrierMapper.GetInstance().GetNameForNumber(number, Locale.{locale});
        """);

    public static string ShortNumber(string number, string region) => Lines($"""
        using PhoneNumbers;

        var info = ShortNumberInfo.GetInstance();
        var emergency = info.IsEmergencyNumber({Literal(number)}, {Literal(region)});
        var connects = info.ConnectsToEmergencyNumber({Literal(number)}, {Literal(region)});

        // Throws NumberParseException for a few emergency numbers, such as 003 in Uzbekistan.
        var number = PhoneNumberUtil.GetInstance().Parse({Literal(number)}, {Literal(region)});
        var valid = info.IsValidShortNumberForRegion(number, {Literal(region)});
        var cost = info.GetExpectedCostForRegion(number, {Literal(region)});
        """);

    /// <summary>
    /// <paramref name="value"/> as a C# string literal, quotes included. Anything that would end
    /// the literal or not show on the page (line breaks, control and invisible format characters,
    /// half a surrogate pair) is escaped.
    /// </summary>
    public static string Literal(string value)
    {
        var literal = new StringBuilder(value.Length + 2).Append('"');
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (char.IsSurrogatePair(value, i))
            {
                literal.Append(c).Append(value[++i]);
                continue;
            }

            switch (c)
            {
                case '"': literal.Append("\\\""); break;
                case '\\': literal.Append(@"\\"); break;
                case '\n': literal.Append(@"\n"); break;
                case '\r': literal.Append(@"\r"); break;
                case '\t': literal.Append(@"\t"); break;
                default:
                    if (IsInvisible(c))
                        literal.Append(@"\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                    else
                        literal.Append(c);
                    break;
            }
        }

        return literal.Append('"').ToString();
    }

    private static bool IsInvisible(char c) => char.GetUnicodeCategory(c)
        is UnicodeCategory.Control
        or UnicodeCategory.Format
        or UnicodeCategory.Surrogate
        or UnicodeCategory.LineSeparator
        or UnicodeCategory.ParagraphSeparator;

    // The raw strings above take this file's own line endings, which depend on the checkout.
    private static string Lines(string snippet) => snippet.ReplaceLineEndings("\n");
}
