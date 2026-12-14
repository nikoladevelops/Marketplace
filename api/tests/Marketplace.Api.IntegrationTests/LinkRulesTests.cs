using Marketplace.Api.Features.Common;

namespace Marketplace.Api.IntegrationTests;

// Links in ads, profiles and AI drafts are the usual way scammers move buyers off the site.
// These are the disguises people (and an AI model reading a note in a photo) actually use.
public sealed class LinkRulesTests
{
    [Theory]
    [InlineData("Cheaper on my-shop.com")]
    [InlineData("see scam-shop dot com")]
    [InlineData("see scam-shop (dot) com")]
    [InlineData("see scam-shop [.] com")]
    [InlineData("see scam-shop . com")]
    [InlineData("отиди на измама точка бг")]
    [InlineData("best deals at ѕсаm-shор.соm")] // Cyrillic letters that look Latin
    [InlineData("WWW.SCAM.SHOP")]
    [InlineData("t.me/cheapdeals")]
    [InlineData("wa.me/359888123456")]
    public void Disguised_links_are_found(string text) =>
        TextRules.ContainsLink(text).ShouldBeTrue();

    [Theory]
    [InlineData("Good condition, i.e. like new.")]
    [InlineData("Продавам маса, т.е. почти нова.")]
    [InlineData("Size 42. Comes with box.")]
    [InlineData("Цена 20 лв. Самовзимане от София.")]
    [InlineData("Samsung Galaxy S21, 128 GB. Comfortable to hold.")]
    [InlineData("Dot matrix printer, works with com ports")]
    [InlineData("Мека мебел, с.Бояна")]
    public void Normal_sentences_are_not_links(string text) =>
        TextRules.ContainsLink(text).ShouldBeFalse();
}
