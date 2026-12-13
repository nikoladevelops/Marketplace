using System.Net;
using System.Net.Http.Json;
using Marketplace.Api.Domain;
using Marketplace.Api.IntegrationTests.Infrastructure;

namespace Marketplace.Api.IntegrationTests;

public sealed record ContactDetailsDto(string? Phone, string? Email);

// Phone numbers and emails are what spam bots harvest. Ad and profile pages only show them masked;
// the real value comes from a separate, rate-limited "show number" request by a signed-in user.
public sealed class ContactTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Ad_and_profile_pages_only_show_masked_contact_details_to_other_users()
    {
        TestUser owner = await factory.CreateUserAsync(phone: "0888123456", showPhone: true);
        TestUser buyer = await factory.CreateUserAsync();
        TestUser admin = await factory.CreateUserAsync(Roles.Admin);
        AdDto ad = await owner.Client.CreateAdAsync();

        AdDto asVisitor = await (await factory.CreateClient().GetAsync($"/api/ads/{ad.Id}")).ReadAsync<AdDto>();
        AdDto asBuyer = await (await buyer.Client.GetAsync($"/api/ads/{ad.Id}")).ReadAsync<AdDto>();
        AdDto asOwner = await (await owner.Client.GetAsync($"/api/ads/{ad.Id}")).ReadAsync<AdDto>();
        AdDto asAdmin = await (await admin.Client.GetAsync($"/api/ads/{ad.Id}")).ReadAsync<AdDto>();
        string profileAsBuyer = await buyer.Client.GetStringAsync($"/api/users/{owner.UserName}");

        asVisitor.Owner.Phone.ShouldBe(new ContactDto("•••••••456", true));
        asBuyer.Owner.Phone.ShouldBe(new ContactDto("•••••••456", true));
        asBuyer.Owner.Email.ShouldBeNull(); // ShowEmail is off by default
        profileAsBuyer.ShouldNotContain("0888123456");
        asOwner.Owner.Phone.ShouldBe(new ContactDto("0888123456", false));
        asAdmin.Owner.Phone.ShouldBe(new ContactDto("0888123456", false));
    }

    [Fact]
    public async Task Signed_in_users_can_reveal_what_the_owner_chose_to_show()
    {
        TestUser owner = await factory.CreateUserAsync(phone: "0888123456", showPhone: true);
        TestUser buyer = await factory.CreateUserAsync();

        var revealed = await buyer.Client.GetFromJsonAsync<ContactDetailsDto>($"/api/users/{owner.UserName}/contact");
        var asVisitor = await factory.CreateClient().GetAsync($"/api/users/{owner.UserName}/contact");

        revealed.ShouldBe(new ContactDetailsDto("0888123456", null)); // the email stays private
        asVisitor.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Hidden_contact_details_stay_hidden()
    {
        TestUser owner = await factory.CreateUserAsync(phone: "0888123456", showPhone: false);
        TestUser buyer = await factory.CreateUserAsync();

        var revealed = await buyer.Client.GetFromJsonAsync<ContactDetailsDto>($"/api/users/{owner.UserName}/contact");

        revealed.ShouldBe(new ContactDetailsDto(null, null));
    }

    [Fact]
    public async Task Contact_details_of_banned_users_and_of_people_who_blocked_you_are_not_revealed()
    {
        TestUser banned = await factory.CreateUserAsync(phone: "0888000001", showPhone: true);
        TestUser blocker = await factory.CreateUserAsync(phone: "0888000002", showPhone: true);
        TestUser buyer = await factory.CreateUserAsync();
        await factory.UseDbAsync(async db =>
        {
            (await db.Users.FindAsync(banned.Id))!.Status = AccountStatus.Banned;
            await db.SaveChangesAsync();
        });
        (await blocker.Client.PutAsync($"/api/users/{buyer.UserName}/block", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await buyer.Client.GetAsync($"/api/users/{banned.UserName}/contact")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await buyer.Client.GetAsync($"/api/users/{blocker.UserName}/contact")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
