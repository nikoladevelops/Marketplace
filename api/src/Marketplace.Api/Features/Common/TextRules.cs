using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Marketplace.Api.Features.Common;

// Rules for text that users type (ads, chat, profiles, reports).
public static partial class TextRules
{
    // Removes characters that are invisible or change how text is displayed:
    //   - control characters (NUL, bell, ...) except line breaks
    //   - format characters: zero-width spaces and right-to-left overrides, which can make
    //     "gpj.exe" look like "exe.jpg" or make a title that looks empty pass the length check
    // Tabs become spaces, repeated spaces are collapsed, and the result is trimmed.
    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        var kept = new StringBuilder(text.Length);

        foreach (char c in text.Replace("\r\n", "\n"))
        {
            if (c == '\t')
            {
                kept.Append(' ');
            }
            else if (c == '\n' || (!char.IsControl(c) && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format))
            {
                kept.Append(c);
            }
        }

        return RepeatedSpaces().Replace(kept.ToString(), " ").Trim();
    }

    // Links, including bare domains like "scam-shop.com" or "t.me/name". Ads must not contain them:
    // "pay the deposit at <link>" is the most common marketplace scam.
    public static bool ContainsLink(string text) => Link().IsMatch(text);

    public static string RemoveLinks(string text) => Link().Replace(text, "");

    // Anything a scammer uses to move a buyer off the site: links, emails, phone numbers, @handles.
    public static bool ContainsContactDetails(string text) =>
        Link().IsMatch(text) || Email().IsMatch(text) || Phone().IsMatch(text) || Handle().IsMatch(text);

    public static string RemoveContactDetails(string text) =>
        Handle().Replace(Phone().Replace(Email().Replace(Link().Replace(text, ""), ""), ""), "");

    [GeneratedRegex(@"[\p{L}\p{N}._%+-]+@[\p{L}\p{N}-]+(\.[\p{L}\p{N}-]+)+")]
    private static partial Regex Email();

    // 7 or more digits, possibly separated: "0888 123 456", "+359 (88) 812-3456".
    [GeneratedRegex(@"\+?\d([\s().-]*\d){6,}")]
    private static partial Regex Phone();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])@[\p{L}\p{N}_.]{2,}")]
    private static partial Regex Handle();

    [GeneratedRegex(
        @"(https?://|www\.)\S+|\b[\p{L}\p{N}-]+(\.[\p{L}\p{N}-]+)*\.(com|net|org|info|biz|io|co|me|ly|gl|gg|to|cc|link|site|online|shop|store|xyz|top|club|app|dev|eu|bg|бг|ru|de|uk|us|tk|ml)\b(/\S*)?",
        RegexOptions.IgnoreCase)]
    private static partial Regex Link();

    [GeneratedRegex(@"[ ]{2,}")]
    private static partial Regex RepeatedSpaces();
}
