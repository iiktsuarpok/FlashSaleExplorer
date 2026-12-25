using Microsoft.AspNetCore.Identity;

namespace FlashSaleExplorer.Infrastructure.Identity;

public sealed class ApplicationUser : IdentityUser
{
    public DateTime CreatedAtUtc { get; set; }
}
