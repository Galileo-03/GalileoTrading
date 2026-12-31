using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed class ReversalBacktester
{
    private const decimal ExposureMismatchThresholdPercent = 5m;

    public BacktestResult Run(
        IEnumerable<CandleRow> candles,
        decimal startingFreeMarginEur,
        ReversalStrategyParameters parameters,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(candles);
        ArgumentNullException.ThrowIfNull(parameters);
        if (startingFreeMarginEur <= 0m)
            throw new ArgumentOutOfRangeException(nameof(startingFreeMarginEur), "Počáteční kapitál musí být kladný.");
        if (parameters.MarginPerTradeEur <= 0m || parameters.EntryMoveEur < 0m || parameters.ReversalMoveEur < 0m ||
            parameters.SpreadPrice < 0m || parameters.SpreadPips < 0m || parameters.EffectiveLeverage <= 0m ||
            parameters.StopLossEur < 0m || parameters.TakeProfitEur < 0m ||
            parameters.TrailingStopEur < 0m || parameters.LookbackMinutes < 1)
            throw new ArgumentOutOfRangeException(nameof(parameters), "Marže musí být kladná, ostatní parametry nezáporné a referenční období alespoň jedna minuta.");
        if (!TradeEconomicsCalculator.IsValidVolume(parameters.Volume, parameters.LotSize,
                parameters.MinVolume, parameters.MaxVolume, parameters.StepVolume))
            throw new InvalidOperationException(
                $"Instrument {parameters.InstrumentCode}: objem {parameters.Volume} neodpovídá platným metadatům lotu/minima/maxima/kroku.");
        if (parameters.ContractSizePerLot <= 0m)
            throw new InvalidOperationException(
                $"Instrument {parameters.InstrumentCode}: contract size jednoho lotu není dostupný; backtest P/L nelze bezpečně spočítat.");
        if (string.IsNullOrWhiteSpace(parameters.QuoteCurrency))
            throw new InvalidOperationException($"Instrument {parameters.InstrumentCode}: chybí měna kotace (QuoteAssetCode).");
        if (string.IsNullOrWhiteSpace(parameters.AccountCurrency))
            throw new InvalidOperationException($"Instrument {parameters.InstrumentCode}: chybí měna depozitního účtu.");
        if (!parameters.QuoteCurrency.Equals(parameters.AccountCurrency, StringComparison.OrdinalIgnoreCase) &&
            parameters.HistoricalCurrencyRates is null)
            throw new InvalidOperationException(
                $"Instrument {parameters.InstrumentCode}: chybí historická M1 řada pro převod {parameters.QuoteCurrency}/{parameters.AccountCurrency}; skalární ani aktuální kurz není pro historický backtest povolen.");
        if (parameters.StrategyType is not ("TrendContinuation" or "ReversalEntry"))
            throw new ArgumentException($"Nepodporovaný typ strategie '{parameters.StrategyType}'.", nameof(parameters));
        bool isReversalStrategy = parameters.StrategyType == "ReversalEntry";
        string strategyName = isReversalStrategy ? "Vstup po obratu" : "Pokračování v trendu";
        string swapStatus;
        if (parameters.SwapFree)
            swapStatus = "Swapy: účet je swap-free; swapy nejsou účtovány.";
        else if (!parameters.SwapLong.HasValue || !parameters.SwapShort.HasValue ||
                 string.IsNullOrWhiteSpace(parameters.SwapCalculationType))
            swapStatus = "Swapy: nebyla získána úplná metadata; swapy nebyly započítány a jsou explicitně označeny jako neověřené.";
        else
            swapStatus = "Swapy: model cTrader metadat a rollover pravidel.";
        if (parameters.MarginPerTradeEur > startingFreeMarginEur)
            throw new ArgumentOutOfRangeException(nameof(parameters), "Marže na obchod převyšuje počáteční kapitál simulace.");

        var ordered = candles
            .OrderBy(c => c.TimeUtc)
            .GroupBy(c => c.TimeUtc)
            .Select(g => g.First())
            .ToArray();
        foreach (var candle in ordered)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (candle.TimeUtc.Kind != DateTimeKind.Utc)
                throw new InvalidOperationException($"Svíčka {candle.TimeUtc:O} nemá časovou značku UTC.");
            if (candle.Open <= 0m || candle.High <= 0m || candle.Low <= 0m || candle.Close <= 0m ||
                candle.High < candle.Low || candle.High < candle.Open || candle.High < candle.Close ||
                candle.Low > candle.Open || candle.Low > candle.Close)
                throw new InvalidOperationException($"Svíčka {candle.TimeUtc:O} obsahuje neplatné nebo nekonzistentní OHLC ceny.");
        }
        if (!parameters.QuoteCurrency.Equals(parameters.AccountCurrency, StringComparison.OrdinalIgnoreCase) &&
            parameters.HistoricalCurrencyRates is not null)
        {
            foreach (var candle in ordered)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    _ = GetHistoricalQuoteToAccountCurrencyRate(parameters, candle.TimeUtc);
                }
                catch (InvalidOperationException exception)
                {
                    throw new InvalidOperationException($"Instrument {parameters.InstrumentCode}: {exception.Message}", exception);
                }
            }
        }
        var trades = new List<BacktestTrade>();
        PendingTrade? pendingEntry = null;
        decimal equity = startingFreeMarginEur;
        decimal peakEquity = equity;
        decimal maximumDrawdown = 0m;
        var active = new List<ActiveTrade>();
        var minimums = new LinkedList<int>();
        var maximums = new LinkedList<int>();
        int signalStartIndex = 0;
        int? lastBuyReferenceIndex = null;
        int? lastSellReferenceIndex = null;
        int? lastReversalReferenceIndex = null;
        ReversalEntryState? reversalState = null;

        if (ordered.Length < 2)
        {
            return new BacktestResult
            {
                StrategyName = strategyName,
                Parameters = parameters,
                StartingFreeMarginEur = startingFreeMarginEur,
                FinalFreeMarginEur = startingFreeMarginEur,
                Trades = trades
            };
        }

        int lookbackMinutes = Math.Max(1, parameters.LookbackMinutes);
        int concurrentLimit = Math.Max(1, parameters.ConcurrentTrades);
        for (int candleIndex = 0; candleIndex < ordered.Length; candleIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candle = ordered[candleIndex];
            decimal close = candle.Close;

            if (pendingEntry is not null)
            {
                decimal pendingReservedMargin = active.Sum(trade => trade.MarginEur);
                decimal pendingAvailableMargin = equity + active.Sum(trade => trade.CurrentProfit) - pendingReservedMargin;
                if (active.Count < concurrentLimit && pendingEntry.MarginEur <= pendingAvailableMargin)
                {
                    decimal entryMidPrice = candle.Open;
                    string pendingSide = pendingEntry.Side;
                    decimal entryPrice = GetExecutionPrice(entryMidPrice, pendingSide, parameters.SpreadPrice, isEntry: true);
                    decimal exitOnEntryPrice = GetExecutionPrice(entryMidPrice, pendingSide, parameters.SpreadPrice, isEntry: false);
                    var entryFxConversion = GetHistoricalQuoteToAccountCurrencyConversion(parameters, candle.TimeUtc);
                    decimal? entryQuoteToAccountCurrencyRate = GetHistoricalQuoteToAccountCurrencyRate(parameters, candle.TimeUtc);
                    decimal initialProfit = TradeEconomicsCalculator.CalculatePriceProfitEur(
                        pendingSide, pendingEntry.Volume, pendingEntry.LotSize, pendingEntry.ContractSizePerLot,
                        entryPrice, exitOnEntryPrice, pendingEntry.QuoteCurrency, pendingEntry.AccountCurrency,
                        entryQuoteToAccountCurrencyRate);
                    active.Add(new ActiveTrade
                    {
                        EntryTime = candle.TimeUtc,
                        LastSwapCheckTimeUtc = candle.TimeUtc,
                        Side = pendingSide,
                        EntryPrice = entryPrice,
                        EntryMidPrice = entryMidPrice,
                        EntryCandleOpen = candle.Open,
                        EntryCandleHigh = candle.High,
                        EntryCandleLow = candle.Low,
                        EntryCandleClose = candle.Close,
                        EntryReference = pendingEntry.Reference,
                        EntryReferenceTimeUtc = pendingEntry.ReferenceTimeUtc,
                        ReversalReference = pendingEntry.ReversalReference,
                        ReversalReferenceTimeUtc = pendingEntry.ReversalReferenceTimeUtc,
                        EntryMovePercent = pendingEntry.MovePercent,
                        EntryChangePercent = pendingEntry.MovePercent,
                        EntryReason = pendingEntry.EntryReason,
                        EntryEur = pendingEntry.EntryEur,
                        MarginEur = pendingEntry.MarginEur,
                        EffectiveLeverage = parameters.EffectiveLeverage,
                        Volume = pendingEntry.Volume,
                        LotSize = pendingEntry.LotSize,
                        ContractSizePerLot = pendingEntry.ContractSizePerLot,
                        QuoteCurrency = pendingEntry.QuoteCurrency,
                        AccountCurrency = pendingEntry.AccountCurrency,
                        EntryQuoteToAccountCurrencyRate = entryQuoteToAccountCurrencyRate,
                        EntryFxSourceRate = entryFxConversion?.SourceRate,
                        CurrentProfit = initialProfit,
                        PeakProfit = initialProfit,
                        PeakProfitAtPreviousCandle = initialProfit,
                        PeakProfitTimeUtc = candle.TimeUtc,
                        PeakProfitPrice = entryMidPrice,
                        MaximumProfitEur = Math.Max(0m, initialProfit),
                        MaximumLossEur = Math.Max(0m, -initialProfit),
                        TrailingReferencePrice = entryMidPrice
                    });
                    active[^1].InitialStopLossPrice = parameters.StopLossEur > 0m
                        ? GetMarketPriceAtProfit(active[^1], -parameters.StopLossEur, parameters.SpreadPrice,
                            parameters, candle.TimeUtc)
                        : 0m;
                    active[^1].StopLossAlreadyCrossedAtEntryOpen = active[^1].InitialStopLossPrice > 0m &&
                        (pendingSide == "BUY"
                            ? entryMidPrice <= active[^1].InitialStopLossPrice
                            : entryMidPrice >= active[^1].InitialStopLossPrice);
                }
                pendingEntry = null;
            }
            DateTime rollingStart = candle.TimeUtc.AddMinutes(-lookbackMinutes);
            while (minimums.Count > 0 &&
                   (minimums.First!.Value < signalStartIndex || ordered[minimums.First.Value].TimeUtc < rollingStart))
                minimums.RemoveFirst();
            while (maximums.Count > 0 &&
                   (maximums.First!.Value < signalStartIndex || ordered[maximums.First.Value].TimeUtc < rollingStart))
                maximums.RemoveFirst();

            bool tradeClosed = false;
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var trade = active[i];
                decimal? swapFxRate = GetHistoricalQuoteToAccountCurrencyRate(parameters, candle.TimeUtc);
                trade.AccruedSwapEur += TradeEconomicsCalculator.CalculateSwapEur(
                    parameters, trade.Side, trade.Volume, trade.LotSize, trade.ContractSizePerLot,
                    trade.EntryMidPrice, trade.QuoteCurrency, trade.AccountCurrency, swapFxRate,
                    trade.LastSwapCheckTimeUtc, candle.TimeUtc);
                trade.LastSwapCheckTimeUtc = candle.TimeUtc;

                trade.TrailingActiveAtCandleStart = trade.TrailingActiveForNextCandle;
                trade.TrailingLevelForCandle = trade.TrailingLevelForNextCandle;
                trade.NewPeakProfitDuringCandle = trade.PeakProfit;

                decimal closeExitPrice = GetExecutionPrice(close, trade.Side, parameters.SpreadPrice, isEntry: false);
                DateTime closeTimeUtc = candle.TimeUtc.AddMinutes(1);
                decimal closePnl = CalculateTradePriceProfit(trade, closeExitPrice, parameters, closeTimeUtc)
                    + trade.AccruedSwapEur;
                decimal favorableMarketPrice = trade.Side == "BUY" ? candle.High : candle.Low;
                decimal favorableExitPrice = GetExecutionPrice(favorableMarketPrice, trade.Side, parameters.SpreadPrice, isEntry: false);
                decimal favorablePnl = CalculateTradePriceProfit(trade, favorableExitPrice, parameters, candle.TimeUtc)
                    + trade.AccruedSwapEur;
                decimal adverseMarketPrice = trade.Side == "BUY" ? candle.Low : candle.High;
                decimal adverseExitPrice = GetExecutionPrice(adverseMarketPrice, trade.Side, parameters.SpreadPrice, isEntry: false);
                decimal adversePnl = CalculateTradePriceProfit(trade, adverseExitPrice, parameters, candle.TimeUtc)
                    + trade.AccruedSwapEur;
                trade.CurrentProfit = closePnl;

                trade.MaximumLossEur = Math.Max(trade.MaximumLossEur, Math.Max(0m, -Math.Min(adversePnl, closePnl)));
                trade.NewPeakProfitDuringCandle = Math.Max(trade.PeakProfit, Math.Max(favorablePnl, closePnl));
                trade.MaximumProfitEur = Math.Max(trade.MaximumProfitEur, Math.Max(0m, trade.NewPeakProfitDuringCandle));
                if (trade.NewPeakProfitDuringCandle > trade.PeakProfitAtPreviousCandle)
                {
                    trade.PeakProfit = trade.NewPeakProfitDuringCandle;
                    trade.PeakProfitTimeUtc = candle.TimeUtc;
                    trade.PeakProfitPrice = favorablePnl >= closePnl ? favorableMarketPrice : close;
                    trade.TrailingReferencePrice = trade.PeakProfitPrice;
                }

                var exitCandidates = new List<ExitCandidate>();
                decimal? takeProfitLevelMarketPrice = null;
                if (parameters.TakeProfitEur > 0m)
                {
                    takeProfitLevelMarketPrice = GetMarketPriceAtProfit(trade,
                        parameters.TakeProfitEur - trade.AccruedSwapEur,
                        parameters.SpreadPrice, parameters, candle.TimeUtc);
                    AddExitCandidate(exitCandidates, trade, candle, takeProfitLevelMarketPrice.Value, "TP", true,
                        parameters, candle.TimeUtc);
                }
                trade.LastTakeProfitLevelMarketPrice = takeProfitLevelMarketPrice;
                if (parameters.StopLossEur > 0m && trade.InitialStopLossPrice > 0m)
                    AddExitCandidate(exitCandidates, trade, candle, trade.InitialStopLossPrice, "Stop Loss", false,
                        parameters, candle.TimeUtc);
                decimal? trailingStopLevelMarketPrice = trade.TrailingActiveAtCandleStart
                    ? trade.TrailingLevelForCandle
                    : null;
                trade.LastTrailingStopLevelMarketPrice = trailingStopLevelMarketPrice;
                if (trade.TrailingActiveAtCandleStart)
                    AddExitCandidate(exitCandidates, trade, candle, trade.TrailingLevelForCandle, "Trailing SL", false,
                        parameters, candle.TimeUtc);

                ExitCandidate? selectedExit = exitCandidates.OrderBy(candidate => candidate.ProfitEur).FirstOrDefault();
                if (selectedExit is null)
                {
                    trade.TrailingActiveForNextCandle = parameters.TrailingStopEur > 0m &&
                        trade.PeakProfit >= parameters.TrailingStopEur;
                    trade.TrailingLevelForNextCandle = trade.TrailingActiveForNextCandle
                        ? GetMarketPriceAtProfit(trade,
                            trade.PeakProfit - parameters.TrailingStopEur - trade.AccruedSwapEur,
                            parameters.SpreadPrice, parameters, closeTimeUtc)
                        : 0m;
                    trade.PeakProfitAtPreviousCandle = trade.PeakProfit;
                    continue;
                }

                string reason = selectedExit.Reason;
                decimal exitMarketPrice = selectedExit.MarketPrice;
                decimal exitPrice = selectedExit.ExecutionPrice;
                decimal exitPnl = selectedExit.ProfitEur;
                trade.PeakProfit = trade.NewPeakProfitDuringCandle;

                equity += exitPnl;
                var exitFxConversion = GetHistoricalQuoteToAccountCurrencyConversion(parameters, candle.TimeUtc);
                decimal marginLeverageNotional = trade.MarginEur * trade.EffectiveLeverage;
                decimal contractNotional = CalculateContractNotionalEur(trade, trade.EntryQuoteToAccountCurrencyRate);
                decimal exposureDifferencePercent = CalculateExposureDifferencePercent(
                    contractNotional, marginLeverageNotional);
                decimal exitChange = trade.EntryMidPrice == 0m ? 0m :
                    (exitMarketPrice - trade.EntryMidPrice) / trade.EntryMidPrice * 100m;
                if (trade.Side == "SELL") exitChange = -exitChange;
                trades.Add(new BacktestTrade
                {
                    TradeNumber = trades.Count + 1,
                    InstrumentCode = parameters.InstrumentCode,
                    EntryTimeUtc = trade.EntryTime,
                    ExitTimeUtc = candle.TimeUtc,
                    Side = trade.Side,
                    QuoteCurrency = trade.QuoteCurrency,
                    AccountCurrency = trade.AccountCurrency,
                    EntryQuoteToAccountCurrencyRate = trade.EntryQuoteToAccountCurrencyRate,
                    QuoteToAccountCurrencyRate = GetHistoricalQuoteToAccountCurrencyRate(parameters, candle.TimeUtc),
                    EntryFxSourceTimeUtc = trade.EntryFxSourceRate?.TimeUtc,
                    EntryFxAvailableAtUtc = trade.EntryFxSourceRate?.AvailableAtUtc,
                    EntryFxSourceClose = trade.EntryFxSourceRate?.Close,
                    EntryFxSourceSymbolId = parameters.HistoricalCurrencyRates?.SourceSymbolId,
                    EntryFxSourceSymbolCode = parameters.HistoricalCurrencyRates?.SourceSymbolCode,
                    EntryFxSourceIsInverse = parameters.HistoricalCurrencyRates?.SourceIsInverse ?? false,
                    ExitFxSourceTimeUtc = exitFxConversion?.SourceRate?.TimeUtc,
                    ExitFxAvailableAtUtc = exitFxConversion?.SourceRate?.AvailableAtUtc,
                    ExitFxSourceClose = exitFxConversion?.SourceRate?.Close,
                    ExitFxSourceSymbolId = parameters.HistoricalCurrencyRates?.SourceSymbolId,
                    ExitFxSourceSymbolCode = parameters.HistoricalCurrencyRates?.SourceSymbolCode,
                    ExitFxSourceIsInverse = parameters.HistoricalCurrencyRates?.SourceIsInverse ?? false,
                    FxRateUsedFromCompletedPriorCandle = trade.EntryFxSourceRate is not null ||
                        exitFxConversion?.SourceRate is not null,
                    Volume = trade.Volume,
                    Lots = TradeEconomicsCalculator.CalculateLots(trade.Volume, trade.LotSize),
                    LotSize = trade.LotSize,
                    ContractSizePerLot = trade.ContractSizePerLot,
                    EntryPrice = trade.EntryPrice,
                    ExitPrice = exitPrice,
                    EntryMarketPrice = trade.EntryMidPrice,
                    ExitMarketPrice = exitMarketPrice,
                    EntryCandleOpen = trade.EntryCandleOpen,
                    EntryCandleHigh = trade.EntryCandleHigh,
                    EntryCandleLow = trade.EntryCandleLow,
                    EntryCandleClose = trade.EntryCandleClose,
                    ExitCandleOpen = candle.Open,
                    ExitCandleHigh = candle.High,
                    ExitCandleLow = candle.Low,
                    ExitCandleClose = candle.Close,
                    InitialStopLossEur = parameters.StopLossEur,
                    InitialStopLossLevelMarketPrice = trade.InitialStopLossPrice > 0m
                        ? trade.InitialStopLossPrice
                        : null,
                    StopLossAlreadyCrossedAtEntryOpen = trade.StopLossAlreadyCrossedAtEntryOpen,
                    TakeProfitEur = parameters.TakeProfitEur,
                    TakeProfitLevelMarketPrice = takeProfitLevelMarketPrice,
                    TrailingStopEur = parameters.TrailingStopEur,
                    TrailingStopLevelMarketPrice = trailingStopLevelMarketPrice,
                    ExitLevelMarketPrice = selectedExit.LevelMarketPrice,
                    TriggeredExitReasons = string.Join(", ", exitCandidates.Select(candidate => candidate.Reason).Distinct()),
                    StopLossAndTakeProfitBothHit = exitCandidates.Any(candidate => candidate.Reason == "Stop Loss") &&
                        exitCandidates.Any(candidate => candidate.Reason == "TP"),
                    EntryEur = trade.EntryEur,
                    SpreadPrice = parameters.SpreadPrice,
                    SpreadPips = parameters.SpreadPips,
                    SpreadEur = TradeEconomicsCalculator.CalculateSpreadCostEur(
                        trade.Volume, trade.LotSize, trade.ContractSizePerLot, parameters.SpreadPrice,
                        trade.QuoteCurrency, trade.AccountCurrency,
                        GetHistoricalQuoteToAccountCurrencyRate(parameters, candle.TimeUtc)),
                    MarginEur = trade.MarginEur,
                    PositionNotionalEur = contractNotional,
                    MarginLeverageNotionalEstimateEur = marginLeverageNotional,
                    ExposureDifferencePercent = exposureDifferencePercent,
                    ExposureMetadataFromCTrader = parameters.InstrumentMetadataFromCTrader,
                    ExposureDifferenceExceedsThreshold = Math.Abs(exposureDifferencePercent) > ExposureMismatchThresholdPercent,
                    IsGapExit = selectedExit.IsGapFill,
                    GapPriceDifference = selectedExit.IsGapFill
                        ? selectedExit.MarketPrice - selectedExit.LevelMarketPrice : 0m,
                    MultipleExitLevelsHit = exitCandidates.Select(candidate => candidate.Reason).Distinct().Count() > 1,
                    GrossPriceProfitEur = CalculateGrossPriceProfit(trade, exitMarketPrice, parameters, candle.TimeUtc),
                    GrossProfitEur = exitPnl - trade.AccruedSwapEur,
                    ProfitEur = exitPnl,
                    CumulativeProfitEur = 0m,
                    SwapEur = trade.AccruedSwapEur,
                    EffectiveLeverage = trade.EffectiveLeverage,
                    ExitReason = reason,
                    EntryReferencePrice = trade.EntryReference,
                    EntryReferenceTimeUtc = trade.EntryReferenceTimeUtc,
                    ReversalReferencePrice = trade.ReversalReferenceTimeUtc.HasValue ? trade.ReversalReference : null,
                    ReversalReferenceTimeUtc = trade.ReversalReferenceTimeUtc,
                    TrailingPeakTimeUtc = reason == "Trailing SL" ? trade.PeakProfitTimeUtc : null,
                    TrailingPeakPrice = reason == "Trailing SL" ? trade.PeakProfitPrice : null,
                    EntryMovePercent = trade.EntryMovePercent,
                    EntryChangePercent = trade.EntryChangePercent,
                    EntryReason = trade.EntryReason,
                    ExitReferencePrice = trade.EntryPrice,
                    GivebackEur = trade.PeakProfit - exitPnl,
                    ExitChangePercent = exitChange,
                    TrailingReferencePrice = trade.TrailingReferencePrice,
                    MaximumProfitEur = trade.MaximumProfitEur,
                    MaximumLossEur = trade.MaximumLossEur,
                    DurationMinutes = (decimal)(candle.TimeUtc - trade.EntryTime).TotalMinutes,
                    DurationHours = (decimal)(candle.TimeUtc - trade.EntryTime).TotalHours
                });
                active.RemoveAt(i);
                tradeClosed = true;
            }

            decimal markedEquity = equity + active.Sum(trade => trade.CurrentProfit);
            if (markedEquity > peakEquity) peakEquity = markedEquity;
            decimal markedDrawdown = peakEquity - markedEquity;
            if (markedDrawdown > maximumDrawdown) maximumDrawdown = markedDrawdown;

            if (tradeClosed)
            {
                if (!parameters.IncludePreviousTradePeriod)
                {
                    signalStartIndex = candleIndex + 1;
                    lastBuyReferenceIndex = null;
                    lastSellReferenceIndex = null;
                    lastReversalReferenceIndex = null;
                    reversalState = null;
                }
                AddReferenceCandle(ordered, candleIndex, signalStartIndex, minimums, maximums);
                continue;
            }
            if (candleIndex == 0 || candleIndex == ordered.Length - 1 || minimums.Count == 0 || maximums.Count == 0)
            {
                AddReferenceCandle(ordered, candleIndex, signalStartIndex, minimums, maximums);
                continue;
            }

            decimal reservedMargin = active.Sum(trade => trade.MarginEur);
            decimal availableMargin = equity + active.Sum(trade => trade.CurrentProfit) - reservedMargin;
            decimal margin = parameters.MarginPerTradeEur;
            if (margin > availableMargin)
            {
                AddReferenceCandle(ordered, candleIndex, signalStartIndex, minimums, maximums);
                continue;
            }
            int lowIndex = minimums.First!.Value;
            int highIndex = maximums.First!.Value;
            decimal low = GetReferenceLow(ordered, lowIndex, signalStartIndex);
            decimal high = GetReferenceHigh(ordered, highIndex, signalStartIndex);
            DateTime signalAvailableAtUtc = candle.TimeUtc.AddMinutes(1);
            decimal upwardMoveEur = CalculateDirectionalMoveEur(parameters, low, close, signalAvailableAtUtc, upward: true);
            decimal downwardMoveEur = CalculateDirectionalMoveEur(parameters, high, close, signalAvailableAtUtc, upward: false);

            bool openBuy;
            decimal reference;
            int referenceIndex;
            decimal entryEur;
            decimal reversalReference = 0m;
            int? reversalReferenceIndex = null;
            string entryReason;
            if (isReversalStrategy)
            {
                var signal = EvaluateReversalEntry(ordered, candle, candleIndex, low, lowIndex, upwardMoveEur,
                    high, highIndex, downwardMoveEur, parameters, lastReversalReferenceIndex, ref reversalState);
                if (signal is null)
                {
                    AddReferenceCandle(ordered, candleIndex, signalStartIndex, minimums, maximums);
                    continue;
                }

                openBuy = signal.Value.OpenBuy;
                reference = signal.Value.FirstReferencePrice;
                referenceIndex = signal.Value.FirstReferenceIndex;
                entryEur = signal.Value.FirstMoveEur;
                reversalReference = signal.Value.ReversalReferencePrice;
                reversalReferenceIndex = signal.Value.ReversalReferenceIndex;
                entryReason = signal.Value.Description;
            }
            else
            {
                bool buySignal = upwardMoveEur > parameters.EntryMoveEur && lowIndex != lastBuyReferenceIndex;
                bool sellSignal = downwardMoveEur > parameters.EntryMoveEur && highIndex != lastSellReferenceIndex;
                if (!buySignal && !sellSignal)
                {
                    AddReferenceCandle(ordered, candleIndex, signalStartIndex, minimums, maximums);
                    continue;
                }

                openBuy = buySignal && (!sellSignal || upwardMoveEur >= downwardMoveEur);
                reference = openBuy ? low : high;
                referenceIndex = openBuy ? lowIndex : highIndex;
                entryEur = openBuy ? upwardMoveEur : downwardMoveEur;
                entryReason = openBuy
                    ? $"Růst od minima {upwardMoveEur:N2} EUR – BUY"
                    : $"Pokles od maxima {downwardMoveEur:N2} EUR – SELL";
                if (openBuy) lastBuyReferenceIndex = lowIndex;
                else lastSellReferenceIndex = highIndex;
            }

            if (active.Count >= concurrentLimit)
            {
                AddReferenceCandle(ordered, candleIndex, signalStartIndex, minimums, maximums);
                continue;
            }

            if (isReversalStrategy)
            {
                lastReversalReferenceIndex = referenceIndex;
                reversalState = null;
            }
            string side = openBuy ? "BUY" : "SELL";
            decimal movePercent = reference == 0m ? 0m : Math.Abs(close - reference) / reference * 100m;
            pendingEntry = new PendingTrade
            {
                Side = side,
                Reference = reference,
                ReferenceTimeUtc = ordered[referenceIndex].TimeUtc,
                ReversalReference = reversalReference,
                ReversalReferenceTimeUtc = reversalReferenceIndex.HasValue
                    ? ordered[reversalReferenceIndex.Value].TimeUtc : null,
                MovePercent = movePercent,
                EntryReason = entryReason,
                EntryEur = entryEur,
                MarginEur = margin,
                Volume = parameters.Volume,
                LotSize = parameters.LotSize,
                ContractSizePerLot = parameters.ContractSizePerLot,
                QuoteCurrency = parameters.QuoteCurrency,
                AccountCurrency = parameters.AccountCurrency
            };
            AddReferenceCandle(ordered, candleIndex, signalStartIndex, minimums, maximums);
        }

        var lastCandle = ordered[^1];
        foreach (var trade in active)
        {
            DateTime endOfHistoryTimeUtc = lastCandle.TimeUtc.AddMinutes(1);
            decimal exitPrice = GetExecutionPrice(lastCandle.Close, trade.Side, parameters.SpreadPrice, isEntry: false);
            decimal priceProfit = CalculateTradePriceProfit(trade, exitPrice, parameters, endOfHistoryTimeUtc);
            decimal pnl = priceProfit + trade.AccruedSwapEur;
            decimal exitChange = (lastCandle.Close - trade.EntryMidPrice) / trade.EntryMidPrice * 100m;
            if (trade.Side == "SELL") exitChange = -exitChange;
            var exitFxConversion = GetHistoricalQuoteToAccountCurrencyConversion(parameters, endOfHistoryTimeUtc);
            decimal marginLeverageNotional = trade.MarginEur * trade.EffectiveLeverage;
            decimal contractNotional = CalculateContractNotionalEur(trade, trade.EntryQuoteToAccountCurrencyRate);
            decimal exposureDifferencePercent = CalculateExposureDifferencePercent(
                contractNotional, marginLeverageNotional);
            equity += pnl;
            trades.Add(new BacktestTrade
            {
                TradeNumber = trades.Count + 1,
                InstrumentCode = parameters.InstrumentCode,
                EntryTimeUtc = trade.EntryTime,
                ExitTimeUtc = endOfHistoryTimeUtc,
                Side = trade.Side,
                QuoteCurrency = trade.QuoteCurrency,
                AccountCurrency = trade.AccountCurrency,
                EntryQuoteToAccountCurrencyRate = trade.EntryQuoteToAccountCurrencyRate,
                QuoteToAccountCurrencyRate = GetHistoricalQuoteToAccountCurrencyRate(parameters, endOfHistoryTimeUtc),
                EntryFxSourceTimeUtc = trade.EntryFxSourceRate?.TimeUtc,
                EntryFxAvailableAtUtc = trade.EntryFxSourceRate?.AvailableAtUtc,
                EntryFxSourceClose = trade.EntryFxSourceRate?.Close,
                EntryFxSourceSymbolId = parameters.HistoricalCurrencyRates?.SourceSymbolId,
                EntryFxSourceSymbolCode = parameters.HistoricalCurrencyRates?.SourceSymbolCode,
                EntryFxSourceIsInverse = parameters.HistoricalCurrencyRates?.SourceIsInverse ?? false,
                ExitFxSourceTimeUtc = exitFxConversion?.SourceRate?.TimeUtc,
                ExitFxAvailableAtUtc = exitFxConversion?.SourceRate?.AvailableAtUtc,
                ExitFxSourceClose = exitFxConversion?.SourceRate?.Close,
                ExitFxSourceSymbolId = parameters.HistoricalCurrencyRates?.SourceSymbolId,
                ExitFxSourceSymbolCode = parameters.HistoricalCurrencyRates?.SourceSymbolCode,
                ExitFxSourceIsInverse = parameters.HistoricalCurrencyRates?.SourceIsInverse ?? false,
                FxRateUsedFromCompletedPriorCandle = trade.EntryFxSourceRate is not null ||
                    exitFxConversion?.SourceRate is not null,
                Volume = trade.Volume,
                Lots = TradeEconomicsCalculator.CalculateLots(trade.Volume, trade.LotSize),
                LotSize = trade.LotSize,
                ContractSizePerLot = trade.ContractSizePerLot,
                EntryPrice = trade.EntryPrice,
                ExitPrice = exitPrice,
                EntryMarketPrice = trade.EntryMidPrice,
                ExitMarketPrice = lastCandle.Close,
                EntryCandleOpen = trade.EntryCandleOpen,
                EntryCandleHigh = trade.EntryCandleHigh,
                EntryCandleLow = trade.EntryCandleLow,
                EntryCandleClose = trade.EntryCandleClose,
                ExitCandleOpen = lastCandle.Open,
                ExitCandleHigh = lastCandle.High,
                ExitCandleLow = lastCandle.Low,
                ExitCandleClose = lastCandle.Close,
                InitialStopLossEur = parameters.StopLossEur,
                InitialStopLossLevelMarketPrice = trade.InitialStopLossPrice > 0m
                    ? trade.InitialStopLossPrice
                    : null,
                StopLossAlreadyCrossedAtEntryOpen = trade.StopLossAlreadyCrossedAtEntryOpen,
                TakeProfitEur = parameters.TakeProfitEur,
                TakeProfitLevelMarketPrice = trade.LastTakeProfitLevelMarketPrice,
                TrailingStopEur = parameters.TrailingStopEur,
                TrailingStopLevelMarketPrice = trade.LastTrailingStopLevelMarketPrice,
                ExitLevelMarketPrice = null,
                TriggeredExitReasons = "",
                StopLossAndTakeProfitBothHit = false,
                EntryEur = trade.EntryEur,
                SpreadPrice = parameters.SpreadPrice,
                SpreadPips = parameters.SpreadPips,
                SpreadEur = TradeEconomicsCalculator.CalculateSpreadCostEur(
                    trade.Volume, trade.LotSize, trade.ContractSizePerLot, parameters.SpreadPrice,
                    trade.QuoteCurrency, trade.AccountCurrency,
                    GetHistoricalQuoteToAccountCurrencyRate(parameters, endOfHistoryTimeUtc)),
                MarginEur = trade.MarginEur,
                PositionNotionalEur = contractNotional,
                MarginLeverageNotionalEstimateEur = marginLeverageNotional,
                ExposureDifferencePercent = exposureDifferencePercent,
                ExposureMetadataFromCTrader = parameters.InstrumentMetadataFromCTrader,
                ExposureDifferenceExceedsThreshold = Math.Abs(exposureDifferencePercent) > ExposureMismatchThresholdPercent,
                IsGapExit = false,
                GapPriceDifference = 0m,
                MultipleExitLevelsHit = false,
                GrossPriceProfitEur = CalculateGrossPriceProfit(trade, lastCandle.Close, parameters, endOfHistoryTimeUtc),
                GrossProfitEur = pnl - trade.AccruedSwapEur,
                ProfitEur = pnl,
                CumulativeProfitEur = 0m,
                SwapEur = trade.AccruedSwapEur,
                EffectiveLeverage = trade.EffectiveLeverage,
                ExitReason = "Mark-to-market (konec historie)",
                EntryReferencePrice = trade.EntryReference,
                EntryReferenceTimeUtc = trade.EntryReferenceTimeUtc,
                ReversalReferencePrice = trade.ReversalReferenceTimeUtc.HasValue ? trade.ReversalReference : null,
                ReversalReferenceTimeUtc = trade.ReversalReferenceTimeUtc,
                TrailingPeakTimeUtc = null,
                TrailingPeakPrice = null,
                EntryMovePercent = trade.EntryMovePercent,
                EntryChangePercent = trade.EntryChangePercent,
                EntryReason = trade.EntryReason,
                ExitReferencePrice = trade.EntryPrice,
                GivebackEur = trade.PeakProfit - pnl,
                ExitChangePercent = exitChange,
                TrailingReferencePrice = trade.TrailingReferencePrice,
                MaximumProfitEur = trade.MaximumProfitEur,
                MaximumLossEur = trade.MaximumLossEur,
                DurationMinutes = (decimal)(endOfHistoryTimeUtc - trade.EntryTime).TotalMinutes,
                DurationHours = (decimal)(endOfHistoryTimeUtc - trade.EntryTime).TotalHours
            });
        }
        if (equity > peakEquity) peakEquity = equity;
        decimal finalDrawdown = peakEquity - equity;
        if (finalDrawdown > maximumDrawdown) maximumDrawdown = finalDrawdown;

        decimal netProfit = equity - startingFreeMarginEur;
        var winningTradesList = trades.Where(trade => trade.ProfitEur > 0m).ToArray();
        var losingTradesList = trades.Where(trade => trade.ProfitEur < 0m).ToArray();
        int winningTrades = winningTradesList.Length;
        decimal totalWinningProfit = winningTradesList.Sum(trade => trade.ProfitEur);
        decimal totalLosingProfit = losingTradesList.Sum(trade => Math.Abs(trade.ProfitEur));
        var largestWinningTrade = winningTradesList.OrderByDescending(trade => trade.ProfitEur).FirstOrDefault();
        var largestLosingTrade = losingTradesList.OrderBy(trade => trade.ProfitEur).FirstOrDefault();
        return new BacktestResult
        {
            StrategyName = strategyName,
            Parameters = parameters,
            StartingFreeMarginEur = startingFreeMarginEur,
            FinalFreeMarginEur = equity,
            NetProfitEur = netProfit,
            ReturnPercent = startingFreeMarginEur == 0m ? 0m : netProfit / startingFreeMarginEur * 100m,
            TradeCount = trades.Count,
            WinningTrades = winningTrades,
            LosingTrades = losingTradesList.Length,
            BreakevenTrades = trades.Count(trade => trade.ProfitEur == 0m),
            WinRatePercent = trades.Count == 0 ? 0m : winningTrades * 100m / trades.Count,
            TotalWinningProfitEur = totalWinningProfit,
            TotalLosingProfitEur = totalLosingProfit,
            AverageWinningProfitEur = winningTrades == 0 ? 0m : totalWinningProfit / winningTrades,
            AverageLosingProfitEur = losingTradesList.Length == 0 ? 0m : totalLosingProfit / losingTradesList.Length,
            MedianWinningProfitEur = CalculateMedian(winningTradesList.Select(trade => trade.ProfitEur)),
            MedianLosingProfitEur = CalculateMedian(losingTradesList.Select(trade => Math.Abs(trade.ProfitEur))),
            LargestWinningProfitEur = largestWinningTrade?.ProfitEur ?? 0m,
            LargestLosingProfitEur = largestLosingTrade?.ProfitEur ?? 0m,
            ProfitFactor = totalLosingProfit == 0m ? null : totalWinningProfit / totalLosingProfit,
            TakeProfitExitCount = trades.Count(trade => trade.ExitReason == "TP"),
            TrailingStopExitCount = trades.Count(trade => trade.ExitReason == "Trailing SL"),
            StopLossExitCount = trades.Count(trade => trade.ExitReason == "Stop Loss"),
            EndOfHistoryExitCount = trades.Count(trade => trade.ExitReason == "Mark-to-market (konec historie)"),
            SameMinuteExitCount = trades.Count(trade => trade.EntryTimeUtc == trade.ExitTimeUtc),
            SameMinuteExitPercent = trades.Count == 0 ? 0m :
                trades.Count(trade => trade.EntryTimeUtc == trade.ExitTimeUtc) * 100m / trades.Count,
            SameMinuteStopLossExitCount = trades.Count(trade => trade.EntryTimeUtc == trade.ExitTimeUtc && trade.ExitReason == "Stop Loss"),
            SameMinuteTakeProfitExitCount = trades.Count(trade => trade.EntryTimeUtc == trade.ExitTimeUtc && trade.ExitReason == "TP"),
            SameMinuteTrailingStopExitCount = trades.Count(trade => trade.EntryTimeUtc == trade.ExitTimeUtc && trade.ExitReason == "Trailing SL"),
            StopLossAlreadyCrossedAtEntryOpenCount = trades.Count(trade => trade.StopLossAlreadyCrossedAtEntryOpen),
            OneMinuteDurationTradeCount = trades.Count(trade => trade.DurationMinutes > 0m && trade.DurationMinutes <= 1m),
            TwoToFiveMinuteDurationTradeCount = trades.Count(trade => trade.DurationMinutes > 1m && trade.DurationMinutes <= 5m),
            SixToFifteenMinuteDurationTradeCount = trades.Count(trade => trade.DurationMinutes > 5m && trade.DurationMinutes <= 15m),
            OverFifteenMinuteDurationTradeCount = trades.Count(trade => trade.DurationMinutes > 15m),
            SameCandleStopLossAndTakeProfitCount = trades.Count(trade => trade.StopLossAndTakeProfitBothHit),
            ProfitsOverTwoTimesTakeProfitCount = CountProfitsOver(trades, parameters.TakeProfitEur, 2m),
            ProfitsOverFiveTimesTakeProfitCount = CountProfitsOver(trades, parameters.TakeProfitEur, 5m),
            ProfitsOverTenTimesTakeProfitCount = CountProfitsOver(trades, parameters.TakeProfitEur, 10m),
            LossesOverTwoTimesStopLossCount = CountLossesOver(trades, parameters.StopLossEur, 2m),
            LossesOverFiveTimesStopLossCount = CountLossesOver(trades, parameters.StopLossEur, 5m),
            GapExitCount = trades.Count(trade => trade.IsGapExit),
            MultipleExitLevelsHitCount = trades.Count(trade => trade.MultipleExitLevelsHit),
            MaterialExposureMismatchCount = trades.Count(trade => trade.ExposureDifferenceExceedsThreshold),
            TradesUsingCompletedHistoricalFxCount = trades.Count(trade => trade.FxRateUsedFromCompletedPriorCandle),
            TradesWithUnverifiedMetadataCount = trades.Count(trade => !trade.ExposureMetadataFromCTrader),
            MaximumDrawdownEur = maximumDrawdown,
            ExposureMismatchThresholdPercent = ExposureMismatchThresholdPercent,
            TimeframeMinutes = 1,
            SpreadModel = parameters.SpreadPrice == 0m
                ? "Nulový spread výslovně předaný volajícím; tento model není realistický pro exekuci"
            : "Konstantní symetrický modelový spread z konfigurace instrumentu; ±1/2 spreadu na exekuci; strana historických OHLC není v datech označena",
            SwapStatus = swapStatus,
            CommissionsIncluded = false,
            CommissionStatus = parameters.CommissionStatus,
            PnlConversionFeeIncluded = false,
            PnlConversionFeeStatus = parameters.PnlConversionFeeStatus,
            HistoricalFxUsed = parameters.HistoricalCurrencyRates is not null,
            FxStatus = parameters.HistoricalCurrencyRates is not null
                ? $"Historické FX M1 Close použity až po dokončení svíčky; carry-forward max. {parameters.HistoricalCurrencyRateMaximumAge.TotalHours:N0} hodin"
                : "Quote currency je shodná s měnou účtu; historický FX převod není potřebný.",
            ExposureValidationStatus = parameters.InstrumentMetadataFromCTrader
                ? $"Contract notional odvozen z cTrader LotSize; porovnán s marží × konzervativní pákou, odchylka > {ExposureMismatchThresholdPercent:N0} % je diagnostický signál, ne důkaz brokerovy expozice."
                : "Metadata instrumentu / marže nejsou potvrzena živým cTrader katalogem; expozice je neověřená.",
            PricePrecisionStatus = $"Cenové úrovně nejsou zaokrouhleny: katalog poskytuje Digits={parameters.Digits}, nikoli ověřený minimální cenový krok (tick size).",
            LargestWinningTrade = largestWinningTrade,
            LargestLosingTrade = largestLosingTrade,
            Trades = trades
        };
    }

    private static ReversalEntrySignal? EvaluateReversalEntry(
        IReadOnlyList<CandleRow> candles,
        CandleRow candle,
        int candleIndex,
        decimal low,
        int lowIndex,
        decimal upwardMoveEur,
        decimal high,
        int highIndex,
        decimal downwardMoveEur,
        ReversalStrategyParameters parameters,
        int? lastReferenceIndex,
        ref ReversalEntryState? state)
    {
        DateTime rollingStart = candle.TimeUtc.AddMinutes(-parameters.LookbackMinutes);
        if (state is not null && candles[state.FirstReferenceIndex].TimeUtc < rollingStart)
            state = null;

        if (state is null)
        {
            bool upwardStart = upwardMoveEur >= parameters.EntryMoveEur && lowIndex != lastReferenceIndex;
            bool downwardStart = downwardMoveEur >= parameters.EntryMoveEur && highIndex != lastReferenceIndex;
            if (!upwardStart && !downwardStart) return null;

            bool startsUpward = upwardStart && (!downwardStart || upwardMoveEur >= downwardMoveEur);
            state = new ReversalEntryState
            {
                StartsUpward = startsUpward,
                FirstReferencePrice = startsUpward ? low : high,
                FirstReferenceIndex = startsUpward ? lowIndex : highIndex,
                FirstMoveEur = startsUpward ? upwardMoveEur : downwardMoveEur,
                ExtremePrice = candle.Close,
                ExtremeIndex = candleIndex
            };
            return null;
        }

        if (state.StartsUpward)
        {
            if (candle.High > state.ExtremePrice)
            {
                state.ExtremePrice = candle.High;
                state.ExtremeIndex = candleIndex;
            }
            decimal reversalMoveEur = CalculateDirectionalMoveEur(parameters, state.ExtremePrice, candle.Close,
                candle.TimeUtc.AddMinutes(1), upward: false);
            if (reversalMoveEur < parameters.ReversalMoveEur) return null;
            return new ReversalEntrySignal(false, state.FirstReferencePrice, state.FirstReferenceIndex,
                state.FirstMoveEur, state.ExtremePrice, state.ExtremeIndex,
                $"Růst {state.FirstMoveEur:N2} EUR, návrat {reversalMoveEur:N2} EUR – SELL");
        }

        if (candle.Low < state.ExtremePrice)
        {
            state.ExtremePrice = candle.Low;
            state.ExtremeIndex = candleIndex;
        }
        decimal upwardReversalMoveEur = CalculateDirectionalMoveEur(parameters, state.ExtremePrice, candle.Close,
            candle.TimeUtc.AddMinutes(1), upward: true);
        if (upwardReversalMoveEur < parameters.ReversalMoveEur) return null;
        return new ReversalEntrySignal(true, state.FirstReferencePrice, state.FirstReferenceIndex,
            state.FirstMoveEur, state.ExtremePrice, state.ExtremeIndex,
            $"Pokles {state.FirstMoveEur:N2} EUR, návrat {upwardReversalMoveEur:N2} EUR – BUY");
    }

    private static decimal CalculateDirectionalMoveEur(
        ReversalStrategyParameters parameters, decimal fromPrice, decimal toPrice, DateTime timeUtc, bool upward)
    {
        decimal directionalMove = upward ? toPrice - fromPrice : fromPrice - toPrice;
        decimal favorableMove = directionalMove - parameters.SpreadPrice;
        if (favorableMove <= 0m)
            return 0m;

        decimal quoteProfit = favorableMove *
            TradeEconomicsCalculator.CalculateLots(parameters.Volume, parameters.LotSize) *
            parameters.ContractSizePerLot;
        if (parameters.QuoteCurrency.Equals(parameters.AccountCurrency, StringComparison.OrdinalIgnoreCase))
            return quoteProfit;

        decimal? conversionRate = GetHistoricalQuoteToAccountCurrencyRate(parameters, timeUtc);
        return conversionRate is > 0m
            ? quoteProfit * conversionRate.Value
            : throw new InvalidOperationException(
                $"Chybí historický kurz {parameters.QuoteCurrency}/{parameters.AccountCurrency} pro vyhodnocení EUR pohybu strategie.");
    }

    private sealed class ReversalEntryState
    {
        public bool StartsUpward { get; init; }
        public decimal FirstReferencePrice { get; init; }
        public int FirstReferenceIndex { get; init; }
        public decimal FirstMoveEur { get; init; }
        public decimal ExtremePrice { get; set; }
        public int ExtremeIndex { get; set; }
    }

    private readonly record struct ReversalEntrySignal(
        bool OpenBuy,
        decimal FirstReferencePrice,
        int FirstReferenceIndex,
        decimal FirstMoveEur,
        decimal ReversalReferencePrice,
        int ReversalReferenceIndex,
        string Description);

    private static void AddReferenceCandle(
        IReadOnlyList<CandleRow> candles,
        int index,
        int referenceStartIndex,
        LinkedList<int> minimums,
        LinkedList<int> maximums)
    {
        decimal referenceLow = GetReferenceLow(candles, index, referenceStartIndex);
        decimal referenceHigh = GetReferenceHigh(candles, index, referenceStartIndex);
        while (minimums.Count > 0 && GetReferenceLow(candles, minimums.Last!.Value, referenceStartIndex) > referenceLow)
            minimums.RemoveLast();
        minimums.AddLast(index);
        while (maximums.Count > 0 && GetReferenceHigh(candles, maximums.Last!.Value, referenceStartIndex) < referenceHigh)
            maximums.RemoveLast();
        maximums.AddLast(index);
    }

    private static decimal GetReferenceLow(IReadOnlyList<CandleRow> candles, int index, int referenceStartIndex) =>
        index == referenceStartIndex ? candles[index].Open : candles[index].Low;

    private static decimal GetReferenceHigh(IReadOnlyList<CandleRow> candles, int index, int referenceStartIndex) =>
        index == referenceStartIndex ? candles[index].Open : candles[index].High;

    private static decimal GetMarketPriceAtProfit(ActiveTrade trade, decimal targetPriceProfitEur,
        decimal spreadPrice, ReversalStrategyParameters parameters, DateTime timeUtc)
    {
        if (trade.Volume <= 0 || trade.LotSize <= 0 || trade.ContractSizePerLot <= 0m)
            throw new InvalidOperationException($"Instrument {parameters.InstrumentCode}: objemové nebo kontraktové metadata nejsou dostupná pro výpočet cílové ceny.");
        decimal conversionRate = GetHistoricalQuoteToAccountCurrencyRate(parameters, timeUtc) ?? 1m;

        decimal direction = trade.Side == "BUY" ? 1m : -1m;
        decimal lots = TradeEconomicsCalculator.CalculateLots(trade.Volume, trade.LotSize);
        decimal exitExecutionPrice = trade.EntryPrice +
            targetPriceProfitEur / (direction * lots * trade.ContractSizePerLot * conversionRate);
        decimal halfSpread = spreadPrice / 2m;
        decimal marketPrice = trade.Side == "BUY"
            ? exitExecutionPrice + halfSpread
            : exitExecutionPrice - halfSpread;
        if (marketPrice <= 0m)
            throw new InvalidOperationException("Vypočtená cena trailing stopu není kladná.");
        return marketPrice;
    }

    private static decimal CalculateTradePriceProfit(ActiveTrade trade, decimal exitExecutionPrice,
        ReversalStrategyParameters parameters, DateTime timeUtc)
    {
        return TradeEconomicsCalculator.CalculatePriceProfitEur(
            trade.Side,
            trade.Volume,
            trade.LotSize,
            trade.ContractSizePerLot,
            trade.EntryPrice,
            exitExecutionPrice,
            trade.QuoteCurrency,
            trade.AccountCurrency,
            GetHistoricalQuoteToAccountCurrencyRate(parameters, timeUtc));
    }

    private static decimal? GetHistoricalQuoteToAccountCurrencyRate(
        ReversalStrategyParameters parameters, DateTime timeUtc)
    {
        if (parameters.QuoteCurrency.Equals(parameters.AccountCurrency, StringComparison.OrdinalIgnoreCase))
            return null;
        var historicalConversion = GetHistoricalQuoteToAccountCurrencyConversion(parameters, timeUtc);
        if (historicalConversion is not null)
            return historicalConversion.Rate;
        throw new InvalidOperationException(
            $"Chybí historická řada pro převod {parameters.QuoteCurrency}/{parameters.AccountCurrency}; skalární ani aktuální kurz není pro historický backtest povolen.");
    }

    private static HistoricalCurrencyConversion? GetHistoricalQuoteToAccountCurrencyConversion(
        ReversalStrategyParameters parameters, DateTime timeUtc)
    {
        if (parameters.QuoteCurrency.Equals(parameters.AccountCurrency, StringComparison.OrdinalIgnoreCase) ||
            parameters.HistoricalCurrencyRates is null)
            return null;
        return TradeEconomicsCalculator.GetHistoricalCurrencyConversion(
            parameters.HistoricalCurrencyRates, parameters.QuoteCurrency, parameters.AccountCurrency, timeUtc,
            parameters.HistoricalCurrencyRateMaximumAge);
    }

    private static void AddExitCandidate(
        ICollection<ExitCandidate> candidates,
        ActiveTrade trade,
        CandleRow candle,
        decimal levelPrice,
        string reason,
        bool favorable,
        ReversalStrategyParameters parameters,
        DateTime timeUtc)
    {
        bool isBuy = trade.Side == "BUY";
        bool openCrossed = favorable
            ? (isBuy ? candle.Open >= levelPrice : candle.Open <= levelPrice)
            : (isBuy ? candle.Open <= levelPrice : candle.Open >= levelPrice);
        bool rangeCrossed = favorable
            ? (isBuy ? candle.High >= levelPrice : candle.Low <= levelPrice)
            : (isBuy ? candle.Low <= levelPrice : candle.High >= levelPrice);
        if (!openCrossed && !rangeCrossed)
            return;

        decimal executionMarketPrice = openCrossed ? candle.Open : levelPrice;
        decimal executionPrice = GetExecutionPrice(executionMarketPrice, trade.Side,
            parameters.SpreadPrice, isEntry: false);
        decimal profit = CalculateTradePriceProfit(trade, executionPrice, parameters, timeUtc)
            + trade.AccruedSwapEur;
        candidates.Add(new ExitCandidate(reason, levelPrice, executionMarketPrice, executionPrice, profit,
            openCrossed && candle.Open != levelPrice));
    }

    private static decimal CalculateContractNotionalEur(ActiveTrade trade, decimal? quoteToAccountCurrencyRate)
    {
        decimal quoteNotional = TradeEconomicsCalculator.CalculateLots(trade.Volume, trade.LotSize) *
            trade.ContractSizePerLot * trade.EntryMidPrice;
        if (trade.QuoteCurrency.Equals(trade.AccountCurrency, StringComparison.OrdinalIgnoreCase))
            return quoteNotional;
        if (quoteToAccountCurrencyRate is null or <= 0m)
            throw new InvalidOperationException(
                $"Instrument quote notional {trade.QuoteCurrency} nelze převést do {trade.AccountCurrency}.");
        return quoteNotional * quoteToAccountCurrencyRate.Value;
    }

    private static decimal CalculateExposureDifferencePercent(decimal contractNotionalEur, decimal marginLeverageEstimateEur)
    {
        if (marginLeverageEstimateEur <= 0m)
            throw new InvalidOperationException("Odhad nominální expozice z marže a páky musí být kladný.");
        return (contractNotionalEur - marginLeverageEstimateEur) / marginLeverageEstimateEur * 100m;
    }

    private static decimal CalculateMedian(IEnumerable<decimal> values)
    {
        decimal[] ordered = values.Order().ToArray();
        if (ordered.Length == 0)
            return 0m;
        int middle = ordered.Length / 2;
        return ordered.Length % 2 == 0
            ? (ordered[middle - 1] + ordered[middle]) / 2m
            : ordered[middle];
    }

    private static int CountProfitsOver(IEnumerable<BacktestTrade> trades, decimal target, decimal multiple) =>
        target <= 0m ? 0 : trades.Count(trade => trade.ProfitEur > target * multiple);

    private static int CountLossesOver(IEnumerable<BacktestTrade> trades, decimal stopLoss, decimal multiple) =>
        stopLoss <= 0m ? 0 : trades.Count(trade => trade.ProfitEur < -stopLoss * multiple);

    private static decimal CalculateGrossPriceProfit(
        ActiveTrade trade,
        decimal exitMarketPrice,
        ReversalStrategyParameters parameters,
        DateTime timeUtc)
    {
        decimal? fxRate = GetHistoricalQuoteToAccountCurrencyRate(parameters, timeUtc);
        decimal lots = TradeEconomicsCalculator.CalculateLots(trade.Volume, trade.LotSize);
        decimal direction = trade.Side == "BUY" ? 1m : -1m;
        decimal quoteProfit = direction * (exitMarketPrice - trade.EntryMidPrice) * lots * trade.ContractSizePerLot;
        return trade.QuoteCurrency.Equals(trade.AccountCurrency, StringComparison.OrdinalIgnoreCase)
            ? quoteProfit
            : quoteProfit * (fxRate ?? throw new InvalidOperationException("Chybí historický kurz pro výpočet hrubého cenového P/L."));
    }

    private static decimal GetExecutionPrice(decimal midPrice, string side, decimal spread, bool isEntry)
    {
        decimal halfSpread = spread / 2m;
        bool buy = side == "BUY";
        decimal executionPrice = midPrice + (buy == isEntry ? halfSpread : -halfSpread);
        if (executionPrice <= 0m)
            throw new InvalidOperationException("Zadaný spread je příliš vysoký vzhledem k ceně instrumentu.");
        return executionPrice;
    }

    private sealed class PendingTrade
    {
        public string Side { get; init; } = "";
        public decimal Reference { get; init; }
        public DateTime ReferenceTimeUtc { get; init; }
        public decimal ReversalReference { get; init; }
        public DateTime? ReversalReferenceTimeUtc { get; init; }
        public decimal MovePercent { get; init; }
        public string EntryReason { get; init; } = "";
        public decimal EntryEur { get; init; }
        public decimal MarginEur { get; init; }
        public long Volume { get; init; }
        public long LotSize { get; init; }
        public decimal ContractSizePerLot { get; init; }
        public string QuoteCurrency { get; init; } = "";
        public string AccountCurrency { get; init; } = "";
    }

    private sealed record ExitCandidate(
        string Reason,
        decimal LevelMarketPrice,
        decimal MarketPrice,
        decimal ExecutionPrice,
        decimal ProfitEur,
        bool IsGapFill);

    private sealed class ActiveTrade
    {
        public DateTime EntryTime { get; set; }
        public DateTime LastSwapCheckTimeUtc { get; set; }
        public string Side { get; set; } = "";
        public decimal EntryPrice { get; set; }
        public decimal EntryMidPrice { get; set; }
        public decimal EntryCandleOpen { get; set; }
        public decimal EntryCandleHigh { get; set; }
        public decimal EntryCandleLow { get; set; }
        public decimal EntryCandleClose { get; set; }
        public decimal EntryReference { get; set; }
        public DateTime EntryReferenceTimeUtc { get; set; }
        public decimal ReversalReference { get; set; }
        public DateTime? ReversalReferenceTimeUtc { get; set; }
        public decimal EntryMovePercent { get; set; }
        public decimal EntryChangePercent { get; set; }
        public string EntryReason { get; set; } = "";
        public decimal EntryEur { get; set; }
        public decimal MarginEur { get; set; }
        public decimal EffectiveLeverage { get; set; }
        public long Volume { get; set; }
        public long LotSize { get; set; }
        public decimal ContractSizePerLot { get; set; }
        public string QuoteCurrency { get; set; } = "";
        public string AccountCurrency { get; set; } = "";
        public decimal? EntryQuoteToAccountCurrencyRate { get; set; }
        public HistoricalFxRate? EntryFxSourceRate { get; set; }
        public decimal CurrentProfit { get; set; }
        public decimal AccruedSwapEur { get; set; }
        public decimal PeakProfit { get; set; }
        public DateTime PeakProfitTimeUtc { get; set; }
        public decimal PeakProfitPrice { get; set; }
        public decimal TrailingReferencePrice { get; set; }
        public decimal MaximumProfitEur { get; set; }
        public decimal MaximumLossEur { get; set; }
        public decimal InitialStopLossPrice { get; set; }
        public bool StopLossAlreadyCrossedAtEntryOpen { get; set; }
        public bool TrailingActiveAtCandleStart { get; set; }
        public decimal TrailingLevelForCandle { get; set; }
        public decimal NewPeakProfitDuringCandle { get; set; }
        public bool TrailingActiveForNextCandle { get; set; }
        public decimal TrailingLevelForNextCandle { get; set; }
        public decimal PeakProfitAtPreviousCandle { get; set; }
        public decimal? LastTakeProfitLevelMarketPrice { get; set; }
        public decimal? LastTrailingStopLevelMarketPrice { get; set; }
    }

    public IReadOnlyList<BacktestResult> Optimize(
        IEnumerable<CandleRow> candles,
        decimal startingFreeMarginEur,
        ReversalStrategyParameters baseParameters,
        int maximumCombinations = 2187,
        IReadOnlyList<BacktestSizingOption>? validSizingOptions = null,
        decimal? requestedMarginEur = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(candles);
        ArgumentNullException.ThrowIfNull(baseParameters);
        CandleRow[] candleSnapshot = candles.ToArray();
        if (startingFreeMarginEur <= 0m)
            throw new ArgumentOutOfRangeException(nameof(startingFreeMarginEur));
        if (baseParameters.MarginPerTradeEur > startingFreeMarginEur)
            throw new ArgumentOutOfRangeException(nameof(baseParameters), "Marže na obchod převyšuje počáteční kapitál.");
        if (validSizingOptions is null || validSizingOptions.Count == 0)
            throw new InvalidOperationException("Optimalizace vyžaduje platné objemy a odpovídající odhady marže cTraderu.");
        foreach (var sizing in validSizingOptions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (sizing.MarginEur <= 0m || sizing.MarginEur > startingFreeMarginEur ||
                !TradeEconomicsCalculator.IsValidVolume(sizing.Volume, baseParameters.LotSize,
                    baseParameters.MinVolume, baseParameters.MaxVolume, baseParameters.StepVolume))
                throw new InvalidOperationException(
                    $"Instrument {baseParameters.InstrumentCode}: optimalizační kandidát má neplatný objem {sizing.Volume} nebo marži {sizing.MarginEur:N2} EUR.");
        }

        var availableSizingOptions = validSizingOptions
            .GroupBy(option => option.MarginEur)
            .Select(group => group.OrderByDescending(option => option.Volume).First())
            .OrderBy(option => option.MarginEur)
            .ToArray();
        decimal targetMargin = requestedMarginEur ?? baseParameters.MarginPerTradeEur;
        decimal[] targets =
        [
            Math.Max(0.01m, targetMargin * 0.5m),
            targetMargin,
            Math.Min(startingFreeMarginEur, targetMargin * 1.5m)
        ];
        var sizingValues = targets.Select(target =>
                availableSizingOptions.Where(option => option.MarginEur <= target)
                    .DefaultIfEmpty(availableSizingOptions[0])
                    .MaxBy(option => option.MarginEur)!)
            .Distinct()
            .ToArray();
        int[] concurrentValues = [1, 2, 3];
        decimal[] entryValues = [2m, 5m, 10m];
        int[] lookbackValues = [5, 15, 60];
        decimal[] takeProfitValues = [5m, 10m, 20m];
        decimal[] trailingValues = [2m, 5m, 10m];
        decimal[] reversalValues = baseParameters.StrategyType == "ReversalEntry"
            ? [2m, 4m, 8m]
            : [baseParameters.ReversalMoveEur];

        var candidates = (
            from sizing in sizingValues
            from concurrent in concurrentValues
            from entry in entryValues
            from lookback in lookbackValues
            from tp in takeProfitValues
            from trailing in trailingValues
            from reversal in reversalValues
            select new ReversalStrategyParameters
            {
                StrategyType = baseParameters.StrategyType,
                MarginPerTradeEur = sizing.MarginEur,
                Volume = sizing.Volume,
                LotSize = baseParameters.LotSize,
                MinVolume = baseParameters.MinVolume,
                MaxVolume = baseParameters.MaxVolume,
                StepVolume = baseParameters.StepVolume,
                ContractSizePerLot = baseParameters.ContractSizePerLot,
                InstrumentCode = baseParameters.InstrumentCode,
                QuoteCurrency = baseParameters.QuoteCurrency,
                AccountCurrency = baseParameters.AccountCurrency,
                QuoteToAccountCurrencyRate = baseParameters.QuoteToAccountCurrencyRate,
                HistoricalCurrencyRates = baseParameters.HistoricalCurrencyRates,
                HistoricalCurrencyRateMaximumAge = baseParameters.HistoricalCurrencyRateMaximumAge,
                InstrumentMetadataFromCTrader = baseParameters.InstrumentMetadataFromCTrader,
                ConcurrentTrades = concurrent,
                EntryMoveEur = entry,
                ReversalMoveEur = reversal,
                LookbackMinutes = lookback,
                SpreadPrice = baseParameters.SpreadPrice,
                SpreadPips = baseParameters.SpreadPips,
                EffectiveLeverage = baseParameters.EffectiveLeverage,
                SwapLong = baseParameters.SwapLong,
                SwapShort = baseParameters.SwapShort,
                SwapCalculationType = baseParameters.SwapCalculationType,
                SwapRollover3Days = baseParameters.SwapRollover3Days,
                SwapPeriodHours = baseParameters.SwapPeriodHours,
                HasSwapPeriodMetadata = baseParameters.HasSwapPeriodMetadata,
                SwapTimeMinutes = baseParameters.SwapTimeMinutes,
                HasSwapTimeMetadata = baseParameters.HasSwapTimeMetadata,
                ChargeSwapAtWeekends = baseParameters.ChargeSwapAtWeekends,
                HasWeekendSwapMetadata = baseParameters.HasWeekendSwapMetadata,
                PipPosition = baseParameters.PipPosition,
                Digits = baseParameters.Digits,
                SwapFree = baseParameters.SwapFree,
                IncludePreviousTradePeriod = baseParameters.IncludePreviousTradePeriod,
                StopLossEur = baseParameters.StopLossEur,
                TakeProfitEur = tp,
                TrailingStopEur = trailing
            }).ToArray();

        int combinationLimit = Math.Clamp(maximumCombinations, 1, candidates.Length);
        IEnumerable<ReversalStrategyParameters> selectedCandidates = candidates;
        if (combinationLimit < candidates.Length)
        {
            selectedCandidates = Enumerable.Range(0, combinationLimit)
                .Select(index => candidates[(int)((long)index * (candidates.Length - 1) / Math.Max(1, combinationLimit - 1))]);
        }

        var results = new List<BacktestResult>(combinationLimit);
        foreach (var candidate in selectedCandidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(Run(candleSnapshot, startingFreeMarginEur, candidate, cancellationToken));
        }

        return results
            .OrderByDescending(result => result.ReturnPercent)
            .ThenByDescending(result => result.WinRatePercent)
            .ToArray();
    }
}
