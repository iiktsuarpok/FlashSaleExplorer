namespace FlashSaleExplorer.Domain.Common;

public interface IClock
{
    DateTime UtcNow { get; }
}
