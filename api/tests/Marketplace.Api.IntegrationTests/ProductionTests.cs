using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Marketplace.Api.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Api.IntegrationTests;

// Settings that only matter on a real server.
public sealed class ProductionApiFactory : ApiFactory
{
    protected override string Environment => "Production";
}

public sealed class ProductionTests(ProductionApiFactory factory) : IClassFixture<ProductionApiFactory>
{
    // In production the login cookie must never travel over plain HTTP, even if a proxy forwards
    // the request as HTTP.
    [Fact]
    public async Task The_login_cookie_is_secure_in_production()
    {
        TestUser user = await factory.CreateUserAsync();
        HttpClient client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/auth/login?useCookies=true", new { login = user.UserName, password = ApiFactory.Password });

        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        string cookie = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("marketplace_session=", StringComparison.Ordinal));
        cookie.ShouldContain("secure", Case.Insensitive);
        cookie.ShouldContain("httponly", Case.Insensitive);
        cookie.ShouldContain("samesite=lax", Case.Insensitive);
    }
}

public sealed class BehindProxyFactory : ApiFactory
{
    protected override string Environment => "Production";

    protected override void AddSettings(IDictionary<string, string?> settings) =>
        settings["ReverseProxy:TrustedNetworks:0"] = "172.31.240.0/24";
}

// The Docker setup puts Caddy in front of the API. On a real domain Caddy serves HTTPS and tells the
// API so; on "http://192.168.1.20:8080" in a home network a Secure cookie would never be sent back,
// and signing in would silently fail.
public sealed class BehindProxyTests(BehindProxyFactory factory) : IClassFixture<BehindProxyFactory>
{
    [Theory]
    [InlineData("https", true)]
    [InlineData("http", false)]
    public async Task Behind_the_trusted_proxy_the_cookie_follows_the_scheme_the_browser_used(string scheme, bool secure)
    {
        TestUser user = await factory.CreateUserAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login?useCookies=true")
        {
            Content = JsonContent.Create(new { login = user.UserName, password = ApiFactory.Password }),
        };
        request.Headers.Add("X-Forwarded-Proto", scheme);

        var login = await factory.CreateClient().SendAsync(request);

        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        string cookie = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("marketplace_session=", StringComparison.Ordinal));
        cookie.Contains("secure", StringComparison.OrdinalIgnoreCase).ShouldBe(secure);
    }
}

public sealed class EncryptedKeysFactory : ApiFactory
{
    public string CertificatePath { get; } = Path.Combine(Path.GetTempPath(), $"marketplace-keys-{Guid.NewGuid():N}.pfx");

    protected override void AddSettings(IDictionary<string, string?> settings)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=marketplace-test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        File.WriteAllBytes(CertificatePath, certificate.Export(X509ContentType.Pfx, "test"));

        settings["DataProtection:CertificatePath"] = CertificatePath;
        settings["DataProtection:CertificatePassword"] = "test";
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        File.Delete(CertificatePath);
    }
}

public sealed class EncryptedKeysTests(EncryptedKeysFactory factory) : IClassFixture<EncryptedKeysFactory>
{
    [Fact]
    public async Task With_a_certificate_the_signing_keys_are_stored_encrypted()
    {
        TestUser user = await factory.CreateUserAsync(); // signs a token, so a key exists

        (await user.Client.GetAsync("/api/auth/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
        await factory.UseDbAsync(async db =>
        {
            var keys = await db.DataProtectionKeys.Select(k => k.Xml).ToListAsync();
            keys.ShouldNotBeEmpty();
            keys.ShouldAllBe(xml => xml!.Contains("EncryptedData"));
        });
    }
}
