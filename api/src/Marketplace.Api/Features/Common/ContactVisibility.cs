namespace Marketplace.Api.Features.Common;

// What a viewer may see of someone's phone or email. Null means "nothing to show".
// IsCensored = true means Value is masked ("•••••123") and the raw value never leaves the server.
public sealed record ContactInfo(string Value, bool IsCensored);

public static class ContactVisibility
{
    // Rules (same as the old app):
    //   empty value                    -> hidden
    //   owner or admin                 -> real value
    //   owner chose not to show it     -> hidden
    //   anonymous visitor              -> censored
    //   signed-in visitor              -> real value
    public static ContactInfo? Resolve(string? raw, bool ownerWantsShown, bool viewerIsOwner, bool viewerIsAdmin, bool viewerIsSignedIn, Func<string, string> censor)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        if (viewerIsOwner || viewerIsAdmin)
        {
            return new ContactInfo(raw, false);
        }

        if (!ownerWantsShown)
        {
            return null;
        }

        return viewerIsSignedIn ? new ContactInfo(raw, false) : new ContactInfo(censor(raw), true);
    }

    public static string CensorPhone(string phone)
    {
        string digits = new(phone.Where(char.IsDigit).ToArray());

        return digits.Length <= 4
            ? new string('•', Math.Max(4, digits.Length))
            : new string('•', digits.Length - 3) + digits[^3..];
    }

    public static string CensorEmail(string email)
    {
        int at = email.IndexOf('@');

        if (at <= 0)
        {
            return "•••@•••";
        }

        string user = email[..at], domain = email[(at + 1)..];

        return user.Length switch
        {
            1 => $"{user[0]}•••@{domain}",
            2 => $"{user[0]}•{user[1]}@{domain}",
            _ => $"{user[0]}{new string('•', user.Length - 2)}{user[^1]}@{domain}",
        };
    }
}
