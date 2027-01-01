namespace GalileoTrading.Models;

public sealed record SimulationCapitalSelection(
    decimal Amount,
    string Currency,
    string Source,
    bool IsEstimatedFreeMargin,
    decimal? Balance,
    bool BalanceIsAvailable,
    decimal? UsedMargin,
    bool UsedMarginIsAvailable,
    string UsedMarginSource,
    decimal? Equity,
    decimal? ReportedFreeMargin)
{
    public decimal? GrossUnrealizedPnl { get; init; }
    public decimal? NetUnrealizedPnl { get; init; }
    public bool UnrealizedPnlIsAvailable { get; init; }
    public string UnrealizedPnlStatus { get; init; } = "";
    public string EquitySource { get; init; } = "";
    public string FreeMarginSource { get; init; } = "";
}
