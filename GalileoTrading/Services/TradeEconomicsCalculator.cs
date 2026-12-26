using GalileoTrading.Models;

namespace GalileoTrading.Services;

public static class TradeEconomicsCalculator
{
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
