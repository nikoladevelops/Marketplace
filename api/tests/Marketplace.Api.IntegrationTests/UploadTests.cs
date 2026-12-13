using System.Net;
using System.Text;
using Marketplace.Api.IntegrationTests.Infrastructure;

namespace Marketplace.Api.IntegrationTests;

public sealed class UploadTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Upload_requires_sign_in()
    {
        var response = await factory.CreateClient().PostAsync("/api/uploads/images", TestData.ImageForm(TestData.Png));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Html_disguised_as_an_image_is_rejected()
    {
        TestUser user = await factory.CreateUserAsync();
        byte[] html = Encoding.UTF8.GetBytes("<html><script>alert(document.cookie)</script></html>");

        var response = await user.Client.PostAsync("/api/uploads/images", TestData.ImageForm(html, "cat.png", "image/png"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Files_over_5_MB_are_rejected()
    {
        TestUser user = await factory.CreateUserAsync();
        byte[] big = new byte[5 * 1024 * 1024 + 1];
        TestData.Png.CopyTo(big, 0);

        var response = await user.Client.PostAsync("/api/uploads/images", TestData.ImageForm(big));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Uploaded_file_gets_a_generated_name_and_safe_headers()
    {
        TestUser user = await factory.CreateUserAsync();

        var response = await user.Client.PostAsync("/api/uploads/images", TestData.ImageForm(TestData.Png, "../../evil name.png"));
        var upload = await response.ReadAsync<UploadResult>();
        var file = await factory.CreateClient().GetAsync(upload.Url);

        upload.Url.ShouldStartWith("/files/ads/");
        upload.Url.ShouldNotContain("evil");
        file.StatusCode.ShouldBe(HttpStatusCode.OK);
        file.Content.Headers.ContentType!.MediaType.ShouldBe("image/jpeg"); // every upload is re-encoded as JPEG
        file.Headers.GetValues("X-Content-Type-Options").ShouldContain("nosniff");
        file.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("default-src 'none'");
    }

    [Fact]
    public async Task Path_traversal_in_file_urls_does_not_escape_the_storage_folder()
    {
        var response = await factory.CreateClient().GetAsync("/files/..%2F..%2F..%2Fetc%2Fpasswd");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
