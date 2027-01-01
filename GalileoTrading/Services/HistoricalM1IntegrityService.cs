using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed record HistoricalM1IntegrityLoadResult(
    IReadOnlyList<CandleRow> Candles,
    HistoricalM1VerificationSnapshot Verification);

public sealed class HistoricalM1IntegrityService
{
    private const uint SecondsPerDay = 24 * 60 * 60;
    private const uint SecondsPerWeek = 7 * SecondsPerDay;

    public async Task<HistoricalM1IntegrityLoadResult> CheckAndRepairAsync(
        HistoryDatabase database,
        long accountId,
        long symbolId,
        string symbolName,
        DateTime fromUtc,
        DateTime toUtcExclusive,
        TradingCalendarSnapshot? calendar,
        Func<DateTimeOffset, DateTimeOffset, CancellationToken, Task<IReadOnlyList<CandleRow>>> fetchMissingAsync,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(fetchMissingAsync);
        ValidateRange(fromUtc, toUtcExclusive);
        cancellationToken.ThrowIfCancellationRequested();

        var candles = await database.LoadCandlesAsync(accountId, symbolId, "M1", fromUtc,
            toUtcExclusive.AddTicks(-1));
        var coverage = await database.LoadCandleCoverageAsync(accountId, symbolId, "M1", fromUtc,
            toUtcExclusive);
        var verification = await Task.Run(
            () => Check(fromUtc, toUtcExclusive, candles, coverage, calendar, cancellationToken, symbolId),
            cancellationToken);
        if (verification.Status != M1HistoryCompletenessStatus.Incomplete || verification.MissingIntervals.Count == 0)
            return new HistoricalM1IntegrityLoadResult(candles, verification);

        foreach (var missing in verification.MissingIntervals)
        {
            IReadOnlyList<CandleCoverageRange> requestIntervals = HistoricalM1DownloadService.SplitAtUtcDayBoundaries(
                missing.FromUtc, missing.ToUtcExclusive);
            foreach (CandleCoverageRange requestInterval in requestIntervals)
            {
                cancellationToken.ThrowIfCancellationRequested();
                IReadOnlyList<CandleRow> fetched = await fetchMissingAsync(
                    new DateTimeOffset(requestInterval.StartUtc),
                    new DateTimeOffset(requestInterval.EndUtcExclusive),
                    cancellationToken);
                await database.SaveCandlesAndCoverageAsync(accountId, symbolId, symbolName, fetched,
                    requestInterval.StartUtc, requestInterval.EndUtcExclusive, "M1");
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        candles = await database.LoadCandlesAsync(accountId, symbolId, "M1", fromUtc,
            toUtcExclusive.AddTicks(-1));
        coverage = await database.LoadCandleCoverageAsync(accountId, symbolId, "M1", fromUtc,
            toUtcExclusive);
        verification = await Task.Run(
            () => Check(fromUtc, toUtcExclusive, candles, coverage, calendar, cancellationToken, symbolId),
            cancellationToken);
        return new HistoricalM1IntegrityLoadResult(candles, verification);
    }

    public static HistoricalM1VerificationSnapshot Check(
        DateTime fromUtc,
        DateTime toUtcExclusive,
        IEnumerable<CandleRow> candles,
        IEnumerable<CandleCoverageRange> coverage,
        TradingCalendarSnapshot? calendar,
        CancellationToken cancellationToken = default,
        long? expectedSymbolId = null)
    {
        ArgumentNullException.ThrowIfNull(candles);
        ArgumentNullException.ThrowIfNull(coverage);
        ValidateRange(fromUtc, toUtcExclusive);

        CandleRow[] candleSnapshot = candles
            .Where(candle => candle.TimeUtc >= fromUtc && candle.TimeUtc < toUtcExclusive)
            .OrderBy(candle => candle.TimeUtc)
            .ToArray();
        var baseline = new HistoricalM1VerificationSnapshot
        {
            FromUtc = fromUtc,
            ToUtcExclusive = toUtcExclusive,
            LoadedCandleCount = candleSnapshot.Length,
            FirstCandleUtc = candleSnapshot.Length == 0 ? null : candleSnapshot[0].TimeUtc,
            LastCandleUtc = candleSnapshot.Length == 0 ? null : candleSnapshot[^1].TimeUtc,
            CalendarSource = calendar?.Source ?? ""
        };

        foreach (var candle in candleSnapshot)
        {
            if (candle.TimeUtc.Kind != DateTimeKind.Utc || candle.TimeUtc.Ticks % TimeSpan.TicksPerMinute != 0)
                return baseline with
                {
                    Status = M1HistoryCompletenessStatus.Unverifiable,
                    Diagnostic = $"Svíčka {candle.TimeUtc:O} nemá zarovnaný čas začátku v UTC."
                };
        }

        if (!TryValidateCalendar(calendar, fromUtc, toUtcExclusive, expectedSymbolId,
                out var periods, out string calendarError))
            return baseline with
            {
                Status = M1HistoryCompletenessStatus.Unverifiable,
                Diagnostic = calendarError
            };

        if (!TryNormalizeCoverage(coverage, fromUtc, toUtcExclusive, out var coveredRanges, out string coverageError))
            return baseline with
            {
                Status = M1HistoryCompletenessStatus.Unverifiable,
                Diagnostic = coverageError
            };

        var candleTimes = candleSnapshot.Select(candle => candle.TimeUtc).ToHashSet();
        var missingIntervals = new List<HistoricalM1IntervalSnapshot>();
        DateTime? missingStart = null;
        DateTime? previousMissing = null;
        int expectedMinutes = 0;
        int scannedMinutes = 0;
        int missingUncoveredMinutes = 0;
        int coveredWithoutCandleMinutes = 0;
        int coverageIndex = 0;

        for (DateTime minuteUtc = fromUtc; minuteUtc < toUtcExclusive; minuteUtc = minuteUtc.AddMinutes(1))
        {
            if ((scannedMinutes++ & 0xFFF) == 0)
                cancellationToken.ThrowIfCancellationRequested();

            ValidatedPeriod period = FindPeriod(periods, minuteUtc);
            if (!IsTradingMinute(minuteUtc, period))
            {
                FlushMissingInterval();
                continue;
            }

            expectedMinutes++;
            while (coverageIndex < coveredRanges.Length && coveredRanges[coverageIndex].EndUtcExclusive <= minuteUtc)
                coverageIndex++;
            bool isCovered = coverageIndex < coveredRanges.Length &&
                coveredRanges[coverageIndex].StartUtc <= minuteUtc &&
                coveredRanges[coverageIndex].EndUtcExclusive > minuteUtc;

            if (candleTimes.Contains(minuteUtc))
            {
                FlushMissingInterval();
                continue;
            }

            if (isCovered)
            {
                coveredWithoutCandleMinutes++;
                FlushMissingInterval();
                continue;
            }

            missingUncoveredMinutes++;
            if (missingStart is null)
                missingStart = minuteUtc;
            else if (previousMissing != minuteUtc.AddMinutes(-1))
            {
                FlushMissingInterval();
                missingStart = minuteUtc;
            }
            previousMissing = minuteUtc;
        }
        FlushMissingInterval();

        if (missingUncoveredMinutes > 0)
        {
            return baseline with
            {
                Status = M1HistoryCompletenessStatus.Incomplete,
                Diagnostic = $"V místě očekávaného obchodování nebylo staženo {missingUncoveredMinutes:N0} minut; " +
                    $"je třeba doplnit {missingIntervals.Count:N0} přesných intervalů." +
                    (coveredWithoutCandleMinutes > 0
                        ? $" Dalších {coveredWithoutCandleMinutes:N0} minut je pokryto požadavkem API bez odpovídající svíčky a nelze je klasifikovat."
                        : ""),
                ExpectedTradingMinuteCount = expectedMinutes,
                MissingUncoveredMinuteCount = missingUncoveredMinutes,
                CoveredMinuteWithoutCandleCount = coveredWithoutCandleMinutes,
                MissingIntervals = Array.AsReadOnly(missingIntervals.ToArray())
            };
        }

        if (coveredWithoutCandleMinutes > 0)
        {
            return baseline with
            {
                Status = M1HistoryCompletenessStatus.Unverifiable,
                Diagnostic = $"{coveredWithoutCandleMinutes:N0} očekávaných obchodních minut nemá M1 svíčku, přestože jejich interval byl úspěšně požadován. cTrader Open API nedokládá, zda takový výsledek znamená chybějící data nebo minutu bez baru; historie proto není označena jako kompletní.",
                ExpectedTradingMinuteCount = expectedMinutes,
                CoveredMinuteWithoutCandleCount = coveredWithoutCandleMinutes
            };
        }

        return baseline with
        {
            Status = M1HistoryCompletenessStatus.Complete,
            Diagnostic = expectedMinutes == 0
                ? "Kalendář pokrývá celý požadovaný interval a pro tuto dobu neobsahuje žádné obchodní minuty."
                : $"Všech {expectedMinutes:N0} očekávaných obchodních minut má uloženou M1 svíčku.",
            ExpectedTradingMinuteCount = expectedMinutes
        };

        void FlushMissingInterval()
        {
            if (missingStart.HasValue && previousMissing.HasValue)
                missingIntervals.Add(new HistoricalM1IntervalSnapshot(missingStart.Value, previousMissing.Value.AddMinutes(1)));
            missingStart = null;
            previousMissing = null;
        }
    }

    private static bool TryValidateCalendar(
        TradingCalendarSnapshot? calendar,
        DateTime fromUtc,
        DateTime toUtcExclusive,
        long? expectedSymbolId,
        out ValidatedPeriod[] periods,
        out string diagnostic)
    {
        periods = [];
        if (calendar?.Periods is not { Count: > 0 } calendarPeriods)
        {
            diagnostic = "Chybí instrumentový obchodní kalendář; nelze určit očekávané M1 minuty.";
            return false;
        }
        if (expectedSymbolId.HasValue && calendar.SymbolId != expectedSymbolId.Value)
        {
            diagnostic = $"Obchodní kalendář patří symbolu {calendar.SymbolId?.ToString() ?? "bez ID"}, nikoli požadovanému symbolu {expectedSymbolId.Value}.";
            return false;
        }

        var sorted = calendarPeriods.OrderBy(period => period.EffectiveFromUtc).ToArray();
        var validated = new List<ValidatedPeriod>(sorted.Length);
        DateTime? previousEnd = null;
        foreach (TradingCalendarPeriodSnapshot period in sorted)
        {
            if (period.EffectiveFromUtc is not DateTime start || period.EffectiveToUtcExclusive is not DateTime end)
            {
                diagnostic = "cTrader poskytl aktuální plán obchodování, ale ne jeho historické datum účinnosti; plán nelze bezpečně použít k ověření tohoto období.";
                return false;
            }
            if (start.Kind != DateTimeKind.Utc || end.Kind != DateTimeKind.Utc || end <= start ||
                start.Ticks % TimeSpan.TicksPerMinute != 0 || end.Ticks % TimeSpan.TicksPerMinute != 0)
            {
                diagnostic = "Obchodní kalendář obsahuje neplatné nebo na minuty nezarovnané UTC hranice účinnosti.";
                return false;
            }
            if (previousEnd.HasValue && start < previousEnd.Value)
            {
                diagnostic = "Obchodní kalendáře instrumentu se časově překrývají; nelze jednoznačně určit platný plán.";
                return false;
            }
            previousEnd = end;

            if (end <= fromUtc || start >= toUtcExclusive)
                continue;
            if (string.IsNullOrWhiteSpace(period.ScheduleTimeZone))
            {
                diagnostic = "Obchodní kalendář neobsahuje časové pásmo instrumentu.";
                return false;
            }
            if (period.WeeklyIntervals is not { Count: > 0 } weeklyIntervals || weeklyIntervals.Any(interval =>
                    interval.StartSecond >= interval.EndSecond || interval.EndSecond > SecondsPerWeek))
            {
                diagnostic = "Obchodní kalendář nemá platné týdenní obchodní intervaly.";
                return false;
            }

            TimeZoneInfo scheduleTimeZone;
            try
            {
                scheduleTimeZone = TimeZoneInfo.FindSystemTimeZoneById(period.ScheduleTimeZone);
            }
            catch (TimeZoneNotFoundException)
            {
                diagnostic = $"Časové pásmo instrumentu '{period.ScheduleTimeZone}' není v systému dostupné.";
                return false;
            }
            catch (InvalidTimeZoneException)
            {
                diagnostic = $"Časové pásmo instrumentu '{period.ScheduleTimeZone}' není platné.";
                return false;
            }

            if (period.Holidays is null)
            {
                diagnostic = "Obchodní kalendář obsahuje neplatný seznam svátků.";
                return false;
            }
            var holidays = new List<ValidatedHoliday>(period.Holidays.Count);
            foreach (TradingHolidaySnapshot holiday in period.Holidays)
            {
                if (holiday.HolidayDateEpochDays is not long holidayDateEpochDays ||
                    holiday.IsRecurring is not bool isRecurring ||
                    string.IsNullOrWhiteSpace(holiday.ScheduleTimeZone) ||
                    holiday.StartSecond is not int holidayStart || holiday.EndSecond is not int holidayEnd ||
                    holidayStart < 0 || holidayEnd > SecondsPerDay || holidayStart >= holidayEnd)
                {
                    diagnostic = "Svátková výjimka nemá úplné časové pásmo a platný interval; kalendář nelze bezpečně ověřit.";
                    return false;
                }

                DateOnly holidayDate;
                TimeZoneInfo holidayTimeZone;
                try
                {
                    holidayDate = DateOnly.FromDateTime(DateTime.UnixEpoch.AddDays(holidayDateEpochDays));
                    holidayTimeZone = TimeZoneInfo.FindSystemTimeZoneById(holiday.ScheduleTimeZone);
                }
                catch (ArgumentOutOfRangeException)
                {
                    diagnostic = "Svátková výjimka obsahuje neplatné datum.";
                    return false;
                }
                catch (TimeZoneNotFoundException)
                {
                    diagnostic = $"Časové pásmo svátkové výjimky '{holiday.ScheduleTimeZone}' není v systému dostupné.";
                    return false;
                }
                catch (InvalidTimeZoneException)
                {
                    diagnostic = $"Časové pásmo svátkové výjimky '{holiday.ScheduleTimeZone}' není platné.";
                    return false;
                }
                holidays.Add(new ValidatedHoliday(holidayDate, isRecurring, holidayTimeZone,
                    holidayStart, holidayEnd));
            }

            validated.Add(new ValidatedPeriod(start, end, scheduleTimeZone,
                weeklyIntervals.ToArray(), holidays.ToArray()));
        }

        DateTime cursor = fromUtc;
        foreach (ValidatedPeriod period in validated)
        {
            if (period.EndUtcExclusive <= cursor)
                continue;
            if (period.StartUtc > cursor)
            {
                diagnostic = $"Historický plán obchodování nepokrývá interval {cursor:O} až {period.StartUtc:O} UTC.";
                return false;
            }
            cursor = period.EndUtcExclusive < toUtcExclusive ? period.EndUtcExclusive : toUtcExclusive;
            if (cursor >= toUtcExclusive)
                break;
        }
        if (cursor < toUtcExclusive)
        {
            diagnostic = $"Historický plán obchodování nepokrývá požadovaný konec intervalu od {cursor:O} UTC.";
            return false;
        }

        periods = validated.ToArray();
        diagnostic = "";
        return true;
    }

    private static bool TryNormalizeCoverage(
        IEnumerable<CandleCoverageRange> coverage,
        DateTime fromUtc,
        DateTime toUtcExclusive,
        out CandleCoverageRange[] normalized,
        out string diagnostic)
    {
        var ranges = new List<CandleCoverageRange>();
        foreach (CandleCoverageRange range in coverage)
        {
            if (range.StartUtc.Kind != DateTimeKind.Utc || range.EndUtcExclusive.Kind != DateTimeKind.Utc ||
                range.EndUtcExclusive <= range.StartUtc)
            {
                normalized = [];
                diagnostic = "SQLite CandleCoverage obsahuje neplatný UTC interval.";
                return false;
            }

            DateTime start = range.StartUtc > fromUtc ? range.StartUtc : fromUtc;
            DateTime end = range.EndUtcExclusive < toUtcExclusive ? range.EndUtcExclusive : toUtcExclusive;
            if (end > start)
                ranges.Add(new CandleCoverageRange(start, end));
        }

        var merged = new List<CandleCoverageRange>();
        foreach (CandleCoverageRange range in ranges.OrderBy(range => range.StartUtc))
        {
            if (merged.Count == 0 || range.StartUtc > merged[^1].EndUtcExclusive)
            {
                merged.Add(range);
                continue;
            }
            CandleCoverageRange previous = merged[^1];
            if (range.EndUtcExclusive > previous.EndUtcExclusive)
                merged[^1] = previous with { EndUtcExclusive = range.EndUtcExclusive };
        }

        normalized = merged.ToArray();
        diagnostic = "";
        return true;
    }

    private static ValidatedPeriod FindPeriod(ValidatedPeriod[] periods, DateTime minuteUtc)
    {
        int low = 0;
        int high = periods.Length - 1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            ValidatedPeriod period = periods[middle];
            if (minuteUtc < period.StartUtc)
                high = middle - 1;
            else if (minuteUtc >= period.EndUtcExclusive)
                low = middle + 1;
            else
                return period;
        }
        throw new InvalidOperationException($"Historický plán obchodování nepokrývá {minuteUtc:O} UTC.");
    }

    private static bool IsTradingMinute(DateTime minuteUtc, ValidatedPeriod period)
    {
        DateTime minuteEndUtc = minuteUtc.AddMinutes(1);
        for (DateTime secondUtc = minuteUtc; secondUtc < minuteEndUtc; secondUtc = secondUtc.AddSeconds(1))
        {
            if (IsTradingSecond(secondUtc, period))
                return true;
        }
        return false;
    }

    private static bool IsTradingSecond(DateTime secondUtc, ValidatedPeriod period)
    {
        DateTime local = TimeZoneInfo.ConvertTimeFromUtc(secondUtc, period.TimeZone);
        uint secondOfWeek = (uint)local.DayOfWeek * SecondsPerDay + (uint)local.TimeOfDay.TotalSeconds;
        if (!period.Intervals.Any(interval => interval.StartSecond <= secondOfWeek && secondOfWeek < interval.EndSecond))
            return false;

        foreach (ValidatedHoliday holiday in period.Holidays)
        {
            DateTime holidayLocal = TimeZoneInfo.ConvertTimeFromUtc(secondUtc, holiday.TimeZone);
            DateOnly date = DateOnly.FromDateTime(holidayLocal);
            bool matchingDate = holiday.IsRecurring
                ? date.Month == holiday.Date.Month && date.Day == holiday.Date.Day
                : date == holiday.Date;
            if (!matchingDate)
                continue;

            int secondOfDay = (int)holidayLocal.TimeOfDay.TotalSeconds;
            if (holiday.StartSecond <= secondOfDay && secondOfDay < holiday.EndSecond)
                return false;
        }
        return true;
    }

    private static void ValidateRange(DateTime fromUtc, DateTime toUtcExclusive)
    {
        if (fromUtc.Kind != DateTimeKind.Utc || toUtcExclusive.Kind != DateTimeKind.Utc ||
            fromUtc.Ticks % TimeSpan.TicksPerMinute != 0 ||
            toUtcExclusive.Ticks % TimeSpan.TicksPerMinute != 0 || toUtcExclusive <= fromUtc)
            throw new ArgumentOutOfRangeException(nameof(toUtcExclusive),
                "Historický interval musí mít celé minuty UTC a kladnou délku.");
    }

    private sealed record ValidatedPeriod(
        DateTime StartUtc,
        DateTime EndUtcExclusive,
        TimeZoneInfo TimeZone,
        TradingSessionIntervalSnapshot[] Intervals,
        ValidatedHoliday[] Holidays);

    private sealed record ValidatedHoliday(
        DateOnly Date,
        bool IsRecurring,
        TimeZoneInfo TimeZone,
        int StartSecond,
        int EndSecond);
}
