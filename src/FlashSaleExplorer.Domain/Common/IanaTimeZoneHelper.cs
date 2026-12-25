namespace FlashSaleExplorer.Domain.Common;

public sealed record LocalToUtcResult(
    DateTime? UtcDateTime,
    bool IsInvalid,
    bool IsAmbiguous,
    string? Error)
{
    public bool Succeeded => UtcDateTime.HasValue && Error is null;

    public static LocalToUtcResult Ok(DateTime utc) =>
        new(DateTime.SpecifyKind(utc, DateTimeKind.Utc), false, false, null);

    public static LocalToUtcResult InvalidTimeZone(string timeZoneId) =>
        new(null, true, false, $"Unknown time zone identifier '{timeZoneId}'.");

    public static LocalToUtcResult InvalidLocalTime(string timeZoneId) =>
        new(null, true, false, $"Local time does not exist in time zone '{timeZoneId}' due to a DST transition.");

    public static LocalToUtcResult AmbiguousLocalTime(string timeZoneId) =>
        new(null, false, true, $"Local time is ambiguous in time zone '{timeZoneId}' due to a DST fallback transition.");
}

public static class IanaTimeZoneHelper
{
    public const string DefaultQuebecTimeZone = "America/Toronto";

    public static bool IsValidTimeZone(string? ianaTimeZoneId)
    {
        if (string.IsNullOrWhiteSpace(ianaTimeZoneId))
        {
            return false;
        }

        return TryFindTimeZone(ianaTimeZoneId.Trim(), out _);
    }

    public static LocalToUtcResult ConvertLocalToUtc(DateTime localWallClock, string ianaTimeZoneId)
    {
        if (string.IsNullOrWhiteSpace(ianaTimeZoneId) || !TryFindTimeZone(ianaTimeZoneId.Trim(), out var tz))
        {
            return LocalToUtcResult.InvalidTimeZone(ianaTimeZoneId ?? string.Empty);
        }

        var unspecified = DateTime.SpecifyKind(localWallClock, DateTimeKind.Unspecified);

        if (tz.IsInvalidTime(unspecified))
        {
            return LocalToUtcResult.InvalidLocalTime(ianaTimeZoneId.Trim());
        }

        if (tz.IsAmbiguousTime(unspecified))
        {
            return LocalToUtcResult.AmbiguousLocalTime(ianaTimeZoneId.Trim());
        }

        var utc = TimeZoneInfo.ConvertTimeToUtc(unspecified, tz);
        return LocalToUtcResult.Ok(utc);
    }

    public static DateTime EnsureUtc(DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

    private static bool TryFindTimeZone(string id, out TimeZoneInfo tz)
    {
        try
        {
            tz = TimeZoneInfo.FindSystemTimeZoneById(id);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            tz = TimeZoneInfo.Utc;
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            tz = TimeZoneInfo.Utc;
            return false;
        }
    }
}
