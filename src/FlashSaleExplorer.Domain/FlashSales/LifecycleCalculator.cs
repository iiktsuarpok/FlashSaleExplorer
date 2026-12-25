using FlashSaleExplorer.Domain.Common;

namespace FlashSaleExplorer.Domain.FlashSales;

public sealed record LifecycleCalculationResult(
    LifecycleStatus LifecycleStatus,
    VerificationOutcome? SuggestedVerificationOutcome,
    bool RequiresReview,
    string? Warning);

public static class LifecycleCalculator
{
    /// <summary>
    /// Computes LifecycleStatus using the exact UTC boundary rules in Specification v1.1 §5.2.
    /// </summary>
    public static LifecycleCalculationResult Calculate(
        DateTime? startDateTimeUtc,
        DateTime? endDateTimeUtc,
        DateTime nowUtc,
        bool explicitlyMarkedExpired = false,
        VerificationOutcome currentOutcome = VerificationOutcome.NotVerified)
    {
        var now = IanaTimeZoneHelper.EnsureUtc(nowUtc);
        var start = startDateTimeUtc.HasValue ? IanaTimeZoneHelper.EnsureUtc(startDateTimeUtc.Value) : (DateTime?)null;
        var end = endDateTimeUtc.HasValue ? IanaTimeZoneHelper.EnsureUtc(endDateTimeUtc.Value) : (DateTime?)null;

        if (explicitlyMarkedExpired || currentOutcome == VerificationOutcome.ConfirmedExpired)
        {
            var conflictsWithDates = end.HasValue && now <= end.Value;
            return new LifecycleCalculationResult(
                LifecycleStatus.Expired,
                conflictsWithDates ? VerificationOutcome.NeedsReview : VerificationOutcome.ConfirmedExpired,
                conflictsWithDates,
                conflictsWithDates
                    ? "Sale is explicitly marked expired, but EndDateTimeUtc has not passed yet."
                    : null);
        }

        if (!start.HasValue && !end.HasValue)
        {
            return new LifecycleCalculationResult(LifecycleStatus.Unknown, null, false, null);
        }

        if (start.HasValue && end.HasValue && start.Value > end.Value)
        {
            return new LifecycleCalculationResult(
                LifecycleStatus.Unknown,
                VerificationOutcome.NeedsReview,
                true,
                "Invalid date range: StartDateTimeUtc is later than EndDateTimeUtc.");
        }

        if (start.HasValue && !end.HasValue)
        {
            return now < start.Value
                ? new LifecycleCalculationResult(LifecycleStatus.Upcoming, null, false, null)
                : new LifecycleCalculationResult(LifecycleStatus.Unknown, null, false, null);
        }

        if (!start.HasValue && end.HasValue)
        {
            return now > end.Value
                ? new LifecycleCalculationResult(LifecycleStatus.Expired, VerificationOutcome.DateBasedExpired, false, null)
                : new LifecycleCalculationResult(LifecycleStatus.Unknown, null, false, null);
        }

        // Both start and end are present and start <= end.
        if (now < start!.Value)
        {
            return new LifecycleCalculationResult(LifecycleStatus.Upcoming, null, false, null);
        }

        if (now <= end!.Value)
        {
            return new LifecycleCalculationResult(LifecycleStatus.Active, null, false, null);
        }

        return new LifecycleCalculationResult(LifecycleStatus.Expired, VerificationOutcome.DateBasedExpired, false, null);
    }
}
