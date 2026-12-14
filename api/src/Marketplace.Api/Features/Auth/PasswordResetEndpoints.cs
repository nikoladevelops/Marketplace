using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Text;
using Marketplace.Api.Domain;
using Marketplace.Api.Features.Common;
using Marketplace.Api.Infrastructure.Auth;
using Marketplace.Api.Infrastructure.Email;
using Marketplace.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Marketplace.Api.Features.Auth;

public sealed record ForgotPasswordRequest([property: Required, StringLength(100)] string Email, ProofOfWork? Proof);

public sealed record ResetPasswordRequest(
    [property: Required, StringLength(100)] string Email,
    [property: Required, StringLength(2000)] string Token,
    [property: Required, StringLength(100, MinimumLength = 8)] string NewPassword);

// "Forgot your password?" by email:
//   1. POST /api/auth/forgot-password {email}: if an account uses that email, it gets a link
//      {SiteUrl}/reset-password?email=...&token=... The answer is the same either way, and comes at once
//      (the email is sent in the background, see EmailOutbox), so it reveals nobody's address.
//   2. POST /api/auth/reset-password {email, token, newPassword}: sets the new password.
// The token comes from ASP.NET Identity: signed, valid for an hour (Program.cs), and only once, because a
// new password changes the security stamp it depends on. That also ends every session of the account.
public static class PasswordResetEndpoints
{
    // One email per address in this time, however often someone asks: no flooding a mailbox.
    public static readonly TimeSpan EmailInterval = TimeSpan.FromMinutes(5);

    public static void MapPasswordResetEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth").RequireRateLimiting(RateLimits.Auth);

        group.MapPost("/forgot-password", ForgotAsync).WithName("ForgotPassword")
            .Produces(202).ProducesValidationProblem().ProducesProblem(428).ProducesProblem(503);
        group.MapPost("/reset-password", ResetAsync).WithName("ResetPassword")
            .Produces(204).ProducesValidationProblem();
    }

    private static async Task<IResult> ForgotAsync(
        ForgotPasswordRequest request, HttpContext http, Challenges challenges, UserManager<AppUser> users,
        IOptions<EmailOptions> email, EmailOutbox outbox, IMemoryCache cache)
    {
        if (!email.Value.IsConfigured)
        {
            return Problems.Of(503, "email_unavailable",
                "Password reset by email is not set up on this site. Please ask an administrator to set a new password.");
        }

        string address = TextRules.Clean(request.Email);

        if (!TextRules.IsEmail(address))
        {
            return Problems.Validation("email", "Enter a valid email address.");
        }

        // A bot must not be able to send emails for free.
        if (!challenges.TryUse(request.Proof))
        {
            return Problems.Of(428, "challenge_required", "Please complete the security check and try again.");
        }

        AppUser? user = await users.FindByEmailAsync(address);

        if (user is not null && TryClaimEmailSlot(cache, user.Id))
        {
            string token = await users.GeneratePasswordResetTokenAsync(user);
            string encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            string link = email.Value.Link($"/reset-password?email={Uri.EscapeDataString(user.Email!)}&token={encoded}");

            outbox.Enqueue(ResetEmail(user, link, Translations.LanguageOf(http)));
        }

        return TypedResults.Accepted((string?)null);
    }

    private static async Task<IResult> ResetAsync(
        ResetPasswordRequest request, UserManager<AppUser> users, UserSessions sessions, LoginFailures failures)
    {
        AppUser? user = await users.FindByEmailAsync(TextRules.Clean(request.Email));
        string? token = Decode(request.Token);

        // An unknown email gets the same answer as a wrong token.
        if (user is null || token is null)
        {
            return InvalidLink();
        }

        IdentityResult result = await users.ResetPasswordAsync(user, token, request.NewPassword);

        if (!result.Succeeded)
        {
            return result.Errors.Any(e => e.Code == "InvalidToken")
                ? InvalidLink()
                : TypedResults.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["newPassword"] = result.Errors.Select(e => e.Description).ToArray(),
                });
        }

        // The new security stamp already ended every session; close the open chats too.
        sessions.CloseConnections(user.Id);
        // Whoever has the link owns the mailbox: no security check on the next sign-in.
        failures.Reset(user.Email!);
        failures.Reset(user.UserName!);

        return TypedResults.NoContent();
    }

    private static IResult InvalidLink() => Problems.Validation("token", "This link is invalid or has expired. Please ask for a new one.");

    private static string? Decode(string token)
    {
        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static bool TryClaimEmailSlot(IMemoryCache cache, string userId)
    {
        string key = $"password-reset-email:{userId}";

        if (cache.TryGetValue(key, out _))
        {
            return false;
        }

        cache.Set(key, true, EmailInterval);
        return true;
    }

    internal static EmailMessage ResetEmail(AppUser user, string link, string language)
    {
        bool bg = language == "bg";
        string name = user.UserName!;
        string subject = bg ? "Нова парола за Marketplace" : "Reset your Marketplace password";
        string[] lines = bg
            ?
            [
                $"Здравейте, {name}!",
                "Някой (надяваме се вие) поиска нова парола за профила ви в Marketplace. Отворете тази връзка, за да я зададете:",
                "Връзката работи един час и само веднъж. Ако не сте поискали нова парола, просто пренебрегнете този имейл: паролата ви не е променена.",
            ]
            :
            [
                $"Hello {name},",
                "Someone (hopefully you) asked for a new password for your Marketplace account. Open this link to choose one:",
                "The link works for one hour and only once. If you did not ask for a new password, just ignore this email: your password has not changed.",
            ];
        string button = bg ? "Задайте нова парола" : "Choose a new password";

        string text = $"{lines[0]}\n\n{lines[1]}\n{link}\n\n{lines[2]}\n";
        string html = $"""
            <p>{WebUtility.HtmlEncode(lines[0])}</p>
            <p>{WebUtility.HtmlEncode(lines[1])}</p>
            <p><a href="{WebUtility.HtmlEncode(link)}" style="display:inline-block;padding:10px 18px;border-radius:8px;background:#0d8a6a;color:#ffffff;text-decoration:none;font-weight:600">{WebUtility.HtmlEncode(button)}</a></p>
            <p style="color:#64748b;font-size:13px">{WebUtility.HtmlEncode(lines[2])}</p>
            """;

        return new EmailMessage(user.Email!, subject, text, html);
    }
}
