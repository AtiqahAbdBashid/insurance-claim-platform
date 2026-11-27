using ClaimsPlatform.SharedKernel.Errors;

namespace ClaimsPlatform.SharedKernel.Markets;

/// <summary>A market as defined in configuration (ARCHITECTURE.md §4.2). No market-specific code paths exist.</summary>
public sealed record MarketDefinition
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required string CurrencyCode { get; init; }
    public required int CurrencyDecimals { get; init; }
    public required string TimeZone { get; init; }
    public bool IsActive { get; init; } = true;

    public TimeZoneInfo TimeZoneInfo => TimeZoneInfo.FindSystemTimeZoneById(TimeZone);

    /// <summary>The calendar date in this market for a UTC instant.</summary>
    public DateOnly LocalDate(DateTime utcNow) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), TimeZoneInfo));
}

/// <summary>Single source of truth for supported markets (ARCHITECTURE.md §4.1).</summary>
public interface IMarketCatalog
{
    IReadOnlyList<MarketDefinition> All { get; }
    IReadOnlyList<MarketDefinition> Active { get; }
    bool IsSupported(string? code);
    MarketDefinition Get(string code);
}

public sealed class MarketCatalog : IMarketCatalog
{
    private readonly Dictionary<string, MarketDefinition> _byCode;

    public MarketCatalog(IEnumerable<MarketDefinition> markets)
    {
        var list = markets.ToList();
        if (list.Count == 0) throw new InvalidOperationException("Configuration section 'Markets' must define at least one market.");

        foreach (var m in list)
        {
            if (m.Code.Length != 2 || !m.Code.All(char.IsAsciiLetterUpper))
                throw new InvalidOperationException($"Market code '{m.Code}' must be two upper-case letters.");
            if (m.CurrencyCode.Length != 3 || !m.CurrencyCode.All(char.IsAsciiLetterUpper))
                throw new InvalidOperationException($"Market '{m.Code}' has an invalid currency code.");
            if (m.CurrencyDecimals is < 0 or > Money.MoneyRules.MaxStoredScale)
                throw new InvalidOperationException($"Market '{m.Code}' CurrencyDecimals must be between 0 and {Money.MoneyRules.MaxStoredScale}.");
            _ = m.TimeZoneInfo; // throws if the time zone id is unknown
        }

        _byCode = list.ToDictionary(m => m.Code, StringComparer.Ordinal);
        All = list;
        Active = list.Where(m => m.IsActive).ToList();
    }

    public IReadOnlyList<MarketDefinition> All { get; }
    public IReadOnlyList<MarketDefinition> Active { get; }

    public bool IsSupported(string? code) => code is not null && _byCode.ContainsKey(code);

    public MarketDefinition Get(string code) =>
        _byCode.TryGetValue(code, out var market)
            ? market
            : throw new DomainValidationException($"Unsupported market code '{code}'.");
}
