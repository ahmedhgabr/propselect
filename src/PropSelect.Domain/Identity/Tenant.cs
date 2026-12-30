using PropSelect.Domain.Common;

namespace PropSelect.Domain.Identity;

public sealed class Tenant
{
    private Tenant() { }

    public Tenant(string name, string slug)
    {
        Name = Guard.Text(name, "Name", 200);
        Slug = Guard.Code(slug, "Slug").ToLowerInvariant();
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = null!;
    public string Slug { get; private set; } = null!;
    public bool IsActive { get; private set; } = true;
}
