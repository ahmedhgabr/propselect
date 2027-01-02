namespace PropSelect.Domain.Projects;

/// <summary>What a column of the developer's own file means. Chosen once, and used for every later file with the same heading.</summary>
/// <param name="Heading">Without the differences people don't notice, such as case and spacing.</param>
/// <param name="Field">Name of the unit's field. Empty leaves the column out.</param>
/// <param name="PlanId">Whose price it is, for a payment plan's price.</param>
public sealed record SheetHeading(string Heading, string? Field, Guid? PlanId);
