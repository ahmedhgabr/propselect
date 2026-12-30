namespace PropSelect.Application.Masterplans;

/// <param name="Width">Proportions only: the longer side is always <see cref="LongSide"/>.</param>
/// <param name="PartsLeftOut">True when an SVG held something that is not allowed or not supported.</param>
public sealed record PlanDrawing(string ContentType, byte[] Content, int Width, int Height, bool PartsLeftOut)
{
    public const int LongSide = 1600;
}

public interface IPlanDrawings
{
    /// <summary>Rebuilds an uploaded drawing from its safe parts. Throws InvalidInputException if it cannot be used.</summary>
    PlanDrawing Read(byte[] file);
}
