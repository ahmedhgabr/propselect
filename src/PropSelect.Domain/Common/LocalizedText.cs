namespace PropSelect.Domain.Common;

/// <summary>A label stored in both supported languages.</summary>
public sealed record LocalizedText
{
    public const int MaxLength = 200;

    public string En { get; private init; }
    public string Ar { get; private init; }

    public LocalizedText(string en, string ar)
    {
        En = Guard.Text(en, "English text", MaxLength);
        Ar = Guard.Text(ar, "Arabic text", MaxLength);
    }
}
