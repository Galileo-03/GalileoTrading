namespace GalileoTrading.Models;

public sealed class AppConfig
{
    public string ClientId { get; set; } = "";
    public string ProtectedClientSecret { get; set; } = "";
    public string RedirectUri { get; set; } = "http://127.0.0.1:43821/";
    public string ProtectedRefreshToken { get; set; } = "";
    public bool GlobalAutoTradingEnabled { get; set; }
    public DateTime HistoryFromUtc { get; set; } = DateTime.UtcNow.AddYears(-1);
    public int MainWindowWidth { get; set; }
    public int MainWindowHeight { get; set; }
    public int MainWindowLeft { get; set; }
    public int MainWindowTop { get; set; }
    public bool MainWindowMaximized { get; set; }
    public Dictionary<string, string> GridColumnWidths { get; set; } = [];
    public Dictionary<string, string> GridColumnDisplayOrders { get; set; } = [];
    public Dictionary<string, int> GridColumnHeaderHeights { get; set; } = [];
    public List<InstrumentConfig> Instruments { get; set; } = new();
}

public sealed class CandleRow
{
    /// <summary>UTC open time of the bar; the Close is not available until the bar ends.</summary>
    public DateTime TimeUtc { get; set; }
    public decimal Open { get; set; }
    public decimal High { get; set; }
    public decimal Low { get; set; }
    public decimal Close { get; set; }
    public long TickVolume { get; set; }
}

public sealed record InstrumentFinancialMetadata
{
    public string? MeasurementUnits { get; init; }
    public string MeasurementUnitsSource { get; init; } = "Not returned by the generated cTrader SDK model.";
    public TradingCalendarSnapshot? TradingCalendar { get; init; }
    public long? RawLotSizeProtocol { get; init; }
    public decimal? ContractSizePerLotDerived { get; init; }
    public long? RawMinVolumeProtocol { get; init; }
    public long? RawMaxVolumeProtocol { get; init; }
    public long? RawStepVolumeProtocol { get; init; }
    public int? Digits { get; init; }
    public int? PipPosition { get; init; }
    public decimal? MinimumPriceStep { get; init; }
    public string MinimumPriceStepAvailability { get; init; } = "ProtoOASymbol does not expose a minimum price step; Digits is display precision only.";
    public decimal? SwapLong { get; init; }
    public decimal? SwapShort { get; init; }
    public int? SwapCalculationTypeValue { get; init; }
    public string? SwapCalculationType { get; init; }
    public int? SwapRollover3Days { get; init; }
    public int? SwapPeriodHours { get; init; }
    public int? SwapTimeMinutesUtc { get; init; }
    public int? SkipSwapPeriods { get; init; }
    public bool? ChargeSwapAtWeekends { get; init; }
    public long? RolloverCommissionRaw { get; init; }
    public int? SkipRolloverDays { get; init; }
    public int? RolloverCommission3Days { get; init; }
    public int? CommissionTypeValue { get; init; }
    public string? CommissionType { get; init; }
    public long? PreciseTradingCommissionRateRaw { get; init; }
    public decimal? TradingCommissionRate { get; init; }
    public string? TradingCommissionRateUnit { get; init; }
    public int? MinCommissionTypeValue { get; init; }
    public string? MinCommissionType { get; init; }
    public string? MinCommissionAsset { get; init; }
    public long? PreciseMinCommissionRaw { get; init; }
    public decimal? PreciseMinCommissionAmount { get; init; }
    public int? PnlConversionFeeRateRaw { get; init; }
    public decimal? PnlConversionFeePercent { get; init; }
    public decimal? PnlConversionFeeFraction { get; init; }
    public long? LeverageId { get; init; }
}

public sealed class InstrumentConfig
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int Digits { get; set; }
    public int? PipPosition { get; set; }
    public decimal LotSizeUnits { get; set; }
    public string BaseAssetCode { get; set; } = "";
    public string QuoteAssetCode { get; set; } = "";
    public decimal? ContractSizePerLot { get; set; }
    public decimal? QuoteToAccountCurrencyRate { get; set; }
    public long MinVolume { get; set; }
    public long MaxVolume { get; set; }
    public long StepVolume { get; set; }
    public long LotSize { get; set; }
    public InstrumentFinancialMetadata? FinancialMetadata { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public decimal? MinLots => HasValidVolumeMetadata ? MinVolume / (decimal)LotSize : null;
    [System.Text.Json.Serialization.JsonIgnore]
    public decimal? MaxLots => HasValidVolumeMetadata
        ? (MinVolume + (MaxVolume - MinVolume) / StepVolume * StepVolume) / (decimal)LotSize
        : null;
    [System.Text.Json.Serialization.JsonIgnore]
    public decimal? StepLots => HasValidVolumeMetadata ? StepVolume / (decimal)LotSize : null;
    [System.Text.Json.Serialization.JsonIgnore]
    private bool HasValidVolumeMetadata => LotSize > 0 && MinVolume > 0 && MaxVolume >= MinVolume && StepVolume > 0;
    public decimal? SwapLong { get; set; }
    public decimal? SwapShort { get; set; }
    public string SwapCalculationType { get; set; } = "";
    public int? SwapRollover3Days { get; set; }
    public int? SwapPeriodHours { get; set; }
    public int? SwapTimeMinutes { get; set; }
    public bool? ChargeSwapAtWeekends { get; set; }
    public bool Favorite { get; set; }
    public bool Watch { get; set; }
    public bool AutoTrading { get; set; }
    public bool TradeApprovalEnabled { get; set; }
    public decimal MarginEur { get; set; } = 100m;
    public decimal? PreferredTradeLots { get; set; }
    public decimal SpreadPips { get; set; }
    public decimal StopLossEur { get; set; } = 5m;
    public decimal TakeProfitEur { get; set; } = 10m;
    public string StrategyName { get; set; } = "";
    public Dictionary<string, string> StrategyParameters { get; set; } = new();
}

public sealed class InstrumentCatalogItem
{
    public long Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int Digits { get; set; }
    public int? PipPosition { get; set; }
    public decimal LotSizeUnits { get; set; }
    public string BaseAssetCode { get; set; } = "";
    public string QuoteAssetCode { get; set; } = "";
    public decimal? ContractSizePerLot { get; set; }
    public decimal? QuoteToAccountCurrencyRate { get; set; }
    public decimal? SwapLong { get; set; }
    public decimal? SwapShort { get; set; }
    public string SwapCalculationType { get; set; } = "";
    public int? SwapRollover3Days { get; set; }
    public int? SwapPeriodHours { get; set; }
    public int? SwapTimeMinutes { get; set; }
    public bool? ChargeSwapAtWeekends { get; set; }
    public long MinVolume { get; set; }
    public long MaxVolume { get; set; }
    public long StepVolume { get; set; }
    public long LotSize { get; set; }
    public InstrumentFinancialMetadata? FinancialMetadata { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public decimal? MinLots => HasValidVolumeMetadata ? MinVolume / (decimal)LotSize : null;
    [System.Text.Json.Serialization.JsonIgnore]
    public decimal? MaxLots => HasValidVolumeMetadata
        ? (MinVolume + (MaxVolume - MinVolume) / StepVolume * StepVolume) / (decimal)LotSize
        : null;
    [System.Text.Json.Serialization.JsonIgnore]
    public decimal? StepLots => HasValidVolumeMetadata ? StepVolume / (decimal)LotSize : null;
    [System.Text.Json.Serialization.JsonIgnore]
    private bool HasValidVolumeMetadata => LotSize > 0 && MinVolume > 0 && MaxVolume >= MinVolume && StepVolume > 0;
}

public sealed class AccountSummary
{
    public long AccountId { get; set; }
    public long TraderLogin { get; set; }
    public string Environment { get; set; } = "";
    public string BrokerName { get; set; } = "";
    public string DepositCurrency { get; set; } = "";
    public string AccountType { get; set; } = "";
    public decimal Balance { get; set; }
    public bool BalanceIsAvailable { get; set; }
    public decimal? Equity { get; set; }
    public string EquitySource { get; set; } = "";
    public decimal UsedMargin { get; set; }
    public bool UsedMarginIsAvailable { get; set; }
    public string UsedMarginSource { get; set; } = "";
    public decimal? FreeMargin { get; set; }
    public bool FreeMarginIsEstimated { get; set; }
    public string FreeMarginSource { get; set; } = "";
    public decimal? MarginLevelPercent { get; set; }
    public string MarginLevelSource { get; set; } = "";
    public decimal? GrossUnrealizedPnl { get; set; }
    public decimal? NetUnrealizedPnl { get; set; }
    public bool UnrealizedPnlIsAvailable { get; set; }
    public string UnrealizedPnlStatus { get; set; } = "";
    public uint? UnrealizedPnlMoneyDigits { get; set; }
    public int? OpenPositionCount { get; set; }
    public int MissingUnrealizedPnlPositionCount { get; set; }
    public int DuplicateUnrealizedPnlPositionIdCount { get; set; }
    public int UnexpectedUnrealizedPnlPositionIdCount { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<OpenPosition> OpenPositionsWithUnrealizedPnl { get; set; } = [];
    public decimal ManagerBonus { get; set; }
    public decimal IbBonus { get; set; }
    public decimal NonWithdrawableBonus { get; set; }
    public decimal Leverage { get; set; }
    public bool SwapFree { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
