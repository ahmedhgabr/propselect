namespace PropSelect.Application.Crm;

public sealed record SourceModel(string Name, string Label);

public sealed record SourceValue(string Value, string Label);

/// <param name="Type">As Odoo names it, such as char, selection or many2one.</param>
/// <param name="Options">The choices of a selection field. Empty for other types.</param>
public sealed record SourceField(string Name, string Label, string Type, IReadOnlyList<SourceValue> Options);

/// <summary>A value as it is stored and as people read it. They differ for choices and linked records.</summary>
public sealed record RecordValue(string Value, string Label, decimal? Number);

/// <summary>Reads lists of records from a workspace's Odoo. Nothing here changes anything there.</summary>
public interface IUnitRecords
{
    Task<IReadOnlyList<SourceModel>> ListModelsAsync(CrmAccess access, CancellationToken ct);

    Task<IReadOnlyList<SourceField>> ListFieldsAsync(CrmAccess access, string model, CancellationToken ct);

    /// <summary>One dictionary for each record, by field name, without empty values. Throws when there are more than <paramref name="max"/>.</summary>
    Task<IReadOnlyList<IReadOnlyDictionary<string, RecordValue>>> ReadAsync(CrmAccess access, string model, IReadOnlyCollection<SourceField> fields, (SourceField Field, string Value)? filter, int max, CancellationToken ct);
}
