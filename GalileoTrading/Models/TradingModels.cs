namespace GalileoTrading.Models;

public sealed record SpotQuote(decimal? Bid, decimal? Ask, DateTimeOffset ReceivedAtUtc);

public sealed record DemoTradeReceipt(
    long PositionId,
    decimal EntryPrice,
    long ExecutedVolume,
    decimal? StopLoss,
    decimal? TakeProfit);
