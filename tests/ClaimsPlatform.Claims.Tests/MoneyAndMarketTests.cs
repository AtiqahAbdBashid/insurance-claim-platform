using ClaimsPlatform.SharedKernel.Markets;
using ClaimsPlatform.SharedKernel.Money;
using ClaimsPlatform.SharedKernel.Security;
using static ClaimsPlatform.Claims.Tests.TestData;

namespace ClaimsPlatform.Claims.Tests;

/// <summary>ARCHITECTURE.md §6.3.1 amount-string validation and §4.5 market filter semantics.</summary>
public sealed class MoneyAndMarketTests
{
    [Theory]
    [InlineData("0.50", 2, "0.50")]
    [InlineData("12", 2, "12")]
    [InlineData("4200.5", 2, "4200.5")]
    [InlineData("4200.50", 2, "4200.50")]
    [InlineData("99999999999999.99", 2, "99999999999999.99")]
    [InlineData("100", 0, "100")]
    [InlineData("10.125", 3, "10.125")]
    public void Accepts_canonical_amounts(string input, int decimals, string expected)
    {
        Assert.True(MoneyRules.TryParse(input, decimals, out var value, out var error), error);
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" 12")]
    [InlineData("12 ")]
    [InlineData("+12")]
    [InlineData("-12")]
    [InlineData("1e3")]
    [InlineData("1,200.00")]
    [InlineData("1 200")]
    [InlineData(".5")]
    [InlineData("5.")]
    [InlineData("007")]
    [InlineData("١٢")] // Arabic-Indic digits
    [InlineData("NaN")]
    [InlineData("0")]
    [InlineData("0.00")]
    [InlineData("100000000000000")] // 15 integer digits
    [InlineData("4200.505")] // scale 3 > SGD 2
    [InlineData("4200.500")] // trailing zeros count
    public void Rejects_invalid_amounts_for_a_two_decimal_currency(string? input) =>
        Assert.False(MoneyRules.TryParse(input, 2, out _, out _));

    [Theory]
    [InlineData("100.0", 0)]
    [InlineData("1.2345", 3)]
    public void Scale_is_currency_specific(string input, int decimals) =>
        Assert.False(MoneyRules.TryParse(input, decimals, out _, out _));

    [Theory]
    [InlineData("4200.5", 2, "4200.50")]
    [InlineData("1500000", 0, "1500000")]
    [InlineData("10.1", 3, "10.100")]
    [InlineData("132000000", 2, "132000000.00")]
    public void Formats_to_exact_currency_precision(string value, int decimals, string expected) =>
        Assert.Equal(expected, MoneyRules.Format(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture), decimals));

    [Fact]
    public void Decimal_arithmetic_is_exact() => Assert.Equal(0.3m, 0.1m + 0.2m);

    private static readonly MarketCatalog Catalog = new([Sg, ZeroDecimals, ThreeDecimals]);

    [Fact]
    public void Market_filter_semantics()
    {
        var manager = new MarketAccessScope(Manager, UserRole.Manager, ["SG", "ZZ"]);
        var all = manager.ResolveMarketFilter(null, Catalog);
        Assert.Equal(MarketFilterOutcome.Ok, all.Outcome);
        Assert.Equal(["SG", "ZZ"], all.Markets);
        var one = manager.ResolveMarketFilter("ZZ", Catalog);
        Assert.Equal(MarketFilterOutcome.Ok, one.Outcome);
        Assert.Equal(["ZZ"], one.Markets);
        Assert.Equal(MarketFilterOutcome.Forbidden, manager.ResolveMarketFilter("QQ", Catalog).Outcome);   // supported, not authorised → 403
        Assert.Equal(MarketFilterOutcome.Unsupported, manager.ResolveMarketFilter("XX", Catalog).Outcome); // unknown → 400
        Assert.Equal(MarketFilterOutcome.Unsupported, manager.ResolveMarketFilter("sg", Catalog).Outcome); // codes are case-sensitive
    }

    [Fact]
    public void Market_catalog_rejects_invalid_configuration()
    {
        Assert.Throws<InvalidOperationException>(() => new MarketCatalog([]));
        Assert.Throws<InvalidOperationException>(() => new MarketCatalog([Sg with { CurrencyDecimals = 5 }]));
        Assert.Throws<InvalidOperationException>(() => new MarketCatalog([Sg with { Code = "SGP" }]));
        Assert.ThrowsAny<Exception>(() => new MarketCatalog([Sg with { TimeZone = "Not/AZone" }]));
    }

}
