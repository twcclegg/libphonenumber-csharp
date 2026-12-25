namespace PhoneNumbers.Demo;

/// <summary>What each <see cref="ShortNumberInfo.ShortNumberCost"/> means, in plain words.</summary>
public static class ShortNumberCostLabels
{
    public static string For(ShortNumberInfo.ShortNumberCost cost) => cost switch
    {
        ShortNumberInfo.ShortNumberCost.TOLL_FREE => "Toll Free",
        ShortNumberInfo.ShortNumberCost.STANDARD_RATE => "Standard Rate",
        ShortNumberInfo.ShortNumberCost.PREMIUM_RATE => "Premium Rate",
        _ => "Unknown"
    };
}
