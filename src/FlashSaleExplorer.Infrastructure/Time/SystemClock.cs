using FlashSaleExplorer.Domain.Common;

namespace FlashSaleExplorer.Infrastructure.Time;

public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
