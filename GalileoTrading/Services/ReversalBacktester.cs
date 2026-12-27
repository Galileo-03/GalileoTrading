using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed class ReversalBacktester
{
    public BacktestResult Run(
        IEnumerable<CandleRow> candles,
        decimal startingFreeMarginEur,
        ReversalStrategyParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(candles);
        ArgumentNullException.ThrowIfNull(parameters);
        if (startingFreeMarginEur <= 0m)
            throw new ArgumentOutOfRangeException(nameof(startingFreeMarginEur), "Počáteční kapitál musí být kladný.");
        if (parameters.MarginPerTradeEur <= 0m || parameters.EntryMoveEur < 0m || parameters.SpreadPrice < 0m ||
            parameters.SpreadPips < 0m || parameters.EffectiveLeverage <= 0m || parameters.TakeProfitEur < 0m ||
            parameters.TrailingStopEur < 0m || parameters.LookbackMinutes < 1)
            throw new ArgumentOutOfRangeException(nameof(parameters), "Marže musí být kladná, ostatní parametry nezáporné a referenční období alespoň jedna minuta.");
        if (parameters.MarginPerTradeEur > startingFreeMarginEur)
            throw new ArgumentOutOfRangeException(nameof(parameters), "Marže na obchod převyšuje počáteční kapitál simulace.");

        var ordered = candles
            .OrderBy(c => c.TimeUtc)
            .GroupBy(c => c.TimeUtc)
            .Select(g => g.First())
            .Where(c => c.Close > 0m && c.Low > 0m && c.High > 0m)
            .ToArray();
        var trades = new List<BacktestTrade>();
        decimal equity = startingFreeMarginEur;
        decimal peakEquity = equity;
        decimal maximumDrawdown = 0m;
        var active = new List<ActiveTrade>();
        var minimums = new LinkedList<int>();
        var maximums = new LinkedList<int>();
        int signalStartIndex = 0;
        DateTime referenceStartTimeUtc = ordered.Length > 0 ? ordered[0].TimeUtc : DateTime.MaxValue;
        int? lastBuyReferenceIndex = null;
        int? lastSellReferenceIndex = null;

        if (ordered.Length < 2)
        {
            return new BacktestResult
            {
                StrategyName = "Pokračování v trendu",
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
            var candle = ordered[candleIndex];
            decimal close = candle.Close;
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
                trade.AccruedSwapEur += TradeEconomicsCalculator.CalculateSwapEur(
                    parameters, trade.Side, trade.MarginEur, trade.EntryMidPrice, trade.LastSwapCheckTimeUtc, candle.TimeUtc);
                trade.LastSwapCheckTimeUtc = candle.TimeUtc;

                decimal closeExitPrice = GetExecutionPrice(close, trade.Side, parameters.SpreadPrice, isEntry: false);
                decimal closeProfit = TradeEconomicsCalculator.CalculatePriceProfit(
                    trade.Side, trade.MarginEur, trade.EffectiveLeverage, trade.EntryMidPrice, trade.EntryPrice, closeExitPrice);
                decimal pnl = closeProfit + trade.AccruedSwapEur;
                decimal favorableMarketPrice = trade.Side == "BUY" ? candle.High : candle.Low;
                decimal favorableExitPrice = GetExecutionPrice(favorableMarketPrice, trade.Side, parameters.SpreadPrice, isEntry: false);
                decimal favorablePnl = TradeEconomicsCalculator.CalculatePriceProfit(
                    trade.Side, trade.MarginEur, trade.EffectiveLeverage, trade.EntryMidPrice, trade.EntryPrice, favorableExitPrice)
                    + trade.AccruedSwapEur;
                decimal adverseMarketPrice = trade.Side == "BUY" ? candle.Low : candle.High;
                decimal adverseExitPrice = GetExecutionPrice(adverseMarketPrice, trade.Side, parameters.SpreadPrice, isEntry: false);
                decimal adversePnl = TradeEconomicsCalculator.CalculatePriceProfit(
                    trade.Side, trade.MarginEur, trade.EffectiveLeverage, trade.EntryMidPrice, trade.EntryPrice, adverseExitPrice)
                    + trade.AccruedSwapEur;
                trade.CurrentProfit = pnl;

                decimal currentPeakProfit = Math.Max(trade.PeakProfit, Math.Max(favorablePnl, pnl));
                if (currentPeakProfit > trade.PeakProfit)
                {
                    trade.PeakProfit = currentPeakProfit;
                    trade.TrailingReferencePrice = favorablePnl >= pnl ? favorableMarketPrice : close;
                }

                string? reason = null;
                decimal exitMarketPrice = close;
                decimal exitPrice = closeExitPrice;
                decimal exitPnl = pnl;

                if (parameters.TrailingStopEur > 0m && currentPeakProfit - adversePnl >= parameters.TrailingStopEur)
                {
                    reason = "Trailing SL";
                    decimal stopProfitExcludingSwap = currentPeakProfit - parameters.TrailingStopEur - trade.AccruedSwapEur;
                    exitMarketPrice = GetMarketPriceAtProfit(trade, stopProfitExcludingSwap, parameters.SpreadPrice);
                    exitPrice = GetExecutionPrice(exitMarketPrice, trade.Side, parameters.SpreadPrice, isEntry: false);
                    exitPnl = TradeEconomicsCalculator.CalculatePriceProfit(
                        trade.Side, trade.MarginEur, trade.EffectiveLeverage, trade.EntryMidPrice, trade.EntryPrice, exitPrice)
                        + trade.AccruedSwapEur;
                    trade.MaximumProfitEur = Math.Max(trade.MaximumProfitEur, Math.Max(0m, currentPeakProfit));
                    trade.MaximumLossEur = Math.Max(trade.MaximumLossEur, Math.Max(0m, -exitPnl));
                }
                else if (parameters.TakeProfitEur > 0m && favorablePnl >= parameters.TakeProfitEur)
                {
                    reason = "TP";
                    decimal tpPriceProfit = parameters.TakeProfitEur - trade.AccruedSwapEur;
                    exitMarketPrice = GetMarketPriceAtProfit(trade, tpPriceProfit, parameters.SpreadPrice);
                    exitPrice = GetExecutionPrice(exitMarketPrice, trade.Side, parameters.SpreadPrice, isEntry: false);
                    exitPnl = TradeEconomicsCalculator.CalculatePriceProfit(
                        trade.Side, trade.MarginEur, trade.EffectiveLeverage, trade.EntryMidPrice, trade.EntryPrice, exitPrice)
                        + trade.AccruedSwapEur;
                    trade.PeakProfit = parameters.TakeProfitEur;
                    trade.TrailingReferencePrice = exitMarketPrice;
                    trade.MaximumProfitEur = Math.Max(trade.MaximumProfitEur, parameters.TakeProfitEur);
                    trade.MaximumLossEur = Math.Max(trade.MaximumLossEur, Math.Max(0m, -Math.Min(adversePnl, pnl)));
                }
                else
                {
                    trade.MaximumLossEur = Math.Max(trade.MaximumLossEur, Math.Max(0m, -Math.Min(adversePnl, pnl)));
                    trade.MaximumProfitEur = Math.Max(trade.MaximumProfitEur, Math.Max(0m, currentPeakProfit));
                }
                if (reason is null) continue;

                equity += exitPnl;
                decimal exitChange = trade.EntryMidPrice == 0m ? 0m :
                    (exitMarketPrice - trade.EntryMidPrice) / trade.EntryMidPrice * 100m;
                if (trade.Side == "SELL") exitChange = -exitChange;
                trades.Add(new BacktestTrade
                {
                    TradeNumber = trades.Count + 1,
                    EntryTimeUtc = trade.EntryTime,
                    ExitTimeUtc = candle.TimeUtc,
                    Side = trade.Side,
                    EntryPrice = trade.EntryPrice,
                    ExitPrice = exitPrice,
                    EntryMarketPrice = trade.EntryMidPrice,
                    ExitMarketPrice = exitMarketPrice,
                    EntryEur = trade.EntryEur,
                    SpreadPrice = parameters.SpreadPrice,
                    SpreadPips = parameters.SpreadPips,
                    SpreadEur = TradeEconomicsCalculator.CalculateSpreadCostEur(
                        trade.MarginEur, trade.EffectiveLeverage, trade.EntryMidPrice, parameters.SpreadPrice),
                    MarginEur = trade.MarginEur,
                    PositionNotionalEur = trade.MarginEur * trade.EffectiveLeverage,
                    ProfitEur = exitPnl,
                    SwapEur = trade.AccruedSwapEur,
                    EffectiveLeverage = trade.EffectiveLeverage,
                    ExitReason = reason,
                    EntryReferencePrice = trade.EntryReference,
                    EntryMovePercent = trade.EntryMovePercent,
                    EntryChangePercent = trade.EntryChangePercent,
                    EntryReason = trade.EntryReason,
                    ExitReferencePrice = trade.EntryPrice,
                    GivebackEur = trade.PeakProfit - exitPnl,
                    ExitChangePercent = exitChange,
                    TrailingReferencePrice = trade.TrailingReferencePrice,
                    MaximumProfitEur = trade.MaximumProfitEur,
                    MaximumLossEur = trade.MaximumLossEur,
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
                    if (signalStartIndex < ordered.Length)
                        referenceStartTimeUtc = ordered[signalStartIndex].TimeUtc;
                    lastBuyReferenceIndex = null;
                    lastSellReferenceIndex = null;
                }
                AddReferenceCandle(ordered, candleIndex, signalStartIndex, minimums, maximums);
                continue;
            }
            if (candleIndex == 0 || candleIndex == ordered.Length - 1 || minimums.Count == 0 || maximums.Count == 0 ||
                candle.TimeUtc - referenceStartTimeUtc < TimeSpan.FromMinutes(lookbackMinutes))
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
            decimal positionNotionalEur = margin * parameters.EffectiveLeverage;
            decimal upwardMoveEur = close > low + parameters.SpreadPrice
                ? positionNotionalEur * (close - low - parameters.SpreadPrice) / low
                : 0m;
            decimal downwardMoveEur = close + parameters.SpreadPrice < high
                ? positionNotionalEur * (high - close - parameters.SpreadPrice) / high
                : 0m;
            bool buySignal = upwardMoveEur >= parameters.EntryMoveEur && lowIndex != lastBuyReferenceIndex;
            bool sellSignal = downwardMoveEur >= parameters.EntryMoveEur && highIndex != lastSellReferenceIndex;
            if (!buySignal && !sellSignal)
            {
                AddReferenceCandle(ordered, candleIndex, signalStartIndex, minimums, maximums);
                continue;
            }

            if (active.Count >= concurrentLimit)
            {
                AddReferenceCandle(ordered, candleIndex, signalStartIndex, minimums, maximums);
                continue;
            }

            bool openBuy = buySignal && (!sellSignal || upwardMoveEur >= downwardMoveEur);
            if (openBuy) lastBuyReferenceIndex = lowIndex;
            else lastSellReferenceIndex = highIndex;

            decimal reference = openBuy ? low : high;
            string side = openBuy ? "BUY" : "SELL";
            decimal entryPrice = GetExecutionPrice(close, side, parameters.SpreadPrice, isEntry: true);
            decimal entryEur = openBuy ? upwardMoveEur : downwardMoveEur;
            decimal movePercent = reference == 0m ? 0m : Math.Abs(close - reference) / reference * 100m;
            decimal initialProfit = TradeEconomicsCalculator.CalculatePriceProfit(
                side, margin, parameters.EffectiveLeverage, close, entryPrice,
                GetExecutionPrice(close, side, parameters.SpreadPrice, isEntry: false));
            active.Add(new ActiveTrade
            {
                EntryTime = candle.TimeUtc,
                LastSwapCheckTimeUtc = candle.TimeUtc,
                Side = side,
                EntryPrice = entryPrice,
                EntryMidPrice = close,
                EntryReference = reference,
                EntryMovePercent = movePercent,
                EntryChangePercent = movePercent,
                EntryReason = openBuy
                    ? $"Růst od minima {upwardMoveEur:N2} EUR – BUY"
                    : $"Pokles od maxima {downwardMoveEur:N2} EUR – SELL",
                EntryEur = entryEur,
                MarginEur = margin,
                EffectiveLeverage = parameters.EffectiveLeverage,
                CurrentProfit = initialProfit,
                PeakProfit = initialProfit,
                MaximumProfitEur = Math.Max(0m, initialProfit),
                MaximumLossEur = Math.Max(0m, -initialProfit),
                TrailingReferencePrice = close
            });
            AddReferenceCandle(ordered, candleIndex, signalStartIndex, minimums, maximums);
        }

        var lastCandle = ordered[^1];
        foreach (var trade in active)
        {
            decimal exitPrice = GetExecutionPrice(lastCandle.Close, trade.Side, parameters.SpreadPrice, isEntry: false);
            decimal priceProfit = TradeEconomicsCalculator.CalculatePriceProfit(
                trade.Side, trade.MarginEur, trade.EffectiveLeverage, trade.EntryMidPrice, trade.EntryPrice, exitPrice);
            decimal pnl = priceProfit + trade.AccruedSwapEur;
            decimal exitChange = (lastCandle.Close - trade.EntryMidPrice) / trade.EntryMidPrice * 100m;
            if (trade.Side == "SELL") exitChange = -exitChange;
            equity += pnl;
            trades.Add(new BacktestTrade
            {
                TradeNumber = trades.Count + 1,
                EntryTimeUtc = trade.EntryTime,
                ExitTimeUtc = lastCandle.TimeUtc,
                Side = trade.Side,
                EntryPrice = trade.EntryPrice,
                ExitPrice = exitPrice,
                EntryMarketPrice = trade.EntryMidPrice,
                ExitMarketPrice = lastCandle.Close,
                EntryEur = trade.EntryEur,
                SpreadPrice = parameters.SpreadPrice,
                SpreadPips = parameters.SpreadPips,
                SpreadEur = TradeEconomicsCalculator.CalculateSpreadCostEur(
                    trade.MarginEur, trade.EffectiveLeverage, trade.EntryMidPrice, parameters.SpreadPrice),
                MarginEur = trade.MarginEur,
                PositionNotionalEur = trade.MarginEur * trade.EffectiveLeverage,
                ProfitEur = pnl,
                SwapEur = trade.AccruedSwapEur,
                EffectiveLeverage = trade.EffectiveLeverage,
                ExitReason = "Mark-to-market (konec historie)",
                EntryReferencePrice = trade.EntryReference,
                EntryMovePercent = trade.EntryMovePercent,
                EntryChangePercent = trade.EntryChangePercent,
                EntryReason = trade.EntryReason,
                ExitReferencePrice = trade.EntryPrice,
                GivebackEur = trade.PeakProfit - pnl,
                ExitChangePercent = exitChange,
                TrailingReferencePrice = trade.TrailingReferencePrice,
                MaximumProfitEur = trade.MaximumProfitEur,
                MaximumLossEur = trade.MaximumLossEur,
                DurationHours = (decimal)(lastCandle.TimeUtc - trade.EntryTime).TotalHours
            });
        }
        if (equity > peakEquity) peakEquity = equity;
        decimal finalDrawdown = peakEquity - equity;
        if (finalDrawdown > maximumDrawdown) maximumDrawdown = finalDrawdown;

        decimal netProfit = equity - startingFreeMarginEur;
        int winningTrades = trades.Count(t => t.ProfitEur > 0m);
        return new BacktestResult
        {
            StrategyName = "Pokračování v trendu",
            Parameters = parameters,
            StartingFreeMarginEur = startingFreeMarginEur,
            FinalFreeMarginEur = equity,
            NetProfitEur = netProfit,
            ReturnPercent = startingFreeMarginEur == 0m ? 0m : netProfit / startingFreeMarginEur * 100m,
            TradeCount = trades.Count,
            WinningTrades = winningTrades,
            WinRatePercent = trades.Count == 0 ? 0m : winningTrades * 100m / trades.Count,
            MaximumDrawdownEur = maximumDrawdown,
            Trades = trades
        };
    }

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

    private static decimal GetMarketPriceAtProfit(ActiveTrade trade, decimal targetPriceProfitEur, decimal spreadPrice)
    {
        decimal notionalEur = trade.MarginEur * trade.EffectiveLeverage;
        decimal direction = trade.Side == "BUY" ? 1m : -1m;
        decimal exitExecutionPrice = trade.EntryPrice +
            targetPriceProfitEur * trade.EntryMidPrice / (notionalEur * direction);
        decimal halfSpread = spreadPrice / 2m;
        decimal marketPrice = trade.Side == "BUY"
            ? exitExecutionPrice + halfSpread
            : exitExecutionPrice - halfSpread;
        if (marketPrice <= 0m)
            throw new InvalidOperationException("Vypočtená cena trailing stopu není kladná.");
        return marketPrice;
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

    private sealed class ActiveTrade
    {
        public DateTime EntryTime { get; set; }
        public DateTime LastSwapCheckTimeUtc { get; set; }
        public string Side { get; set; } = "";
        public decimal EntryPrice { get; set; }
        public decimal EntryMidPrice { get; set; }
        public decimal EntryReference { get; set; }
        public decimal EntryMovePercent { get; set; }
        public decimal EntryChangePercent { get; set; }
        public string EntryReason { get; set; } = "";
        public decimal EntryEur { get; set; }
        public decimal MarginEur { get; set; }
        public decimal EffectiveLeverage { get; set; }
        public decimal CurrentProfit { get; set; }
        public decimal AccruedSwapEur { get; set; }
        public decimal PeakProfit { get; set; }
        public decimal TrailingReferencePrice { get; set; }
        public decimal MaximumProfitEur { get; set; }
        public decimal MaximumLossEur { get; set; }
    }

    public IReadOnlyList<BacktestResult> Optimize(
        IEnumerable<CandleRow> candles,
        decimal startingFreeMarginEur,
        ReversalStrategyParameters baseParameters,
        int maximumCombinations = 729)
    {
        if (baseParameters.MarginPerTradeEur > startingFreeMarginEur)
            throw new ArgumentOutOfRangeException(nameof(baseParameters), "Marže na obchod převyšuje počáteční kapitál simulace.");
        var marginValues = new[]
        {
            Math.Max(0.01m, baseParameters.MarginPerTradeEur * 0.5m),
            baseParameters.MarginPerTradeEur,
            Math.Min(startingFreeMarginEur, baseParameters.MarginPerTradeEur * 1.5m)
        }.Distinct().ToArray();
        var concurrentValues = new[] { 1, 2, 3 };
        var entryValues = new[] { 2m, 5m, 10m };
        var lookbackValues = new[] { 5, 15, 60 };
        var takeProfitValues = new[] { 5m, 10m, 20m };
        var trailingValues = new[] { 2m, 5m, 10m };
        var results = new List<BacktestResult>();
        int combinations = 0;

        foreach (var margin in marginValues)
        foreach (var concurrent in concurrentValues)
        foreach (var entry in entryValues)
        foreach (var lookback in lookbackValues)
        foreach (var tp in takeProfitValues)
        foreach (var trailing in trailingValues)
        {
            if (combinations >= Math.Max(1, maximumCombinations)) break;
            combinations++;
            results.Add(Run(candles, startingFreeMarginEur, new ReversalStrategyParameters
            {
                MarginPerTradeEur = margin,
                ConcurrentTrades = concurrent,
                EntryMoveEur = entry,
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
                TakeProfitEur = tp,
                TrailingStopEur = trailing
            }));
        }

        return results
            .OrderByDescending(r => r.ReturnPercent)
            .ThenByDescending(r => r.WinRatePercent)
            .Take(10)
            .ToArray();
    }
}
