using SkiaSharp;

namespace Marketplace.Api.Infrastructure.Storage;

// Every uploaded picture goes through here before it is stored or sent to the AI:
//   1. The real type is read from the first bytes ("magic numbers"). The browser's Content-Type and
//      file name are ignored: both are easy to fake, and an .html file stored as an "image" would let
//      someone host scripts on our domain.
//   2. The size in pixels is read from the header. A tiny file can claim to be 30,000 x 30,000 pixels
//      (a "decompression bomb") and decoding it would need gigabytes of memory, so it is refused first.
//   3. The picture is decoded, turned upright (phones store the rotation as a flag), shrunk and saved
//      as a fresh JPEG. That drops all metadata, including the GPS position phones put into photos,
//      and anything else hidden in the file. Damaged files fail to decode and are refused.
public static class ImageProcessor
{
    public const long MaxUploadBytes = 5 * 1024 * 1024;

    // The longest side of the stored picture.
    public const int AdPhotoSide = 1600;
    public const int AvatarSide = 512;
    public const int AiPhotoSide = 1024; // enough for the model, and faster

    // Above this the picture is refused without decoding it. 50 MP covers every phone camera.
    private const long MaxPixels = 50_000_000;

    // What may be decoded at once. JPEGs are decoded at a reduced size, so a 50 MP photo fits;
    // PNGs cannot be, so a PNG over this is refused. 24 MP = about 100 MB of memory.
    private const long MaxDecodedPixels = 24_000_000;

    // Decoding is heavy on memory and CPU, so only a few images are processed at the same time.
    // Other requests wait for their turn.
    private static readonly SemaphoreSlim Gate = new(2);

    public const string ContentType = "image/jpeg";
    public const string Extension = ".jpg";

    private const int JpegQuality = 82;

    public sealed record ImageKind(string ContentType, string Extension);

    public static readonly ImageKind Jpeg = new("image/jpeg", ".jpg");
    public static readonly ImageKind Png = new("image/png", ".png");
    public static readonly ImageKind Webp = new("image/webp", ".webp");

    public static ImageKind? Detect(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return Jpeg;
        }

        if (header.Length >= 8 && header[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return Png;
        }

        if (header.Length >= 12 && header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8))
        {
            return Webp;
        }

        return null;
    }

    // Reads an upload and returns it as a clean JPEG (see the top of this file), or an error message.
    public static async Task<(byte[]? Jpeg, string? Error)> ReadAsync(IFormFile? file, int maxSide, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return (null, "The file is empty.");
        }

        if (file.Length > MaxUploadBytes)
        {
            return (null, "Images can be at most 5 MB.");
        }

        using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, ct);

        return await ProcessAsync(buffer.ToArray(), maxSide, ct);
    }

    public static async Task<(byte[]? Jpeg, string? Error)> ProcessAsync(byte[] bytes, int maxSide, CancellationToken ct)
    {
        if (Detect(bytes) is null)
        {
            return (null, "Only JPEG, PNG and WebP images are allowed.");
        }

        await Gate.WaitAsync(ct);

        try
        {
            return Process(bytes, maxSide);
        }
        finally
        {
            Gate.Release();
        }
    }

    private static (byte[]? Jpeg, string? Error) Process(byte[] bytes, int maxSide)
    {
        const string damaged = "The image could not be read. It may be damaged.";

        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);

        if (codec is null)
        {
            return (null, damaged);
        }

        if ((long)codec.Info.Width * codec.Info.Height > MaxPixels)
        {
            return (null, "This image is too large. Please use a photo of at most 50 megapixels.");
        }

        // The final size: the longest side at most maxSide, never enlarged.
        float scale = Math.Min(1f, (float)maxSide / Math.Max(codec.Info.Width, codec.Info.Height));
        var target = new SKSizeI(Math.Max(1, (int)Math.Round(codec.Info.Width * scale)), Math.Max(1, (int)Math.Round(codec.Info.Height * scale)));

        SKSizeI decodeSize = SmallestDecodeSize(codec, target);

        if ((long)decodeSize.Width * decodeSize.Height > MaxDecodedPixels)
        {
            return (null, "This image is too large. Please use a smaller photo.");
        }

        var decodeInfo = new SKImageInfo(decodeSize.Width, decodeSize.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var decoded = new SKBitmap(decodeInfo);

        if (codec.GetPixels(decodeInfo, decoded.GetPixels()) != SKCodecResult.Success)
        {
            return (null, damaged);
        }

        using var upright = DrawUpright(decoded, target, codec.EncodedOrigin);
        using var jpeg = upright.Encode(SKEncodedImageFormat.Jpeg, JpegQuality);

        return (jpeg.ToArray(), null);
    }

    // JPEG and WebP can be decoded straight at 1/2, 1/4 ... of their size, which saves most of
    // the memory for big photos. Picks the smallest such size that is still at least the target.
    private static SKSizeI SmallestDecodeSize(SKCodec codec, SKSizeI target)
    {
        SKSizeI best = codec.Info.Size;

        for (int eighths = 1; eighths < 8; eighths++)
        {
            SKSizeI size = codec.GetScaledDimensions(eighths / 8f);

            if (size.Width >= target.Width && size.Height >= target.Height && (long)size.Width * size.Height < (long)best.Width * best.Height)
            {
                best = size;
            }
        }

        return best;
    }

    // Draws the picture at the target size, turned the way the camera said (EXIF orientation),
    // on white (transparent PNG areas would otherwise turn black in a JPEG).
    private static SKBitmap DrawUpright(SKBitmap source, SKSizeI target, SKEncodedOrigin origin)
    {
        bool turnedSideways = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        int width = turnedSideways ? target.Height : target.Width;
        int height = turnedSideways ? target.Width : target.Height;

        var result = new SKBitmap(width, height);
        using var canvas = new SKCanvas(result);
        canvas.Clear(SKColors.White);

        // Canvas transforms apply to the drawing in reverse order: the last call acts first.
        switch (origin)
        {
            case SKEncodedOrigin.TopRight:    // mirrored
                canvas.Translate(width, 0);
                canvas.Scale(-1, 1);
                break;
            case SKEncodedOrigin.BottomRight: // upside down
                canvas.Translate(width, height);
                canvas.RotateDegrees(180);
                break;
            case SKEncodedOrigin.BottomLeft:  // mirrored upside down
                canvas.Translate(0, height);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.LeftTop:     // mirrored and turned
                canvas.Scale(-1, 1);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightTop:    // turned 90° clockwise (most portrait phone photos)
                canvas.Translate(width, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom: // mirrored and turned the other way
                canvas.Translate(width, height);
                canvas.Scale(-1, 1);
                canvas.RotateDegrees(-90);
                break;
            case SKEncodedOrigin.LeftBottom:  // turned 90° counter-clockwise
                canvas.Translate(0, height);
                canvas.RotateDegrees(-90);
                break;
        }

        using var image = SKImage.FromBitmap(source);
        canvas.DrawImage(image, SKRect.Create(target.Width, target.Height), new SKSamplingOptions(SKCubicResampler.Mitchell));

        return result;
    }
}
