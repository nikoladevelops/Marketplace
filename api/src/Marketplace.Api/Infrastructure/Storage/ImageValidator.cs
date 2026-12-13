namespace Marketplace.Api.Infrastructure.Storage;

// Decides what a file really is by reading its first bytes ("magic numbers").
// The browser-supplied Content-Type and file name are ignored: both are trivial to fake,
// and accepting e.g. an .html file as an "image" would let someone host scripts on our domain.
public static class ImageValidator
{
    public const long MaxBytes = 5 * 1024 * 1024;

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

    public sealed record ValidatedImage(byte[] Bytes, ImageKind Kind);

    // Reads the upload into memory (max 5 MB) and checks its type. Returns an error message or the image.
    public static async Task<(ValidatedImage? Image, string? Error)> ReadAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
        {
            return (null, "The file is empty.");
        }

        if (file.Length > MaxBytes)
        {
            return (null, "Images can be at most 5 MB.");
        }

        using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, ct);
        byte[] bytes = buffer.ToArray();

        ImageKind? kind = Detect(bytes);

        return kind is null
            ? (null, "Only JPEG, PNG and WebP images are allowed.")
            : (new ValidatedImage(bytes, kind), null);
    }
}
