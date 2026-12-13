namespace Marketplace.Api.Features.Common;

public static class PhoneNumbers
{
    // 8 to 15 digits, nothing else (E.164 allows at most 15).
    public static bool IsValid(string? phone) =>
        phone is { Length: >= 8 and <= 15 } && phone.All(char.IsAsciiDigit);
}
