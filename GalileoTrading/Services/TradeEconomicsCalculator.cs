using GalileoTrading.Models;

namespace GalileoTrading.Services;

public static class TradeEconomicsCalculator
{
    /// <summary>Returns the cTrader API volume units per lot, which retain the protocol's hundredth-unit scale.</summary>
    public static long GetApiUnitsPerLot(long lotSizeCents)
    {
        if (lotSizeCents <= 0)
            return 0;
        return lotSizeCents;
    }

    /// <summary>Converts cTrader LotSize protocol hundredth-units to contract units per lot.</summary>
    public static decimal GetContractSizePerLot(long lotSizeCents)
    {
        if (lotSizeCents <= 0)
            return 0m;
        return lotSizeCents / 100m;
    }

    public static decimal CalculateSpreadCostEur(
        decimal marginEur,
        decimal leverage,
        decimal entryMarketPrice,
        decimal spreadPrice)
    {
        if (marginEur < 0m || leverage < 0m || entryMarketPrice <= 0m || spreadPrice < 0m)
            throw new ArgumentOutOfRangeException(nameof(entryMarketPrice), "Marže, páka a spread nesmí být záporné a cena musí být kladná.");

        return marginEur * leverage * spreadPrice / entryMarketPrice;
    }

    public static decimal CalculatePriceProfit(
        string side,
        decimal marginEur,
        decimal leverage,
        decimal entryMarketPrice,
        decimal entryExecutionPrice,
        decimal exitExecutionPrice)
    {
        if (entryMarketPrice <= 0m || entryExecutionPrice <= 0m || exitExecutionPrice <= 0m)
            throw new ArgumentOutOfRangeException(nameof(entryMarketPrice), "Ceny instrumentu musí být kladné.");

        decimal direction = side switch
        {
            "BUY" => 1m,
            "SELL" => -1m,
            _ => throw new ArgumentOutOfRangeException(nameof(side), side, "Směr obchodu musí být BUY nebo SELL.")
        };

        return marginEur * leverage * direction * (exitExecutionPrice - entryExecutionPrice) / entryMarketPrice;
    }

    public static decimal CalculateSwapEur(
        ReversalStrategyParameters parameters,
        string side,
        decimal marginEur,
        decimal entryMarketPrice,
        DateTime fromUtc,
        DateTime toUtc)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        if (parameters.SwapFree || !parameters.SwapLong.HasValue || !parameters.SwapShort.HasValue ||
            string.IsNullOrWhiteSpace(parameters.SwapCalculationType) || marginEur <= 0m ||
            parameters.EffectiveLeverage <= 0m || entryMarketPrice <= 0m || toUtc <= fromUtc)
            return 0m;

        if (parameters.SwapTimeMinutes is < 0 or >= 1440)
            throw new ArgumentOutOfRangeException(nameof(parameters), "Čas rolloveru musí být v rozsahu 0–1439 minut UTC.");

        int periodHours = parameters.SwapPeriodHours > 0 ? parameters.SwapPeriodHours : 24;
        var period = TimeSpan.FromHours(periodHours);
        DateTime nextRollover = fromUtc.Date.AddMinutes(parameters.SwapTimeMinutes);
        while (nextRollover <= fromUtc)
            nextRollover = nextRollover.Add(period);

        decimal rate = side switch
        {
            "BUY" => parameters.SwapLong.Value,
            "SELL" => parameters.SwapShort.Value,
            _ => throw new ArgumentOutOfRangeException(nameof(side), side, "Směr obchodu musí být BUY nebo SELL.")
        };
        decimal notionalEur = marginEur * parameters.EffectiveLeverage;
        decimal totalSwap = 0m;
        while (nextRollover <= toUtc)
        {
            if (parameters.ChargeSwapAtWeekends ||
                nextRollover.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                decimal multiplier = parameters.SwapRollover3Days == ToCTraderDayOfWeek(nextRollover.DayOfWeek) ? 3m : 1m;
                totalSwap += CalculateOneSwap(notionalEur, entryMarketPrice, rate, parameters, periodHours) * multiplier;
            }

            nextRollover = nextRollover.Add(period);
        }

        return totalSwap;
    }

    public static decimal CalculateSwapEur(
        ReversalStrategyParameters parameters,
        string side,
        long volume,
        long lotSize,
        decimal contractSizePerLot,
        decimal entryMarketPrice,
        string quoteCurrency,
        string accountCurrency,
        decimal? quoteToAccountCurrencyRate,
        DateTime fromUtc,
        DateTime toUtc)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        if (parameters.SwapFree)
            return 0m;
        if (!parameters.SwapLong.HasValue || !parameters.SwapShort.HasValue ||
            string.IsNullOrWhiteSpace(parameters.SwapCalculationType))
            return 0m;
        if (parameters.SwapTimeMinutes is < 0 or >= 1440)
            throw new ArgumentOutOfRangeException(nameof(parameters), "Čas rolloveru musí být v rozsahu 0–1439 minut UTC.");
        if (toUtc <= fromUtc)
            return 0m;

        int periodHours = parameters.SwapPeriodHours > 0 ? parameters.SwapPeriodHours : 24;
        if (volume <= 0 || lotSize <= 0 || contractSizePerLot <= 0m || entryMarketPrice <= 0m)
            throw new InvalidOperationException("Objem, kontrakt a vstupní cena musí být dostupné pro výpočet swapu.");

        decimal conversionRate = 1m;
        if (!quoteCurrency.Equals(accountCurrency, StringComparison.OrdinalIgnoreCase))
        {
            if (quoteToAccountCurrencyRate is null or <= 0m)
                throw new InvalidOperationException($"Chybí kurz {quoteCurrency}/{accountCurrency} pro převod swapu.");
            conversionRate = quoteToAccountCurrencyRate.Value;
        }

        decimal rate = side switch
        {
            "BUY" => parameters.SwapLong.Value,
            "SELL" => parameters.SwapShort.Value,
            _ => throw new ArgumentOutOfRangeException(nameof(side), side, "Směr obchodu musí být BUY nebo SELL.")
        };
        decimal lots = CalculateLots(volume, lotSize);
        decimal quoteUnits = lots * contractSizePerLot;
        var period = TimeSpan.FromHours(periodHours);
        DateTime nextRollover = fromUtc.Date.AddMinutes(parameters.SwapTimeMinutes);
        while (nextRollover <= fromUtc)
            nextRollover = nextRollover.Add(period);

        decimal totalSwap = 0m;
        while (nextRollover <= toUtc)
        {
            if (parameters.ChargeSwapAtWeekends ||
                nextRollover.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                decimal quoteSwap = parameters.SwapCalculationType switch
                {
                    "Pips" => quoteUnits * rate * Pow10(-parameters.PipPosition),
                    "Points" => quoteUnits * rate * Pow10(-parameters.Digits),
                    "Percentage" => quoteUnits * entryMarketPrice * rate / 100m * periodHours / (24m * 365m),
                    _ => throw new InvalidOperationException(
                        $"cTrader swap calculation type '{parameters.SwapCalculationType}' is not supported; swap was not calculated.")
                };
                decimal multiplier = parameters.SwapRollover3Days == ToCTraderDayOfWeek(nextRollover.DayOfWeek) ? 3m : 1m;
                totalSwap += quoteSwap * conversionRate * multiplier;
            }
            nextRollover = nextRollover.Add(period);
        }
        return totalSwap;
    }

    private static decimal CalculateOneSwap(
        decimal notionalEur,
        decimal entryPrice,
        decimal rate,
        ReversalStrategyParameters parameters,
        int periodHours)
    {
        return parameters.SwapCalculationType switch
        {
            "Pips" => notionalEur * rate * Pow10(-parameters.PipPosition) / entryPrice,
            "Points" => notionalEur * rate * Pow10(-parameters.Digits) / entryPrice,
            "Percentage" => notionalEur * rate / 100m * periodHours / (24m * 365m),
            _ => throw new InvalidOperationException(
                $"cTrader swap calculation type '{parameters.SwapCalculationType}' is not supported. No swap was calculated.")
        };
    }

    public static bool TryGetAlignedVolume(
        long lotSize,
        long minVolume,
        long maxVolume,
        long stepVolume,
        decimal lots,
        out long volume)
    {
        volume = 0;
        if (lotSize <= 0 || minVolume <= 0 || maxVolume < minVolume || stepVolume <= 0 || lots < 0m)
            return false;

        decimal rawVolume = lots * lotSize;
        if (rawVolume != decimal.Truncate(rawVolume) || rawVolume > long.MaxValue)
            return false;

        volume = decimal.ToInt64(rawVolume);
        long alignedMaxVolume = minVolume + (maxVolume - minVolume) / stepVolume * stepVolume;
        return volume >= minVolume && volume <= alignedMaxVolume &&
            (volume - minVolume) % stepVolume == 0;
    }

    public static long AlignVolumeDown(long lotSize, long minVolume, long maxVolume, long stepVolume, decimal lots)
    {
        if (TryGetAlignedVolume(lotSize, minVolume, maxVolume, stepVolume, lots, out long alignedVolume))
            return alignedVolume;

        if (lotSize <= 0 || minVolume <= 0 || maxVolume < minVolume || stepVolume <= 0)
            throw new ArgumentOutOfRangeException(nameof(lotSize), "Objemová metadata instrumentu nejsou platná.");

        decimal rawVolume = lots * lotSize;
        if (rawVolume <= 0m)
            return minVolume;

        long requestedVolume = rawVolume >= long.MaxValue
            ? long.MaxValue
            : decimal.ToInt64(decimal.Floor(rawVolume));
        long alignedMaxVolume = minVolume + (maxVolume - minVolume) / stepVolume * stepVolume;
        requestedVolume = Math.Clamp(requestedVolume, minVolume, alignedMaxVolume);
        long stepCount = (requestedVolume - minVolume) / stepVolume;
        return minVolume + stepCount * stepVolume;
    }

    public static decimal CalculateRequiredMarginEur(decimal notionalEur, decimal leverage)
    {
        if (notionalEur <= 0m)
            throw new ArgumentOutOfRangeException(nameof(notionalEur), "Notionální hodnota musí být kladná.");
        if (leverage <= 0m)
            throw new ArgumentOutOfRangeException(nameof(leverage), "Páka musí být kladná.");
        return notionalEur / leverage;
    }

    public static long? SelectLargestVolumeWithinMargin(
        IReadOnlyDictionary<long, decimal> marginByVolume,
        decimal targetMarginEur,
        decimal availableMarginEur)
    {
        ArgumentNullException.ThrowIfNull(marginByVolume);
        if (targetMarginEur <= 0m || availableMarginEur <= 0m)
            return null;

        return marginByVolume
            .Where(entry => entry.Key > 0 && entry.Value > 0m &&
                entry.Value <= targetMarginEur && entry.Value <= availableMarginEur)
            .OrderByDescending(entry => entry.Key)
            .Select(entry => (long?)entry.Key)
            .FirstOrDefault();
    }

    public static decimal CalculateLots(long volume, long lotSize)
    {
        if (volume <= 0 || lotSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(volume), "Objem a velikost lotu musí být kladné.");
        return volume / (decimal)lotSize;
    }

    public static bool IsValidVolume(long volume, long lotSize, long minVolume, long maxVolume, long stepVolume)
    {
        if (volume <= 0 || lotSize <= 0 || minVolume <= 0 || maxVolume < minVolume || stepVolume <= 0)
            return false;
        long alignedMaxVolume = minVolume + (maxVolume - minVolume) / stepVolume * stepVolume;
        return volume >= minVolume && volume <= alignedMaxVolume && (volume - minVolume) % stepVolume == 0;
    }

    public static decimal GetHistoricalCurrencyConversionRate(
        HistoricalCurrencyRateSeries rates,
        string sourceCurrency,
        string targetCurrency,
        DateTime timeUtc,
        TimeSpan maximumAge)
    {
        return GetHistoricalCurrencyConversion(rates, sourceCurrency, targetCurrency, timeUtc, maximumAge).Rate;
    }

    public static HistoricalCurrencyConversion GetHistoricalCurrencyConversion(
        HistoricalCurrencyRateSeries rates,
        string sourceCurrency,
        string targetCurrency,
        DateTime timeUtc,
        TimeSpan maximumAge)
    {
        ArgumentNullException.ThrowIfNull(rates);
        if (string.IsNullOrWhiteSpace(sourceCurrency) || string.IsNullOrWhiteSpace(targetCurrency))
            throw new InvalidOperationException("Měna zdroje i cíle musí být dostupná pro převod.");
        if (timeUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Čas převodu musí být v UTC.", nameof(timeUtc));

        string source = sourceCurrency.Trim();
        string target = targetCurrency.Trim();
        if (source.Equals(target, StringComparison.OrdinalIgnoreCase))
            return new HistoricalCurrencyConversion(1m, null);

        bool inverse;
        if (rates.BaseCurrency.Equals(source, StringComparison.OrdinalIgnoreCase) &&
            rates.QuoteCurrency.Equals(target, StringComparison.OrdinalIgnoreCase))
            inverse = false;
        else if (rates.BaseCurrency.Equals(target, StringComparison.OrdinalIgnoreCase) &&
                 rates.QuoteCurrency.Equals(source, StringComparison.OrdinalIgnoreCase))
            inverse = true;
        else
            throw new InvalidOperationException(
                $"Historický měnový pár {rates.BaseCurrency}/{rates.QuoteCurrency} nepřevádí {source}/{target}.");

        int low = 0;
        int high = rates.Rates.Count - 1;
        int latestIndex = -1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            if (rates.Rates[middle].AvailableAtUtc <= timeUtc)
            {
                latestIndex = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        if (latestIndex < 0)
            throw new InvalidOperationException($"Pro čas {timeUtc:O} chybí dokončený historický M1 kurz {source}/{target}.");
        var latest = rates.Rates[latestIndex];
        if (latest.Close <= 0m)
            throw new InvalidOperationException($"Historický kurz {rates.BaseCurrency}/{rates.QuoteCurrency} není kladný.");

        if (maximumAge <= TimeSpan.Zero)
            throw new InvalidOperationException(
                $"Historický kurz {source}/{target} nemá povolenou horní hranici stáří; backtest nesmí používat neomezený carry-forward.");
        TimeSpan age = timeUtc - latest.AvailableAtUtc;
        if (age > maximumAge)
            throw new InvalidOperationException(
                $"Historický kurz {source}/{target} je starý {age.TotalHours:N1} hodin; povolený limit je {maximumAge.TotalHours:N1} hodin (svíčka {latest.TimeUtc:O}, dostupná od {latest.AvailableAtUtc:O}).");

        decimal conversionRate = inverse ? 1m / latest.Close : latest.Close;
        return new HistoricalCurrencyConversion(conversionRate, latest);
    }

    public static decimal CalculatePriceProfitEur(
        string side,
        long volume,
        long lotSize,
        decimal contractSizePerLot,
        decimal entryPrice,
        decimal exitPrice,
        string quoteCurrency,
        string accountCurrency,
        decimal? quoteToAccountCurrencyRate)
    {
        if (volume <= 0 || lotSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(volume), "Objem a velikost lotu musí být kladné.");
        if (contractSizePerLot <= 0m)
            throw new InvalidOperationException("Contract size jednoho lotu není dostupný; P/L nelze bezpečně spočítat.");
        if (entryPrice <= 0m || exitPrice <= 0m)
            throw new ArgumentOutOfRangeException(nameof(entryPrice), "Vstupní a výstupní cena musí být kladné.");

        decimal direction = side switch
        {
            "BUY" => 1m,
            "SELL" => -1m,
            _ => throw new ArgumentOutOfRangeException(nameof(side), side, "Směr obchodu musí být BUY nebo SELL.")
        };

        if (string.IsNullOrWhiteSpace(accountCurrency))
            throw new InvalidOperationException("Měna účtu není dostupná; P/L nelze bezpečně převést.");
        if (string.IsNullOrWhiteSpace(quoteCurrency))
            throw new InvalidOperationException("Měna kotace instrumentu není dostupná; P/L nelze bezpečně převést.");

        decimal lots = CalculateLots(volume, lotSize);
        decimal quoteCurrencyProfit = direction * (exitPrice - entryPrice) * lots * contractSizePerLot;
        if (string.Equals(quoteCurrency, accountCurrency, StringComparison.OrdinalIgnoreCase))
            return quoteCurrencyProfit;
        if (accountCurrency.Equals("EUR", StringComparison.OrdinalIgnoreCase) &&
            quoteToAccountCurrencyRate is null)
            throw new InvalidOperationException($"Chybí kurz {quoteCurrency}/EUR pro výpočet P/L.");
        if (quoteToAccountCurrencyRate is null or <= 0m)
            throw new InvalidOperationException($"Chybí kurz {quoteCurrency}/{accountCurrency} pro výpočet P/L.");

        return quoteCurrencyProfit * quoteToAccountCurrencyRate.Value;
    }

    public static decimal CalculateSpreadCostEur(
        long volume,
        long lotSize,
        decimal contractSizePerLot,
        decimal spreadPrice,
        string quoteCurrency,
        string accountCurrency,
        decimal? quoteToAccountCurrencyRate)
    {
        if (volume <= 0 || lotSize <= 0)
            throw new ArgumentOutOfRangeException(nameof(volume), "Objem a velikost lotu musí být kladné.");
        if (contractSizePerLot <= 0m)
            throw new InvalidOperationException("Contract size jednoho lotu není dostupný; spread nelze bezpečně spočítat.");
        if (spreadPrice < 0m)
            throw new ArgumentOutOfRangeException(nameof(spreadPrice), "Spread nesmí být záporný.");

        if (string.IsNullOrWhiteSpace(accountCurrency))
            throw new InvalidOperationException("Měna účtu není dostupná; spread nelze bezpečně převést.");
        if (string.IsNullOrWhiteSpace(quoteCurrency))
            throw new InvalidOperationException("Měna kotace instrumentu není dostupná; spread nelze bezpečně převést.");

        decimal quoteCurrencyCost = CalculateLots(volume, lotSize) * contractSizePerLot * spreadPrice;
        if (string.Equals(quoteCurrency, accountCurrency, StringComparison.OrdinalIgnoreCase))
            return quoteCurrencyCost;
        if (quoteToAccountCurrencyRate is null or <= 0m)
            throw new InvalidOperationException($"Chybí kurz {quoteCurrency}/{accountCurrency} pro převod spreadu.");
        return quoteCurrencyCost * quoteToAccountCurrencyRate.Value;
    }

    private static decimal Pow10(int exponent)
    {
        decimal value = 1m;
        if (exponent >= 0)
        {
            for (int i = 0; i < exponent; i++) value *= 10m;
        }
        else
        {
            for (int i = 0; i > exponent; i--) value /= 10m;
        }
        return value;
    }

    private static int ToCTraderDayOfWeek(DayOfWeek day) => day == DayOfWeek.Sunday ? 7 : (int)day;
}
