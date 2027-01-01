namespace PropSelect.Application.Masterplans;

/// <param name="Width">Proportions only: the longer side is always <see cref="LongSide"/>.</param>
/// <param name="PartsLeftOut">True when an SVG held something that is not allowed or not supported.</param>
public sealed record PlanDrawing(string ContentType, byte[] Content, int Width, int Height, bool PartsLeftOut)
{
    public const int LongSide = 1600;
}

/// <param name="Width">Pixels of the small version.</param>
public sealed record Photo(byte[] SmallJpeg, byte[] LargeWebP, int Width, int Height);

public interface IPlanDrawings
{
    /// <summary>Rebuilds an uploaded drawing from its safe parts. Throws InvalidInputException if it cannot be used.</summary>
    PlanDrawing Read(byte[] file);

    /// <summary>Like <see cref="Read"/>, but small, possibly wide, and with its transparent parts kept.</summary>
    PlanDrawing ReadLogo(byte[] file);

    /// <summary>Shrinks a picture that <see cref="Read"/> made.</summary>
    byte[] Thumbnail(byte[] picture);

    /// <summary>Makes both sizes of a photo, without the hidden data cameras add. Drawings are refused.</summary>
    Photo ReadPhoto(byte[] file);
}
