using PropSelect.Domain.Common;

namespace PropSelect.Domain.Inventory;

/// <summary>Reserved is shown to buyers but does not lock anything. NotForSale is never public.</summary>
public enum UnitStatus { Available, Reserved, Sold, NotForSale }

/// <summary>How complete the home is when it is handed over.</summary>
public enum Finishing { CoreAndShell, SemiFinished, FullyFinished }

public sealed class Unit : IAudited
{
    private Unit() { }

    public Unit(Guid tenantId, Guid projectId, Guid buildingId, Guid? floorId, Guid unitTypeId, string number,
        decimal area, int bedrooms, int bathrooms, decimal? price, UnitStatus status, DateTime updatedAtUtc)
    {
        TenantId = tenantId;
        ProjectId = projectId;
        BuildingId = buildingId;
        Update(floorId, unitTypeId, number, area, bedrooms, bathrooms, updatedAtUtc);
        ChangeOffer(price, status, updatedAtUtc);
    }

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    /// <summary>The building's project, kept here so the database can refuse another project's unit type.</summary>
    public Guid ProjectId { get; private set; }
    public Guid BuildingId { get; private set; }
    /// <summary>Empty for villas and other homes that are not on a floor.</summary>
    public Guid? FloorId { get; private set; }
    public Guid UnitTypeId { get; private set; }
    public string Number { get; private set; } = null!;
    public decimal Area { get; private set; }
    public int Bedrooms { get; private set; }
    public int Bathrooms { get; private set; }
    /// <summary>Empty means the price is given on request.</summary>
    public decimal? Price { get; private set; }
    public UnitStatus Status { get; private set; }
    /// <summary>Empty hides it from buyers.</summary>
    public Finishing? Finishing { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public string AuditLabel => Number;

    public void Update(Guid? floorId, Guid unitTypeId, string number, decimal area, int bedrooms, int bathrooms, DateTime updatedAtUtc)
    {
        if (area <= 0) throw new DomainException("Area must be positive.");
        if (bedrooms < 0 || bathrooms < 0) throw new DomainException("Room counts cannot be negative.");
        FloorId = floorId;
        UnitTypeId = unitTypeId;
        Number = Guard.Code(number, "Unit number");
        Area = area;
        Bedrooms = bedrooms;
        Bathrooms = bathrooms;
        UpdatedAt = updatedAtUtc;
    }

    public void SetFinishing(Finishing? finishing) => Finishing = finishing;

    /// <summary>The part of a unit that sales staff change day to day.</summary>
    public void ChangeOffer(decimal? price, UnitStatus status, DateTime updatedAtUtc)
    {
        if (price is <= 0) throw new DomainException("Price must be positive.");
        Price = price;
        Status = status;
        UpdatedAt = updatedAtUtc;
    }
}
