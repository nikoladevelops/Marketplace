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
    //   - stacked accent marks beyond two per letter ("Zalgo" text that spills over other lines);
    //     a normal accent, like Bulgarian "ѝ" typed as и + `, is kept
    // Tabs become spaces, spaces are collapsed, at most one empty line is kept between paragraphs,
    // the text is put in its canonical Unicode form (NFC) and trimmed.
    public static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return "";
        }

        var kept = new StringBuilder(text.Length);
        int marksInARow = 0;

        string input = text.Replace("\r\n", "\n").Replace('\r', '\n');

        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];

            // Half of an emoji (a lone surrogate) is not text, and Normalize below would throw on it.
            if (char.IsSurrogate(c))
            {
                if (char.IsHighSurrogate(c) && i + 1 < input.Length && char.IsLowSurrogate(input[i + 1]))
                {
                    kept.Append(c).Append(input[++i]);
                    marksInARow = 0;
                }

                continue;
            }

            UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(c);
            bool isMark = category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
            marksInARow = isMark ? marksInARow + 1 : 0;

            if (c == '\t')
            {
                kept.Append(' ');
            }
            else if (c == '\n' || (!char.IsControl(c) && category != UnicodeCategory.Format && marksInARow <= MaxMarksPerLetter))
            {
                kept.Append(c);
            }
        }

        string cleaned = RepeatedSpaces().Replace(kept.ToString(), " ");
        cleaned = SpacesAroundLineBreaks().Replace(cleaned, "\n");
        cleaned = EmptyLines().Replace(cleaned, "\n\n");

        return cleaned.Trim().Normalize(NormalizationForm.FormC);
    }

    private const int MaxMarksPerLetter = 2;

    // For one-line fields (titles, places, names): like Clean, and line breaks become spaces.
    public static string CleanLine(string? text) => Clean(LineBreaks().Replace(text ?? "", " "));

    // The length a reader sees: a line break or an empty line counts as one space, so a text cannot
    // reach a minimum length with "Good" + 30 line breaks + "phone".
    public static int VisibleLength(string text) => LineBreaks().Replace(text, " ").Length;

    // A plain, real-looking address: name@domain.tld, with letters of any alphabet ("кирилица.бг").
    // Stricter than [EmailAddress], which accepts "two words@x" and "<script>@x".
    public static bool IsEmail(string text) => text.Length <= 100 && EmailAddress().IsMatch(text);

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

    [GeneratedRegex(@" *\n *")]
    private static partial Regex SpacesAroundLineBreaks();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex EmptyLines();

    [GeneratedRegex(@"[\r\n]+")]
    private static partial Regex LineBreaks();

    [GeneratedRegex(@"^[\p{L}\p{N}._%+'-]+@(?:[\p{L}\p{N}](?:[\p{L}\p{N}-]*[\p{L}\p{N}])?\.)+\p{L}{2,}$")]
    private static partial Regex EmailAddress();
}
