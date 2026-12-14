using System.Buffers;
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
    //   - "letters" that draw nothing (the Hangul filler, the blank Braille pattern): the usual trick
    //     for a title or message that looks empty but passes every length check
    // Tabs and the other kinds of space (no-break, ideographic, ...) become plain spaces, Unicode line and
    // paragraph separators become line breaks, spaces are collapsed, at most one empty line is kept between
    // paragraphs, the text is put in its canonical Unicode form (NFC) and trimmed.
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

            if (c == '\t' || category == UnicodeCategory.SpaceSeparator)
            {
                kept.Append(' ');
            }
            else if (category is UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                kept.Append('\n');
            }
            else if (BlankLetters.Contains(c))
            {
                marksInARow = 0;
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

    // Hangul fillers, the blank Braille pattern and the Khmer inherent vowels: categorised as letters,
    // but they draw nothing.
    private static readonly SearchValues<char> BlankLetters =
        SearchValues.Create([(char)0x115F, (char)0x1160, (char)0x3164, (char)0xFFA0, (char)0x2800, (char)0x17B4, (char)0x17B5]);

    // Clean can make a text longer: NFC turns some single characters into two (Devanagari "\u0958" becomes
    // "\u0915\u093C"). So limits are checked again on the cleaned text, or the database refuses it with a 500.
    public static string TooLong(int maxLength) => $"This text is too long: at most {maxLength} characters.";

    // The first maxLength characters, without cutting an emoji (two UTF-16 characters) in half.
    public static string Cut(string text, int maxLength) =>
        text.Length <= maxLength ? text : text[..(char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength)];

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
    // Matched on Unconfused text, so "ѕсаm.соm" written with Cyrillic lookalikes is found too.
    public static bool ContainsLink(string text) => Link().IsMatch(Unconfused(text));

    // Anything a scammer uses to move a buyer off the site: links, emails, phone numbers, @handles.
    public static bool ContainsContactDetails(string text) =>
        ContainsLink(text) || Email().IsMatch(text) || Phone().IsMatch(text) || Handle().IsMatch(text);

    public static string RemoveContactDetails(string text) =>
        Handle().Replace(Phone().Replace(Email().Replace(RemoveLinks(text), ""), ""), "");

    // Each lookalike becomes one Latin letter, so match positions in the copy are positions in the original.
    private static string RemoveLinks(string text)
    {
        var kept = new StringBuilder(text.Length);
        int from = 0;

        foreach (Match link in Link().Matches(Unconfused(text)))
        {
            kept.Append(text, from, link.Index - from);
            from = link.Index + link.Length;
        }

        return kept.Append(text, from, text.Length - from).ToString();
    }

    // Cyrillic letters that look exactly like Latin ones, replaced by them.
    private static string Unconfused(string text) =>
        string.Create(text.Length, text, static (chars, source) =>
        {
            for (int i = 0; i < source.Length; i++)
            {
                int lookalike = Cyrillic.IndexOf(source[i]);
                chars[i] = lookalike >= 0 ? Latin[lookalike] : source[i];
            }
        });

    private const string Cyrillic = "аеорсхуіјѕԁһԛԝАВЕКМНОРСТХЅІЈ";
    private const string Latin = "aeopcxyijsdhqwABEKMHOPCTXSIJ";

    [GeneratedRegex(@"[\p{L}\p{N}._%+-]+@[\p{L}\p{N}-]+(\.[\p{L}\p{N}-]+)+")]
    private static partial Regex Email();

    // 7 or more digits, possibly separated: "0888 123 456", "+359 (88) 812-3456".
    [GeneratedRegex(@"\+?\d([\s().-]*\d){6,}")]
    private static partial Regex Phone();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])@[\p{L}\p{N}_.]{2,}")]
    private static partial Regex Handle();

    // Three shapes: "https://..." or "www...."; "name.com" (also "a.b.shop/path"); and the disguised
    // "name dot com", "name (dot) com", "name [.] com", "name . com", "име точка бг" for the usual endings.
    [GeneratedRegex(
        @"(https?://|www\.)\S+"
        + @"|\b[\p{L}\p{N}-]+(\.[\p{L}\p{N}-]+)*\.(com|net|org|info|biz|io|co|me|ly|gl|gg|to|cc|link|site|online|shop|store|xyz|top|club|app|dev|eu|bg|бг|ru|de|uk|us|tk|ml)\b(/\S*)?"
        + @"|\b[\p{L}\p{N}-]+(\s*[(\[]\s*(\.|dot|т[оo]чк[аa])\s*[)\]]\s*|\s+(\.|dot|т[оo]чк[аa])\s+)(com|net|org|info|io|shop|store|site|online|xyz|eu|bg|бг|ru)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex Link();

    [GeneratedRegex(@"[ ]{2,}")]
    private static partial Regex RepeatedSpaces();

    [GeneratedRegex(@" *\n *")]
    private static partial Regex SpacesAroundLineBreaks();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex EmptyLines();

    // Also the Unicode line and paragraph separators, which browsers draw as line breaks too.
    [GeneratedRegex(@"[\r\n\p{Zl}\p{Zp}]+")]
    private static partial Regex LineBreaks();

    [GeneratedRegex(@"^[\p{L}\p{N}._%+'-]+@(?:[\p{L}\p{N}](?:[\p{L}\p{N}-]*[\p{L}\p{N}])?\.)+\p{L}{2,}$")]
    private static partial Regex EmailAddress();
}
