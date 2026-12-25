using PhoneNumbers.Demo;
using Xunit;

namespace PhoneNumbers.Demo.Tests;

public class ResultLabelsTests
{
    [Fact]
    public void every_validation_result_has_its_own_plain_label()
    {
        var labels = Enum.GetValues<PhoneNumberUtil.ValidationResult>().Select(ValidationResultLabels.For).ToList();

        Assert.DoesNotContain("Unknown", labels);
        Assert.Equal(labels.Count, labels.Distinct().Count());
    }

    [Fact]
    public void only_an_unknown_cost_is_labelled_unknown()
    {
        var unknown = Enum.GetValues<ShortNumberInfo.ShortNumberCost>().Where(c => ShortNumberCostLabels.For(c) == "Unknown");

        Assert.Equal(new[] { ShortNumberInfo.ShortNumberCost.UNKNOWN_COST }, unknown);
    }
}
