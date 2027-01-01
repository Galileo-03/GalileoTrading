using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed record OpenPositionUsedMarginMapping(
    decimal? Amount,
    ulong? Raw,
    uint? MoneyDigits,
    bool IsAvailable,
    string? UnavailableReason);

public static class OpenPositionUsedMarginMapper
{
    public static OpenPositionUsedMarginMapping Map(
        bool hasUsedMargin,
        ulong rawUsedMargin,
        bool hasMoneyDigits,
        uint moneyDigits)
    {
        ulong? raw = hasUsedMargin ? rawUsedMargin : null;
        uint? digits = hasMoneyDigits ? moneyDigits : null;

        if (!hasUsedMargin)
            return Unavailable(raw, digits, "cTrader nevrátil UsedMargin.");
        if (!hasMoneyDigits)
            return Unavailable(raw, null, "cTrader nevrátil MoneyDigits pro UsedMargin.");
        if (moneyDigits > 28)
            return Unavailable(raw, digits, $"MoneyDigits={moneyDigits} přesahuje bezpečný rozsah decimal.");
        return new OpenPositionUsedMarginMapping(
            rawUsedMargin * Scale(moneyDigits), raw, digits, true, null);
    }

    public static bool TrySumVerified(IReadOnlyList<OpenPosition> positions, out decimal total)
    {
        ArgumentNullException.ThrowIfNull(positions);
        if (positions.Any(position => !position.UsedMarginIsAvailable || !position.UsedMargin.HasValue))
        {
            total = 0m;
            return false;
        }

        total = positions.Sum(position => position.UsedMargin!.Value);
        return true;
    }

    private static OpenPositionUsedMarginMapping Unavailable(ulong? raw, uint? digits, string reason) =>
        new(null, raw, digits, false, reason);

    private static decimal Scale(uint moneyDigits)
    {
        decimal scale = 1m;
        for (uint digit = 0; digit < moneyDigits; digit++)
            scale /= 10m;
        return scale;
    }
}
