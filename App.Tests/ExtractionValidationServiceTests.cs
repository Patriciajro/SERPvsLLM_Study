using App.Core.Services;

namespace App.Tests;

public sealed class ExtractionValidationServiceTests
{
    [Theory]
    [InlineData(20, 20, 20, true)]
    [InlineData(25, 20, 20, true)]
    [InlineData(19, 20, 20, false)]
    [InlineData(20, 15, 22, false)]
    [InlineData(22, 15, 22, true)]
    public void Validate_RespectsMaxThreshold(int actual, int adapterMin, int queryTarget, bool expected)
    {
        var service = new ExtractionValidationService();

        var result = service.Validate(actual, adapterMin, queryTarget);

        Assert.Equal(expected, result.Passed);
    }

    [Fact]
    public void Validate_Passes_WhenNoMinimumConfigured()
    {
        var service = new ExtractionValidationService();

        var result = service.Validate(actualCount: 0, adapterExpectedMinLinks: 0, queryTargetResults: 0);

        Assert.True(result.Passed);
        Assert.Contains("No extraction minimum", result.Message, StringComparison.OrdinalIgnoreCase);
    }
}
