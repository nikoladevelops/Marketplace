using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Marketplace.Api.Domain;
using Marketplace.Api.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Marketplace.Api.IntegrationTests;

// Fuzzing: every endpoint of the API (found by reading the route table, so a new endpoint is covered
// without touching this file) gets hundreds of random requests: odd ids, hostile text, wrong JSON types,
// huge numbers, random bytes as files. Sent as a visitor, a seller and an admin.
// Whatever the input, the API must answer with a 2xx/3xx/4xx, never a 5xx (a crash).
// The random generator has a fixed seed, so a failure can be repeated exactly.
public sealed class EndpointFuzzTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const int RequestsPerEndpoint = 40;

    // Endpoints that are fine to answer 503 by design (the AI model is a fake that is not set up here).
    private static readonly string[] MayBeUnavailable = ["/api/ai/listing-draft"];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task No_random_request_to_any_endpoint_crashes_the_api(int seed)
    {
        var random = new Random(seed);
        var failures = new List<string>();
        var answered = new Dictionary<int, int>();

        foreach (var (method, pattern) in Endpoints())
        {
            // Every logout ends the caller's session; logging out is covered by AuthTests.
            if (pattern.Contains("logout", StringComparison.Ordinal))
            {
                continue;
            }

            // Fresh people for every endpoint: the admin calls of the endpoint before (a ban, a new role)
            // end sessions, and then everything would only bounce off with 401.
            var (world, callers) = await CreateWorldAsync();

            for (int i = 0; i < RequestsPerEndpoint; i++)
            {
                HttpClient caller = callers[random.Next(callers.Length)];
                string url = Url(pattern, random, world);
                using var request = new HttpRequestMessage(new HttpMethod(method), url) { Content = Body(method, pattern, random, world) };

                using HttpResponseMessage response = await caller.SendAsync(request);

                answered[(int)response.StatusCode] = answered.GetValueOrDefault((int)response.StatusCode) + 1;
                bool allowedUnavailable = response.StatusCode == HttpStatusCode.ServiceUnavailable && MayBeUnavailable.Contains(pattern);

                if ((int)response.StatusCode >= 500 && !allowedUnavailable)
                {
                    string body = await response.Content.ReadAsStringAsync();
                    string sent = request.Content is null ? "" : await request.Content.ReadAsStringAsync();
                    failures.Add($"{method} {url} -> {(int)response.StatusCode}\n  sent: {Shorten(sent)}\n  got: {Shorten(body)}");
                }
            }
        }

        failures.ShouldBeEmpty(string.Join("\n", failures.Take(10)));

        // The fuzzing must reach the code behind the validation too, not only bounce off it.
        string summary = string.Join(", ", answered.OrderBy(a => a.Key).Select(a => $"{a.Key}: {a.Value}"));
        answered.Where(a => a.Key is >= 200 and < 300).Sum(a => a.Value).ShouldBeGreaterThan(500, summary);
        TestContext.Current.SendDiagnosticMessage(summary);
    }

    // A seller with an ad, a buyer who wrote about it (with a public phone number), an admin, a visitor.
    private async Task<(World World, HttpClient[] Callers)> CreateWorldAsync()
    {
        TestUser seller = await factory.CreateUserAsync();
        TestUser buyer = await factory.CreateUserAsync(phone: "0888123456", showPhone: true);
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        AdDto ad = await seller.Client.CreateAdAsync();
        await buyer.Client.PostAsJsonAsync($"/api/chat/threads/{ad.Id}/{seller.UserName}/messages", new { body = "Is it still available?" });

        var world = new World(
            [ad.Id],
            [seller.UserName, buyer.UserName, admin.UserName],
            [seller.Id, buyer.Id, admin.Id],
            [await seller.Client.UploadImageAsync(), await buyer.Client.UploadImageAsync()]);

        return (world, [factory.CreateClient(), seller.Client, buyer.Client, admin.Client]);
    }

    // ------------------------------------------------------------------ the route table

    private IEnumerable<(string Method, string Pattern)> Endpoints()
    {
        var sources = factory.Services.GetRequiredService<EndpointDataSource>();

        return sources.Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/", StringComparison.Ordinal) == true)
            .SelectMany(e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                .Select(m => (m, e.RoutePattern.RawText!)))
            .Distinct()
            .OrderBy(e => e.Item2).ThenBy(e => e.Item1);
    }

    private sealed record World(int[] AdIds, string[] UserNames, string[] UserIds, Guid[] ImageIds);

    // ------------------------------------------------------------------ random values

    private static readonly string[] HostileTexts =
    [
        "", " ", "\0", "\u0000abc", "a\u202Eb", "\u200B\u200B\u200B", "\u3164\u3164\u3164", "\u2028\u2029", "\uD800", "\uDC00x",
        "' OR 1=1 --", "<script>alert(1)</script>", "../../etc/passwd", "%00", "%", "_", "\\", "null", "true", "-1",
        "1e400", "NaN", "Infinity", "\U0001F600\U0001F600", "Z\u0300\u0301\u0302\u0303\u0304\u0305", "\u0958\u0958\u0958", "admin", "ADMIN", "a@b.c",
        new string('x', 5000), new string('\n', 300), "Seller", "Premium", "Admin", "Pending", "Resolved", "Banned", "Dismissed",
        "Spam", "Other", "Newest", "Relevance",
    ];

    private static string Text(Random r) => r.Next(4) switch
    {
        0 => HostileTexts[r.Next(HostileTexts.Length)],
        1 => new string(Enumerable.Range(0, r.Next(0, 60)).Select(_ => (char)r.Next(0, 0xFFFF)).ToArray()),
        2 => new string(Enumerable.Range(0, r.Next(0, 300)).Select(_ => (char)r.Next(32, 127)).ToArray()),
        _ => "Samsung phone in good condition with charger and box",
    };

    private static readonly long[] Numbers = [0, -1, 1, 2, 4, 99, int.MaxValue, int.MinValue, long.MaxValue, 1_000_000, 1_000_001];

    private static string Number(Random r) => r.Next(5) switch
    {
        0 => Numbers[r.Next(Numbers.Length)].ToString(System.Globalization.CultureInfo.InvariantCulture),
        1 => "1e300",
        2 => "-0.0001",
        3 => "123456789012345678901234567890",
        _ => r.Next(-5, 50).ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    private static string Pick(Random r, string[] known) =>
        r.Next(3) == 0 ? Text(r) : known[r.Next(known.Length)];

    // Fills the route's {parameters}: mostly real values (so the request gets past "not found"), sometimes nonsense.
    private static string Url(string pattern, Random r, World w)
    {
        string path = System.Text.RegularExpressions.Regex.Replace(pattern, @"\{(\w+)(:[^}]*)?\}", m =>
        {
            string name = m.Groups[1].Value.ToLowerInvariant();
            string value = name switch
            {
                "id" or "adid" when r.Next(3) > 0 => w.AdIds[r.Next(w.AdIds.Length)].ToString(System.Globalization.CultureInfo.InvariantCulture),
                "id" or "adid" => Numbers[r.Next(Numbers.Length)].ToString(System.Globalization.CultureInfo.InvariantCulture),
                "username" or "partnerusername" => Pick(r, w.UserNames),
                "userid" => Pick(r, w.UserIds),
                "role" => Pick(r, Roles.All),
                _ => Text(r),
            };

            // An int route constraint never matches text; keep it numeric so the endpoint itself is reached.
            if (m.Groups[2].Value == ":int" && !int.TryParse(value, out _))
            {
                value = "1";
            }

            return Escape(value.Length == 0 ? "x" : value);
        });

        var query = new List<string>();

        foreach (string name in QueryNames)
        {
            if (r.Next(4) == 0)
            {
                string value = r.Next(2) == 0 ? Number(r) : Text(r);
                query.Add($"{name}={Escape(Shorten(value, 400))}");
            }
        }

        return query.Count == 0 ? path : $"{path}?{string.Join('&', query)}";
    }

    // Kestrel itself refuses a NUL in the URL (400) before the API sees it, and a lone half of an emoji
    // cannot be written into a URL at all. Both are left out here; they are still sent in bodies.
    private static string Escape(string value) =>
        Uri.EscapeDataString(new string(value.Where(c => c != '\0' && !char.IsSurrogate(c)).ToArray()));

    private static readonly string[] QueryNames =
        ["q", "categoryId", "location", "minPrice", "maxPrice", "sort", "page", "pageSize", "ids", "beforeId", "search", "role", "reported", "banned", "status", "reportedUserId", "useCookies"];

    // Every field name any request body of the API has, so the random objects hit real properties.
    private static readonly string[] FieldNames =
    [
        "title", "description", "price", "location", "latitude", "longitude", "categoryId", "imageIds", "body", "reason", "action",
        "userName", "email", "password", "login", "rememberMe", "proof", "refreshToken", "phoneNumber", "showPhone", "showEmail",
        "currentPassword", "newPassword", "viewedAdIds", "limit",
    ];

    private static HttpContent? Body(string method, string pattern, Random r, World w)
    {
        if (method is "GET" or "DELETE" && r.Next(4) > 0)
        {
            return null;
        }

        // Upload endpoints read multipart forms.
        if (pattern.Contains("upload", StringComparison.Ordinal) || pattern.Contains("avatar", StringComparison.Ordinal) || pattern.Contains("/ai/", StringComparison.Ordinal))
        {
            var form = new MultipartFormDataContent();
            int files = r.Next(0, 6);

            for (int i = 0; i < files; i++)
            {
                byte[] bytes = r.Next(3) == 0 ? TestData.Png : RandomBytes(r);
                var file = new ByteArrayContent(bytes);
                file.Headers.ContentType = new MediaTypeHeaderValue(r.Next(2) == 0 ? "image/png" : "text/html");
                form.Add(file, r.Next(4) == 0 ? "other" : (pattern.Contains("/ai/", StringComparison.Ordinal) ? "files" : "file"), r.Next(2) == 0 ? "photo.png" : "../../evil.html");
            }

            return form;
        }

        return r.Next(6) switch
        {
            0 => new StringContent(Text(r), Encoding.UTF8, "application/json"),        // not JSON at all
            1 => new StringContent("[1,2,3]", Encoding.UTF8, "application/json"),       // the wrong shape
            2 => new StringContent("null", Encoding.UTF8, "application/json"),
            _ => new StringContent(RandomObject(r, w), Encoding.UTF8, "application/json"),
        };
    }

    private static string RandomObject(Random r, World w)
    {
        var obj = new Dictionary<string, object?>();

        foreach (string field in FieldNames)
        {
            if (r.Next(3) > 0)
            {
                obj[field] = RandomValue(field, r, w);
            }
        }

        return JsonSerializer.Serialize(obj);
    }

    private static object? RandomValue(string field, Random r, World w) => r.Next(8) switch
    {
        0 => null,
        1 => Text(r),
        2 => JsonDocument.Parse(Number(r) is var n && double.TryParse(n, System.Globalization.CultureInfo.InvariantCulture, out double d) && !double.IsInfinity(d) ? n : "0").RootElement,
        3 => r.Next(2) == 0,
        4 => new object?[] { Text(r), r.Next(), null },
        5 => new { token = Text(r), number = r.Next() },
        _ => field switch
        {
            "imageIds" => w.ImageIds.Take(r.Next(0, 3)).Cast<object>().Append(Guid.NewGuid()).ToArray(),
            "viewedAdIds" => Enumerable.Range(0, r.Next(0, 80)).Select(_ => r.Next(-3, 100)).ToArray(),
            "categoryId" or "limit" => r.Next(-2, 20),
            "price" => r.Next(-10, 2_000_000),
            "latitude" or "longitude" => r.NextDouble() * 400 - 200,
            "reason" => Pick(r, ["Spam", "Harassment", "Scam", "InappropriateContent", "Other"]),
            "action" => Pick(r, ["Dismissed", "Banned"]),
            _ => Text(r),
        },
    };

    private static byte[] RandomBytes(Random r)
    {
        byte[] bytes = new byte[r.Next(0, 3000)];
        r.NextBytes(bytes);

        // Sometimes a valid image header followed by garbage: gets past the type check into the decoder.
        if (bytes.Length > 8 && r.Next(2) == 0)
        {
            TestData.Png.AsSpan(0, 8).CopyTo(bytes);
        }

        return bytes;
    }

    private static string Shorten(string text, int max = 300) => text.Length <= max ? text : text[..max] + "…";
}
