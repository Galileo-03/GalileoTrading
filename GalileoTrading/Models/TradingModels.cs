namespace GalileoTrading.Models;

public sealed record SpotQuote(decimal? Bid, decimal? Ask, DateTimeOffset ReceivedAtUtc);

public sealed record DemoTradeReceipt(
    long PositionId,
    decimal EntryPrice,
    long ExecutedVolume,
    decimal? StopLoss,
    decimal? TakeProfit);

public sealed record ExpectedMargin(long Volume, decimal BuyMargin, decimal SellMargin);

public sealed record OpenPosition(
    long PositionId,
    long SymbolId,
    string SymbolCode,
    string Side,
    long Volume,
    decimal EntryPrice,
    decimal? StopLoss,
    decimal? TakeProfit,
    decimal UsedMargin,
    DateTimeOffset OpenedAtUtc);
