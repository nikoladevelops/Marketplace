using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Marketplace.Api.IntegrationTests.Infrastructure;

public static class TestData
{
    // A real 1x1 pixel PNG.
    public static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static MultipartFormDataContent ImageForm(byte[] bytes, string fileName = "photo.png", string contentType = "image/png", string field = "file")
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return new MultipartFormDataContent { { content, field, fileName } };
    }

    public static async Task<Guid> UploadImageAsync(this HttpClient client)
    {
        var response = await client.PostAsync("/api/uploads/images", ImageForm(Png));
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<UploadResult>())!.Id;
    }

    public static AdRequest NewAd(Guid imageId, string title = "Samsung Galaxy S21", int categoryId = 4, decimal price = 300, string location = "Sofia") =>
        new(title, "Phone in very good condition, with charger and box.", price, location, 42.69, 23.32, categoryId, [imageId]);

    public static async Task<AdDto> CreateAdAsync(this HttpClient client, string title = "Samsung Galaxy S21", int categoryId = 4, decimal price = 300, string location = "Sofia")
    {
        Guid image = await client.UploadImageAsync();
        var response = await client.PostAsJsonAsync("/api/ads", NewAd(image, title, categoryId, price, location));
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<AdDto>(Json))!;
    }

    // Solves the proof-of-work challenge like the web app does: find the number n for which
    // SHA-256(salt + n) equals the given hash. Tests use a small MaxNumber, so this takes milliseconds.
    public static async Task<ProofDto> SolveChallengeAsync(this HttpClient client)
    {
        var challenge = (await client.GetFromJsonAsync<ChallengeDto>("/api/auth/challenge"))!;

        for (int n = 0; n <= challenge.MaxNumber; n++)
        {
            if (Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(challenge.Salt + n))) == challenge.Hash)
            {
                return new ProofDto(challenge.Token, n);
            }
        }

        throw new InvalidOperationException("The challenge has no solution.");
    }

    // Registers through the API with a solved challenge. extraFields are sent as well (to try to sneak in roles, ...).
    public static async Task<HttpResponseMessage> RegisterAsync(
        this HttpClient client, string userName, string email, string password, IDictionary<string, object?>? extraFields = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["userName"] = userName,
            ["email"] = email,
            ["password"] = password,
            ["proof"] = await client.SolveChallengeAsync(),
        };

        foreach (var (key, value) in extraFields ?? new Dictionary<string, object?>())
        {
            body[key] = value;
        }

        return await client.PostAsJsonAsync("/api/auth/register", body);
    }

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(Json))!;

    public static async Task<string?> ProblemCodeAsync(this HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }
}

// The body of POST/PUT /api/ads. A record, so tests can change one field: NewAd(id) with { Title = "x" }.
public sealed record AdRequest(string Title, string Description, decimal Price, string Location, double? Latitude, double? Longitude, int CategoryId, Guid[] ImageIds);

public sealed record UploadResult(Guid Id, string Url);

public sealed record ChallengeDto(string Salt, string Hash, int MaxNumber, string Token);

public sealed record ProofDto(string Token, int Number);

public sealed record ContactDto(string Value, bool IsCensored);

public sealed record OwnerDto(string UserName, string? AvatarUrl, ContactDto? Phone, ContactDto? Email);

public sealed record ImageDto(Guid Id, string Url);

public sealed record AdDto(int Id, string Title, string Description, decimal Price, string Location, int CategoryId, List<ImageDto> Images, OwnerDto Owner, bool CanEdit);

public sealed record AdSummaryDto(int Id, string Title, decimal Price, string Location, string? ImageUrl, int CategoryId, string OwnerUserName);

public sealed record PagedDto<T>(List<T> Items, int Page, int PageSize, int TotalCount, int TotalPages);

public sealed record MeDto(string Id, string UserName, string Email, List<string> Roles, int AdCount, int MaxAds);
