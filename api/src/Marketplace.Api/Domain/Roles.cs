namespace Marketplace.Api.Domain;

// Role names plus the ad limits that depend on them.
public static class Roles
{
    public const string Seller = "Seller";
    public const string Premium = "Premium";
    public const string Admin = "Admin";

    public static readonly string[] All = [Seller, Premium, Admin];

    public const int SellerMaxAds = 20;
    public const int PremiumMaxAds = 40;
}
