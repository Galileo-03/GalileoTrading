using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed record HistoricalFxRateAvailabilityFailure(
    DateTime EventTimeUtc,
    HistoricalFxRate? LastPriorCompletedRate,
    HistoricalFxRate? FirstFutureRate,
    TimeSpan? LastPriorRateAge,
    string FailureKind,
    string CalculatorMessage);

public static class HistoricalFxRateAvailabilityValidator
{
    public static HistoricalFxRateAvailabilityFailure? FindFirstUnavailable(
        HistoricalCurrencyRateSeries? rates,
        string sourceCurrency,
        string targetCurrency,
        IEnumerable<DateTime> eventTimesUtc,
        TimeSpan maximumAge)
    {
        ArgumentNullException.ThrowIfNull(eventTimesUtc);
        if (string.IsNullOrWhiteSpace(sourceCurrency) || string.IsNullOrWhiteSpace(targetCurrency))
            throw new ArgumentException("Měna zdroje i cíle musí být dostupná pro převod.");

        DateTime[] eventTimes = eventTimesUtc.Order().ToArray();
        if (eventTimes.Any(time => time.Kind != DateTimeKind.Utc))
            throw new ArgumentException("Časy událostí musí být v UTC.", nameof(eventTimesUtc));
        if (sourceCurrency.Equals(targetCurrency, StringComparison.OrdinalIgnoreCase) || eventTimes.Length == 0)
            return null;

        foreach (DateTime eventTimeUtc in eventTimes)
        {
            if (rates is null)
                return new HistoricalFxRateAvailabilityFailure(eventTimeUtc, null, null, null,
                    "MissingHistory", $"Pro čas {eventTimeUtc:O} chybí historická řada {sourceCurrency}/{targetCurrency}.");

            try
            {
                TradeEconomicsCalculator.GetHistoricalCurrencyConversion(
                    rates, sourceCurrency, targetCurrency, eventTimeUtc, maximumAge);
            }
            catch (InvalidOperationException exception)
            {
                HistoricalFxRate? lastPrior = rates.Rates
                    .Where(rate => rate.AvailableAtUtc <= eventTimeUtc)
                    .LastOrDefault();
                HistoricalFxRate? firstFuture = rates.Rates
                    .FirstOrDefault(rate => rate.AvailableAtUtc > eventTimeUtc);
                TimeSpan? age = lastPrior is null ? null : eventTimeUtc - lastPrior.AvailableAtUtc;
                string failureKind = lastPrior is null
                    ? "MissingHistory"
                    : age.HasValue && age.Value > maximumAge ? "RateTooOld" : "ConversionProblem";
                return new HistoricalFxRateAvailabilityFailure(eventTimeUtc, lastPrior, firstFuture,
                    age, failureKind, exception.Message);
            }
        }

        return null;
    }

    public static string FormatDiagnostic(
        string simulationInstrumentCode,
        string sourceCurrency,
        string targetCurrency,
        CurrencyConversionSymbol conversionSymbol,
        HistoricalFxCacheLoadResult cache,
        HistoricalFxRateAvailabilityFailure failure)
    {
        ArgumentNullException.ThrowIfNull(conversionSymbol);
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(failure);

        string lastRate = failure.LastPriorCompletedRate is null
            ? "žádná dokončená předchozí svíčka"
            : $"svíčka {failure.LastPriorCompletedRate.TimeUtc:O}, dostupná {failure.LastPriorCompletedRate.AvailableAtUtc:O}, " +
              $"stáří {failure.LastPriorRateAge?.TotalHours.ToString("N1") ?? "n/d"} hodin";
        string futureRate = failure.FirstFutureRate is null
            ? ""
            : $" Nejbližší budoucí svíčka je {failure.FirstFutureRate.TimeUtc:O}, dostupná {failure.FirstFutureRate.AvailableAtUtc:O}.";
        string cause = failure.FailureKind switch
        {
            "MissingHistory" => "chybějící historie nebo žádná dokončená předchozí svíčka",
            "RateTooOld" => "poslední kurz překročil maximální stáří 7 dní",
            _ => "jiný problém s převodem"
        };

        return $"Instrument {simulationInstrumentCode}: pro {failure.EventTimeUtc:O} není použitelný historický kurz {sourceCurrency}/{targetCurrency}. " +
            $"Převodní instrument {conversionSymbol.Instrument.Code} (SymbolId {conversionSymbol.Instrument.Id}, " +
            $"{(conversionSymbol.Inverse ? "obrácená" : "přímá")} konverze). " +
            $"Poslední dokončená předchozí FX svíčka: {lastRate}.{futureRate} " +
            $"Požadovaný rozsah [{cache.RequestedFromUtc:O}, {cache.RequestedToUtcExclusive:O}) UTC. " +
            $"Svíčky před doplněním {cache.CachedCandleCount:N0}, nově staženo {cache.DownloadedCandleCount:N0}, " +
            $"po doplnění {cache.Candles.Count:N0}, API požadavky {cache.NetworkRequestCount:N0}. " +
            $"Příčina: {cause} ({failure.FailureKind}). {failure.CalculatorMessage}";
    }
}
