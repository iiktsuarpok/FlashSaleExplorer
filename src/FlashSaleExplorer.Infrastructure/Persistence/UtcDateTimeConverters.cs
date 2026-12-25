using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FlashSaleExplorer.Infrastructure.Persistence;

/// <summary>
/// Persists UTC DateTime values as fixed-width ISO-8601 UTC strings in SQLite
/// so lexicographical ORDER BY and range comparisons match chronological UTC order.
/// </summary>
public sealed class IsoUtcDateTimeConverter : ValueConverter<DateTime, string>
{
    private const string Format = "yyyy-MM-ddTHH:mm:ss.fffffffZ";

    public IsoUtcDateTimeConverter()
        : base(
            v => Normalize(v).ToString(Format, System.Globalization.CultureInfo.InvariantCulture),
            v => DateTime.ParseExact(
                v,
                Format,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal))
    {
    }

    private static DateTime Normalize(DateTime v) =>
        v.Kind switch
        {
            DateTimeKind.Utc => v,
            DateTimeKind.Local => v.ToUniversalTime(),
            _ => DateTime.SpecifyKind(v, DateTimeKind.Utc)
        };
}

public sealed class NullableIsoUtcDateTimeConverter : ValueConverter<DateTime?, string?>
{
    private const string Format = "yyyy-MM-ddTHH:mm:ss.fffffffZ";

    public NullableIsoUtcDateTimeConverter()
        : base(
            v => v.HasValue
                ? Normalize(v.Value).ToString(Format, System.Globalization.CultureInfo.InvariantCulture)
                : null,
            v => v == null
                ? null
                : DateTime.ParseExact(
                    v,
                    Format,
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal))
    {
    }

    private static DateTime Normalize(DateTime v) =>
        v.Kind switch
        {
            DateTimeKind.Utc => v,
            DateTimeKind.Local => v.ToUniversalTime(),
            _ => DateTime.SpecifyKind(v, DateTimeKind.Utc)
        };
}
