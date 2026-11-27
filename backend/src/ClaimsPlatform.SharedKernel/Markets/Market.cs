namespace ClaimsPlatform.SharedKernel.Markets;

/// <summary>Reference-data row in the Markets table, upserted from configuration at startup (§4.1).</summary>
public sealed class Market
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string CurrencyCode { get; set; } = string.Empty;
    public int CurrencyDecimals { get; set; }
    public string TimeZone { get; set; } = string.Empty;
    public bool IsActive { get; set; }
}
