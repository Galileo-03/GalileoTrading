namespace GalileoTrading.Models;

public sealed class ReversalStrategyParameters
{
    public string StrategyType { get; set; } = "TrendContinuation";
    public decimal MarginPerTradeEur { get; set; } = 100m;
    public decimal EntryMoveEur { get; set; } = 5m;
    public decimal ReversalMoveEur { get; set; } = 4m;
    public int LookbackMinutes { get; set; } = 15;
    public decimal SpreadPrice { get; set; }
    public decimal SpreadPips { get; set; }
    public decimal EffectiveLeverage { get; set; } = 1m;
    public decimal? SwapLong { get; set; }
    public decimal? SwapShort { get; set; }
    public string SwapCalculationType { get; set; } = "";
    public int? SwapRollover3Days { get; set; }
    public int SwapPeriodHours { get; set; } = 24;
    public bool HasSwapPeriodMetadata { get; set; }
    public int SwapTimeMinutes { get; set; }
    public bool HasSwapTimeMetadata { get; set; }
    public bool ChargeSwapAtWeekends { get; set; }
    public bool HasWeekendSwapMetadata { get; set; }
    public int PipPosition { get; set;}
    public int Digits { get; set; }
    public long Volume { get; set; }
    public long LotSize { get; set; }
    public decimal ContractSizePerLot { get; set; }
    public string QuoteCurrency { get; set; } = "";
    public string AccountCurrency { get; set; } = "";
    public decimal? QuoteToAccountCurrencyRate { get; set; }
    public bool SwapFree { get; set; }
    public bool IncludePreviousTradePeriod { get; set; } = true;
    public decimal TakeProfitEur { get; set; } = 10m;
    public decimal TrailingStopEur { get; set; } = 5m;
    public int ConcurrentTrades { get; set; } = 1;
}

public sealed class BacktestTrade
{
    public int TradeNumber { get; set; }
    public DateTime EntryTimeUtc { get; set; }
    public DateTime ExitTimeUtc { get; set; }
    public string Side { get; set; } = "";
    public decimal EntryPrice { get; set; }
    public decimal ExitPrice { get; set; }
    public decimal EntryMarketPrice { get; set; }
    public decimal ExitMarketPrice { get; set; }
    public decimal EntryEur { get; set; }
    public decimal SpreadPrice { get; set; }
    public decimal SpreadPips { get; set; }
    public decimal SpreadEur { get; set; }
    public decimal MarginEur { get; set; }
    public decimal PositionNotionalEur { get; set; }
    public decimal GrossProfitEur { get; set; }
    public decimal ProfitEur { get; set; }
    public decimal CumulativeProfitEur { get; set; }
    public decimal SwapEur { get; set; }
    public decimal EffectiveLeverage { get; set; }
    public string ExitReason { get; set; } = "";
    public decimal EntryReferencePrice { get; set; }
    public DateTime EntryReferenceTimeUtc { get; set; }
    public decimal? ReversalReferencePrice { get; set; }
    public DateTime? ReversalReferenceTimeUtc { get; set; }
    public DateTime? TrailingPeakTimeUtc { get; set; }
    public decimal? TrailingPeakPrice { get; set; }
    public decimal EntryMovePercent { get; set; }
    public decimal EntryChangePercent { get; set; }
    public string EntryReason { get; set; } = "";
    public decimal ExitReferencePrice { get; set; }
    public decimal GivebackEur { get; set; }
    public decimal ExitChangePercent { get; set; }
    public decimal TrailingReferencePrice { get; set; }
    public decimal MaximumProfitEur { get; set; }
    public decimal MaximumLossEur { get; set; }
    public decimal DurationHours { get; set; }
}

public sealed class BacktestResult
{
    public string StrategyName { get; set; } = "";
    public ReversalStrategyParameters Parameters { get; set; } = new();
    public decimal StartingFreeMarginEur { get; set; }
    public decimal FinalFreeMarginEur { get; set; }
    public decimal NetProfitEur { get; set; }
    public decimal ReturnPercent { get; set; }
    public int TradeCount { get; set; }
    public int WinningTrades { get; set; }
    public decimal WinRatePercent { get; set; }
    public decimal MaximumDrawdownEur { get; set; }
    public IReadOnlyList<BacktestTrade> Trades { get; set; } = [];
}
