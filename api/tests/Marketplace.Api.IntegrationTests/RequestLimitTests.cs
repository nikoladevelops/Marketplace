using System.Net;
using System.Text;
using Marketplace.Api.IntegrationTests.Infrastructure;

namespace Marketplace.Api.IntegrationTests;

// Body size limits are enforced by Kestrel, the real web server, so this API runs on a real port
// instead of the in-memory test server.
public sealed class KestrelApiFactory : ApiFactory
{
    public KestrelApiFactory() => UseKestrel(0);
}

public sealed class RequestLimitTests(KestrelApiFactory factory) : IClassFixture<KestrelApiFactory>
{
    // Without a limit, every endpoint reads up to 30 MB into memory: a few parallel requests
    // with huge JSON bodies would eat the server's RAM.
    [Fact]
    public async Task Json_bodies_over_1_MB_are_refused()
    {
        HttpClient client = factory.CreateClient();
        string huge = "{\"login\":\"" + new string('a', 2 * 1024 * 1024) + "\",\"password\":\"x\"}";

        var response = await client.PostAsync("/api/auth/login", new StringContent(huge, Encoding.UTF8, "application/json"));

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task Uploads_may_be_a_bit_over_5_MB_so_the_user_gets_a_clear_message_but_not_more()
    {
        TestUser user = await factory.CreateUserAsync();
        byte[] slightlyTooBig = new byte[5 * 1024 * 1024 + 1];
        byte[] wayTooBig = new byte[8 * 1024 * 1024];
        TestData.Png.CopyTo(slightlyTooBig, 0);

        var slightly = await user.Client.PostAsync("/api/uploads/images", TestData.ImageForm(slightlyTooBig));

        // "Expect: 100-continue" lets the server refuse before the body is sent, like browsers do for
        // big uploads. Otherwise the server closes the connection mid-upload and the client sees a broken pipe.
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/uploads/images") { Content = TestData.ImageForm(wayTooBig) };
        request.Headers.ExpectContinue = true;
        var way = await user.Client.SendAsync(request);

        slightly.StatusCode.ShouldBe(HttpStatusCode.BadRequest); // our own "at most 5 MB" message
        way.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }
}
