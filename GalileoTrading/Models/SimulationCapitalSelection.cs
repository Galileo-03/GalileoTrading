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
    decimal? ReportedFreeMargin);