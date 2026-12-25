namespace PhoneNumbers.Demo;

/// <summary>What each <see cref="PhoneNumberUtil.ValidationResult"/> means, in plain words.</summary>
public static class ValidationResultLabels
{
    public static string For(PhoneNumberUtil.ValidationResult result) => result switch
    {
        PhoneNumberUtil.ValidationResult.IS_POSSIBLE => "Right length",
        PhoneNumberUtil.ValidationResult.IS_POSSIBLE_LOCAL_ONLY => "Local only, area code missing",
        PhoneNumberUtil.ValidationResult.INVALID_COUNTRY_CODE => "No such country code",
        PhoneNumberUtil.ValidationResult.TOO_SHORT => "Too short",
        PhoneNumberUtil.ValidationResult.INVALID_LENGTH => "Wrong length",
        PhoneNumberUtil.ValidationResult.TOO_LONG => "Too long",
        _ => "Unknown"
    };
}
