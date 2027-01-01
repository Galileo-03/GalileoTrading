using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed record DerivedAccountSummaryMetrics(
    decimal? Equity,
    string EquitySource,
    decimal? FreeMargin,
    bool FreeMarginIsEstimated,
    string FreeMarginSource,
    decimal? MarginLevelPercent,
    string MarginLevelSource);

public static class AccountSummaryMetricsCalculator
{
    public static DerivedAccountSummaryMetrics Calculate(AccountSummary account)
    {
        ArgumentNullException.ThrowIfNull(account);

        decimal? equity = account.BalanceIsAvailable && account.UnrealizedPnlIsAvailable && account.NetUnrealizedPnl.HasValue
            ? account.Balance + account.NetUnrealizedPnl.Value
            : null;
        string equitySource = equity.HasValue
            ? "Odvozeno: Balance + Net Unrealized P/L cTrader; Net P/L nezahrnuje potenciální uzavírací komisi."
            : "Nedostupné: vyžaduje ověřený Balance a úplný Net Unrealized P/L.";

        decimal? freeMargin = equity.HasValue && account.UsedMarginIsAvailable
            ? equity.Value - account.UsedMargin
            : null;
        string freeMarginSource = freeMargin.HasValue
            ? "Odvozeno: Equity − ověřená Used Margin; nejde o samostatné pole API."
            : "Nedostupné: Equity nebo Used Margin nelze bezpečně určit.";

        decimal? marginLevel = freeMargin.HasValue && account.UsedMargin > 0m
            ? equity!.Value / account.UsedMargin * 100m
            : null;
        string marginLevelSource = marginLevel.HasValue
            ? "Odvozeno: Equity / Used Margin × 100; nejde o samostatné pole API."
            : account.UsedMarginIsAvailable && account.UsedMargin == 0m
                ? "Nedefinováno: Used Margin je 0."
                : "Nedostupné: Equity nebo Used Margin nelze bezpečně určit.";

        return new DerivedAccountSummaryMetrics(
            equity,
            equitySource,
            freeMargin,
            freeMargin.HasValue,
            freeMarginSource,
            marginLevel,
            marginLevelSource);
    }
}
