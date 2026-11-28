using Microsoft.AspNetCore.Identity;

namespace ClothingStoreERP.Infrastructure.Identity;

public sealed class ApplicationUser : IdentityUser
{
    public bool IsActive { get; set; }
}
