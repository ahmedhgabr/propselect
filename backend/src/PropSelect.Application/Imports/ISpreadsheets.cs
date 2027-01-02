namespace PropSelect.Application.Imports;

/// <summary>A cell as the person sees it. Broken means a formula error, or a formula whose result was never saved.</summary>
public readonly record struct SheetCell(string Text, decimal? Number, bool IsBroken)
{
    public bool IsBlank => !IsBroken && Text.Length == 0;
}

public sealed record SheetRow(int Number, IReadOnlyList<SheetCell> Cells);

/// <param name="Name">Sheet name.</param>
/// <param name="Rows">The first row holds the headers.</param>
/// <param name="Widths">Of the columns, for sheets with long texts, which are then wrapped.</param>
public sealed record SheetContent(string Name, IReadOnlyList<IReadOnlyList<object?>> Rows, IReadOnlyList<int>? Widths = null);

public interface ISpreadsheets
{
    /// <summary>Reads the visible sheets. Throws InvalidInputException for a file that is not a usable .xlsx.</summary>
    IReadOnlyList<IReadOnlyList<SheetRow>> Read(Stream file, int maxRows);

    byte[] Write(IReadOnlyList<SheetContent> sheets, bool rightToLeft);
}
