using FlashSaleExplorer.Domain.FlashSales;

namespace FlashSaleExplorer.Domain.Tests;

public sealed class LifecycleCalculatorTests
{
    private static readonly DateTime Now = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void BothDatesMissing_ReturnsUnknown()
    {
        var result = LifecycleCalculator.Calculate(null, null, Now);

        Assert.Equal(LifecycleStatus.Unknown, result.LifecycleStatus);
        Assert.False(result.RequiresReview);
        Assert.Null(result.SuggestedVerificationOutcome);
    }

    [Fact]
    public void InvalidDateRange_StartAfterEnd_ReturnsUnknownAndFlagsNeedsReview()
    {
        var start = Now.AddDays(2);
        var end = Now.AddDays(1);

        var result = LifecycleCalculator.Calculate(start, end, Now);

        Assert.Equal(LifecycleStatus.Unknown, result.LifecycleStatus);
        Assert.True(result.RequiresReview);
        Assert.Equal(VerificationOutcome.NeedsReview, result.SuggestedVerificationOutcome);
        Assert.NotNull(result.Warning);
    }

    [Fact]
    public void OnlyStartDate_BeforeStart_ReturnsUpcoming()
    {
        var result = LifecycleCalculator.Calculate(Now.AddMinutes(1), null, Now);

        Assert.Equal(LifecycleStatus.Upcoming, result.LifecycleStatus);
        Assert.False(result.RequiresReview);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-60)]
    public void OnlyStartDate_AtOrAfterStart_ReturnsUnknown(int offsetMinutes)
    {
        var result = LifecycleCalculator.Calculate(Now.AddMinutes(offsetMinutes), null, Now);

        Assert.Equal(LifecycleStatus.Unknown, result.LifecycleStatus);
        Assert.False(result.RequiresReview);
    }

    [Fact]
    public void OnlyEndDate_AfterEnd_ReturnsExpiredWithDateBasedExpired()
    {
        var result = LifecycleCalculator.Calculate(null, Now.AddSeconds(-1), Now);

        Assert.Equal(LifecycleStatus.Expired, result.LifecycleStatus);
        Assert.Equal(VerificationOutcome.DateBasedExpired, result.SuggestedVerificationOutcome);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(60)]
    public void OnlyEndDate_AtOrBeforeEnd_ReturnsUnknown(int offsetMinutes)
    {
        var result = LifecycleCalculator.Calculate(null, Now.AddMinutes(offsetMinutes), Now);

        Assert.Equal(LifecycleStatus.Unknown, result.LifecycleStatus);
        Assert.Null(result.SuggestedVerificationOutcome);
    }

    [Fact]
    public void BothDatesValid_StrictlyBeforeStart_ReturnsUpcoming()
    {
        var result = LifecycleCalculator.Calculate(Now.AddSeconds(1), Now.AddDays(1), Now);

        Assert.Equal(LifecycleStatus.Upcoming, result.LifecycleStatus);
    }

    [Theory]
    [InlineData(0, 10)]   // exact start boundary (inclusive)
    [InlineData(-10, 0)]  // exact end boundary (inclusive)
    [InlineData(-10, 10)] // strictly inside
    [InlineData(0, 0)]    // instant sale at exact boundary
    public void BothDatesValid_InclusiveBoundaries_ReturnsActive(int startOffsetMinutes, int endOffsetMinutes)
    {
        var result = LifecycleCalculator.Calculate(
            Now.AddMinutes(startOffsetMinutes),
            Now.AddMinutes(endOffsetMinutes),
            Now);

        Assert.Equal(LifecycleStatus.Active, result.LifecycleStatus);
    }

    [Fact]
    public void BothDatesValid_StrictlyAfterEnd_ReturnsExpiredWithDateBasedExpired()
    {
        var result = LifecycleCalculator.Calculate(Now.AddDays(-2), Now.AddSeconds(-1), Now);

        Assert.Equal(LifecycleStatus.Expired, result.LifecycleStatus);
        Assert.Equal(VerificationOutcome.DateBasedExpired, result.SuggestedVerificationOutcome);
    }

    [Fact]
    public void ExplicitlyExpired_WhenEndDateIsInFuture_OverridesToExpiredAndFlagsNeedsReview()
    {
        var result = LifecycleCalculator.Calculate(
            Now.AddDays(-1),
            Now.AddDays(2),
            Now,
            explicitlyMarkedExpired: true);

        Assert.Equal(LifecycleStatus.Expired, result.LifecycleStatus);
        Assert.True(result.RequiresReview);
        Assert.Equal(VerificationOutcome.NeedsReview, result.SuggestedVerificationOutcome);
        Assert.NotNull(result.Warning);
    }

    [Fact]
    public void ConfirmedExpired_WhenEndDateAlreadyPassed_StaysConfirmedExpiredWithoutConflict()
    {
        var result = LifecycleCalculator.Calculate(
            Now.AddDays(-3),
            Now.AddDays(-1),
            Now,
            currentOutcome: VerificationOutcome.ConfirmedExpired);

        Assert.Equal(LifecycleStatus.Expired, result.LifecycleStatus);
        Assert.False(result.RequiresReview);
        Assert.Equal(VerificationOutcome.ConfirmedExpired, result.SuggestedVerificationOutcome);
    }
}
