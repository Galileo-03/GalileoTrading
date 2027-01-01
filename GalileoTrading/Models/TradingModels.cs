namespace GalileoTrading.Models;

public sealed record SpotQuote(decimal? Bid, decimal? Ask, DateTimeOffset ReceivedAtUtc);

public sealed record DemoTradeReceipt(
    long PositionId,
    decimal EntryPrice,
    long ExecutedVolume,
    decimal? StopLoss,
    decimal? TakeProfit);

public sealed record ExpectedMargin(long Volume, decimal BuyMargin, decimal SellMargin)
{
    public long? RawBuyMargin { get; init; }
    public long? RawSellMargin { get; init; }
    public uint? MoneyDigits { get; init; }

    public static ExpectedMargin FromProtocol(long volume, long rawBuyMargin, long rawSellMargin, uint moneyDigits)
    {
        if (volume <= 0)
            throw new ArgumentOutOfRangeException(nameof(volume));
        if (rawBuyMargin < 0)
            throw new ArgumentOutOfRangeException(nameof(rawBuyMargin), "Protocol margin values cannot be negative.");
        if (rawSellMargin < 0)
            throw new ArgumentOutOfRangeException(nameof(rawSellMargin), "Protocol margin values cannot be negative.");
        if (moneyDigits > 28)
            throw new ArgumentOutOfRangeException(nameof(moneyDigits), "MoneyDigits exceeds the supported decimal scale.");

        decimal scale = 1m;
        for (uint digit = 0; digit < moneyDigits; digit++)
            scale /= 10m;

        return new ExpectedMargin(volume, rawBuyMargin * scale, rawSellMargin * scale)
        {
            RawBuyMargin = rawBuyMargin,
            RawSellMargin = rawSellMargin,
            MoneyDigits = moneyDigits
        };
    }
}

public sealed record DynamicLeverageTierSnapshot(long MaxUsdVolumeCents, int RawLeverageCents)
{
    public decimal Leverage => RawLeverageCents / 100m;
}

public sealed record InstrumentLeverageProfile(
    long? LeverageId,
    decimal AccountLeverage,
    decimal EffectiveConservativeLeverage,
    IReadOnlyList<DynamicLeverageTierSnapshot> Tiers);

public sealed record OpenPosition(
    long PositionId,
    long SymbolId,
    string SymbolCode,
    string Side,
    long Volume,
    decimal EntryPrice,
    decimal? StopLoss,
    decimal? TakeProfit,
    decimal? UsedMargin,
    DateTimeOffset OpenedAtUtc)
{
    public bool UsedMarginIsAvailable { get; init; } = UsedMargin.HasValue;
    public ulong? UsedMarginRaw { get; init; }
    public uint? UsedMarginMoneyDigits { get; init; }
    public string? UsedMarginUnavailableReason { get; init; }
    public decimal? GrossUnrealizedPnl { get; init; }
    public decimal? NetUnrealizedPnl { get; init; }
    public long? GrossUnrealizedPnlRaw { get; init; }
    public long? NetUnrealizedPnlRaw { get; init; }
    public uint? UnrealizedPnlMoneyDigits { get; init; }
    public bool UnrealizedPnlIsAvailable { get; init; }
    public string? UnrealizedPnlUnavailableReason { get; init; }
    public DateTimeOffset? UnrealizedPnlUpdatedAtUtc { get; init; }
}
