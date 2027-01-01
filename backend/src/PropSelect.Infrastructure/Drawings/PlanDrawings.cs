using System.Text;
using PropSelect.Application.Common;
using PropSelect.Application.Masterplans;
using PropSelect.Domain.Masterplans;
using SkiaSharp;

namespace PropSelect.Infrastructure.Drawings;

/// <summary>
/// Decides by content, never by file name. Images are decoded and encoded again, which drops hidden data
/// such as a camera's location and anything appended to the file. SVGs are rebuilt by <see cref="SvgCleaner"/>.
/// </summary>
internal sealed class PlanDrawings : IPlanDrawings
{
    private const long MaxPixels = 80_000_000;
    private const int MaxSide = 4000, MaxSvgBytes = 5_000_000, LargePhoto = 2400, SmallPhoto = 1200, LogoSide = 800, ThumbnailSide = 900, MaxSmallPhotoBytes = 300_000;
    private static readonly SKSamplingOptions Smooth = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    public PlanDrawing Read(byte[] file) => Read(file, MaxSide, 5, SKColors.White); // Transparent drawings are made for white paper.

    public PlanDrawing ReadLogo(byte[] file) => Read(file, LogoSide, 12, SKColors.Transparent);

    private static PlanDrawing Read(byte[] file, int maxSide, double widest, SKColor background)
    {
        var start = Encoding.UTF8.GetString(file, 0, Math.Min(file.Length, 200)).TrimStart('\uFEFF', ' ', '\r', '\n', '\t');
        if (start.StartsWith("%PDF", StringComparison.Ordinal)) throw Refused("pdf");
        if (!start.StartsWith('<')) return ReadImage(file, maxSide, widest, background);
        if (file.Length > MaxSvgBytes) throw Refused("svgTooLarge");
        var (content, width, height, leftOut) = SvgCleaner.Clean(file);
        return Create(PlanFile.Svg, content, width, height, leftOut, widest);
    }

    internal static InvalidInputException Refused(string code) => new("file", code);

    private static PlanDrawing Create(string type, byte[] content, double width, double height, bool leftOut, double widest)
    {
        if (width / height is var shape && !(shape >= 0.2 && shape <= widest)) throw Refused("tooNarrow");
        var scale = PlanDrawing.LongSide / Math.Max(width, height);
        return new(type, content, (int)Math.Round(width * scale), (int)Math.Round(height * scale), leftOut);
    }

    public Photo ReadPhoto(byte[] file)
    {
        using var large = Decode(file, LargePhoto, SKColors.White);
        if ((double)large.Width / large.Height is not (>= 0.2 and <= 5)) throw Refused("tooNarrow");
        using var small = Shrink(large, SmallPhoto);
        // WhatsApp leaves out preview pictures of more than about 300 KB.
        SKData jpeg = small.Encode(SKEncodedImageFormat.Jpeg, 82);
        for (var quality = 72; jpeg.Size > MaxSmallPhotoBytes && quality >= 42; quality -= 10)
        {
            jpeg.Dispose();
            jpeg = small.Encode(SKEncodedImageFormat.Jpeg, quality);
        }
        using (jpeg)
        using (var webp = large.Encode(SKEncodedImageFormat.Webp, 82))
            return new(jpeg.ToArray(), webp.ToArray(), small.Width, small.Height);
    }

    public byte[] Thumbnail(byte[] picture)
    {
        using var image = Decode(picture, ThumbnailSide, SKColors.White);
        using var encoded = image.Encode(SKEncodedImageFormat.Webp, 80);
        return encoded.ToArray();
    }

    private static SKImage Shrink(SKImage image, int maxSide)
    {
        var scale = Math.Min(1f, (float)maxSide / Math.Max(image.Width, image.Height));
        var size = new SKImageInfo(Math.Max(1, (int)Math.Round(image.Width * scale)), Math.Max(1, (int)Math.Round(image.Height * scale)), SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb());
        using var surface = SKSurface.Create(size);
        surface.Canvas.DrawImage(image, new SKRect(0, 0, size.Width, size.Height), Smooth);
        return surface.Snapshot();
    }

    private static PlanDrawing ReadImage(byte[] file, int maxSide, double widest, SKColor background)
    {
        using var image = Decode(file, maxSide, background);
        using var encoded = image.Encode(SKEncodedImageFormat.Webp, 88);
        return Create(PlanFile.WebP, encoded.ToArray(), image.Width, image.Height, false, widest);
    }

    private static SKImage Decode(byte[] file, int maxSide, SKColor background)
    {
        using var data = SKData.CreateCopy(file);
        using var codec = SKCodec.Create(data);
        if (codec?.EncodedFormat is not (SKEncodedImageFormat.Png or SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Webp)) throw Refused("notImage");
        // The size is known before decoding, so a small file cannot unpack into a huge picture.
        if ((long)codec.Info.Width * codec.Info.Height > MaxPixels) throw Refused("tooManyPixels");

        using var bitmap = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb()));
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success) throw Refused("notImage");

        // Phones store a photo sideways with a note to turn it. The note is lost, so the turn is applied.
        float w = bitmap.Width, h = bitmap.Height;
        var turn = codec.EncodedOrigin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
            _ => SKMatrix.Identity,
        };
        if (turn.ScaleX == 0) (w, h) = (h, w);
        var scale = Math.Min(1, maxSide / Math.Max(w, h));
        using var surface = SKSurface.Create(new SKImageInfo(Math.Max(1, (int)Math.Round(w * scale)), Math.Max(1, (int)Math.Round(h * scale)), SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb()));
        surface.Canvas.Clear(background);
        surface.Canvas.Scale(scale);
        surface.Canvas.Concat(turn);
        using var image = SKImage.FromPixels(bitmap.PeekPixels());
        surface.Canvas.DrawImage(image, 0, 0, Smooth);
        return surface.Snapshot();
    }
}
