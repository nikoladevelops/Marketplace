using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using Marketplace.Api.IntegrationTests.Infrastructure;
using SkiaSharp;

namespace Marketplace.Api.IntegrationTests;

// Every uploaded picture is decoded and saved again as a fresh JPEG. These tests try the files
// an attacker (or an ordinary phone) would send.
public sealed class ImageTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    // Phone photos usually contain the GPS position where they were taken, often the seller's home.
    [Fact]
    public async Task Hidden_metadata_like_the_gps_location_is_removed()
    {
        TestUser user = await factory.CreateUserAsync();
        byte[] photo = WithExif(Jpeg(64, 48), orientation: 1, hiddenText: "GPS 42.6977N 23.3219E SECRET");

        byte[] stored = await UploadAndDownloadAsync(user, photo);

        Encoding.ASCII.GetString(stored).ShouldNotContain("SECRET");
        Encoding.ASCII.GetString(stored).ShouldNotContain("Exif");
    }

    // Phones store portrait photos sideways plus an "orientation" flag. Saving the pixels without
    // the flag would show every portrait photo rotated, so the rotation is applied to the pixels.
    [Fact]
    public async Task The_camera_orientation_is_applied_before_the_metadata_is_removed()
    {
        TestUser user = await factory.CreateUserAsync();
        byte[] sideways = WithExif(Jpeg(80, 40), orientation: 6, hiddenText: ""); // 6 = rotate 90° clockwise

        using var stored = SKBitmap.Decode(await UploadAndDownloadAsync(user, sideways));

        stored.Width.ShouldBe(40);
        stored.Height.ShouldBe(80);
    }

    [Fact]
    public async Task Big_photos_are_shrunk_and_saved_as_jpeg()
    {
        TestUser user = await factory.CreateUserAsync();

        var upload = await user.Client.PostAsync("/api/uploads/images", TestData.ImageForm(Png(3000, 2000), "big.png"));
        var file = await factory.CreateClient().GetAsync((await upload.ReadAsync<UploadResult>()).Url);
        using var stored = SKBitmap.Decode(await file.Content.ReadAsByteArrayAsync());

        file.Content.Headers.ContentType!.MediaType.ShouldBe("image/jpeg");
        stored.Width.ShouldBe(1600);
        stored.Height.ShouldBe(1067);
    }

    // A "decompression bomb": a tiny file that claims to be 30,000 x 30,000 pixels. Decoding it
    // would need 3.6 GB of memory, so it must be refused from the header alone.
    [Fact]
    public async Task Images_with_absurd_dimensions_are_refused_without_decoding_them()
    {
        TestUser user = await factory.CreateUserAsync();

        var response = await user.Client.PostAsync("/api/uploads/images", TestData.ImageForm(PngHeaderOnly(30_000, 30_000), "bomb.png"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("too large");
    }

    // The right first bytes (so the type check passes), then garbage.
    [Fact]
    public async Task Damaged_images_are_refused_instead_of_crashing()
    {
        TestUser user = await factory.CreateUserAsync();
        byte[] damaged = Jpeg(200, 200)[..300];

        var response = await user.Client.PostAsync("/api/uploads/images", TestData.ImageForm(damaged, "broken.jpg", "image/jpeg"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Avatars_are_cleaned_and_shrunk_too()
    {
        TestUser user = await factory.CreateUserAsync();
        var form = TestData.ImageForm(WithExif(Jpeg(1200, 1200), orientation: 1, hiddenText: "SECRET-HOME"));

        var profile = await (await user.Client.PutAsync("/api/me/avatar", form)).Content.ReadFromJsonAsync<AvatarDto>();
        byte[] stored = await factory.CreateClient().GetByteArrayAsync(profile!.AvatarUrl);
        using var bitmap = SKBitmap.Decode(stored);

        Encoding.ASCII.GetString(stored).ShouldNotContain("SECRET-HOME");
        bitmap.Width.ShouldBe(512);
    }

    private async Task<byte[]> UploadAndDownloadAsync(TestUser user, byte[] image)
    {
        var upload = await user.Client.PostAsync("/api/uploads/images", TestData.ImageForm(image, "photo.jpg", "image/jpeg"));
        upload.StatusCode.ShouldBe(HttpStatusCode.Created, await upload.Content.ReadAsStringAsync());
        return await factory.CreateClient().GetByteArrayAsync((await upload.ReadAsync<UploadResult>()).Url);
    }

    private sealed record AvatarDto(string AvatarUrl);

    // ---------- building test images ----------

    private static byte[] Jpeg(int width, int height) => Encode(width, height, SKEncodedImageFormat.Jpeg);

    private static byte[] Png(int width, int height) => Encode(width, height, SKEncodedImageFormat.Png);

    private static byte[] Encode(int width, int height, SKEncodedImageFormat format)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.SteelBlue);
            canvas.DrawRect(0, 0, width / 2f, height / 2f, new SKPaint { Color = SKColors.Orange });
        }

        return bitmap.Encode(format, 90).ToArray();
    }

    // Inserts an EXIF block right after the JPEG start marker: an orientation tag plus extra
    // bytes standing in for GPS data.
    private static byte[] WithExif(byte[] jpeg, ushort orientation, string hiddenText)
    {
        var tiff = new List<byte>();
        tiff.AddRange("MM\0*"u8.ToArray());          // big-endian TIFF header
        tiff.AddRange([0, 0, 0, 8]);                  // first directory at offset 8
        tiff.AddRange([0, 1]);                        // one entry
        tiff.AddRange([0x01, 0x12, 0, 3, 0, 0, 0, 1]);  // tag 0x0112 Orientation, type SHORT, count 1
        tiff.AddRange([(byte)(orientation >> 8), (byte)orientation, 0, 0]);
        tiff.AddRange([0, 0, 0, 0]);                  // no next directory
        tiff.AddRange(Encoding.ASCII.GetBytes(hiddenText));

        byte[] payload = [.. "Exif\0\0"u8.ToArray(), .. tiff];
        int length = payload.Length + 2;
        byte[] segment = [0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. payload];

        return [.. jpeg[..2], .. segment, .. jpeg[2..]];
    }

    // A valid PNG header for the given size, without real pixel data.
    private static byte[] PngHeaderOnly(int width, int height)
    {
        var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        header[8] = 8; // 8 bits per channel
        header[9] = 2; // RGB
        WriteChunk(png, "IHDR", header);

        var pixels = new MemoryStream();
        using (var zlib = new ZLibStream(pixels, CompressionLevel.Fastest, leaveOpen: true))
        {
            zlib.Write(new byte[1024]);
        }

        WriteChunk(png, "IDAT", pixels.ToArray());
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void WriteChunk(Stream png, string type, byte[] data)
    {
        byte[] typeAndData = [.. Encoding.ASCII.GetBytes(type), .. data];
        Span<byte> number = stackalloc byte[4];

        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        png.Write(number);
        png.Write(typeAndData);
        BinaryPrimitives.WriteUInt32BigEndian(number, Crc32(typeAndData));
        png.Write(number);
    }

    private static uint Crc32(byte[] bytes)
    {
        uint crc = 0xFFFFFFFF;

        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return ~crc;
    }
}
