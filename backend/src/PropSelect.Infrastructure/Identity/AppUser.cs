using Microsoft.AspNetCore.Identity;

namespace PropSelect.Infrastructure.Identity;

public sealed class AppUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = "";
}
