using GalileoTrading.Models;
using OpenAPI.Net;

namespace GalileoTrading.Services;

public static class CTraderDealHistoryMapper
{
    public static CTraderDealHistorySnapshot MapHistory(
        IEnumerable<ProtoOADeal> protocolDeals,
        long accountId,
        long symbolId,
        string instrumentCode,
        string accountCurrency,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtcExclusive,
        DateTimeOffset startedAtUtc,
        DateTimeOffset completedAtUtc,
        bool? hasMore,
        string? instrumentName = null,
        IReadOnlyDictionary<long, CTraderDealSymbolIdentity>? symbolIdentities = null,
        int apiMaximumRows = 10_000)
    {
        ArgumentNullException.ThrowIfNull(protocolDeals);
        if (apiMaximumRows <= 0)
            throw new ArgumentOutOfRangeException(nameof(apiMaximumRows));
        var (normalizedFromUtc, normalizedToUtc) =
            CTraderDealHistoryRequestUtilities.NormalizeAndValidateInterval(fromUtc, toUtcExclusive);
        ProtoOADeal[] responseDeals = protocolDeals.ToArray();
        Dictionary<long, int> dealIdCounts = responseDeals
            .Where(deal => deal is { HasDealId: true } && deal.DealId > 0)
            .GroupBy(deal => deal.DealId)
            .ToDictionary(group => group.Key, group => group.Count());
        HashSet<long> duplicatedDealIds = dealIdCounts
            .Where(pair => pair.Value > 1)
            .Select(pair => pair.Key)
            .ToHashSet();
        CTraderDealSnapshot[] classifiedDeals = responseDeals
            .Select(deal => Classify(deal, symbolId, normalizedFromUtc, normalizedToUtc,
                deal is { HasDealId: true } && deal.DealId > 0 && duplicatedDealIds.Contains(deal.DealId),
                symbolIdentities))
            .ToArray();
        CTraderDealSnapshot[] includedDeals = classifiedDeals
            .Where(deal => deal.ClassificationReason == "Included")
            .OrderBy(deal => deal.ExecutionTimestampUtc)
            .ThenBy(deal => deal.DealId)
            .ToArray();
        CTraderDealSnapshot[] excludedDeals = classifiedDeals
            .Where(deal => deal.ClassificationReason != "Included")
            .ToArray();
        int matchingDealCount = classifiedDeals.Count(deal =>
            deal.SymbolId == symbolId && IsWithinUtcInterval(deal.ExecutionTimestampUtc, normalizedFromUtc, normalizedToUtc));
        int missingDealIdCount = responseDeals.Count(deal => deal is null || !deal.HasDealId);
        int invalidDealIdCount = responseDeals.Count(deal => deal is { HasDealId: true } && deal.DealId <= 0);
        int missingOrderIdCount = responseDeals.Count(deal => deal is null || !deal.HasOrderId);
        int missingPositionIdCount = responseDeals.Count(deal => deal is null || !deal.HasPositionId);
        int missingSymbolIdCount = responseDeals.Count(deal => deal is null || !deal.HasSymbolId);
        int invalidSymbolIdCount = responseDeals.Count(deal => deal is { HasSymbolId: true } && deal.SymbolId <= 0);
        int missingExecutionTimestampCount = responseDeals.Count(deal => deal is null || !deal.HasExecutionTimestamp);
        int invalidExecutionTimestampCount = responseDeals.Count(deal => deal is { HasExecutionTimestamp: true } &&
            TryConvertUnixTimestamp(deal.ExecutionTimestamp) is null);
        int duplicateDealIdValueCount = duplicatedDealIds.Count;
        int duplicateDealRecordCount = duplicatedDealIds.Sum(id => dealIdCounts[id]);
        int duplicateDealIds = duplicateDealRecordCount - duplicateDealIdValueCount;
        int uniqueDealIdCount = responseDeals
            .Where(deal => deal is { HasDealId: true })
            .Select(deal => deal.DealId)
            .Distinct()
            .Count();
        int unclassifiedDealCount = excludedDeals.Count(deal => deal.ClassificationReason == "Unclassified");
        int financialMappingIssueCount = classifiedDeals.Sum(deal => deal.DataQualityIssues.Count(issue =>
            issue is "MissingMoneyDigits" or "UnsupportedMoneyDigits" or "InvalidExecutionPrice" or "InvalidBaseToUsdConversionRate" or
                "InvalidCloseEntryPrice" or "InvalidQuoteToDepositConversionRate"));
        Dictionary<string, int> excludedCountsByPrimaryReason = excludedDeals
            .GroupBy(deal => deal.ClassificationReason, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        Dictionary<string, int> excludedCountsByReason = excludedDeals
            .SelectMany(deal => new[] { deal.ClassificationReason }.Concat(deal.AdditionalExclusionReasons))
            .GroupBy(reason => reason, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        bool responseReachedMaximumRows = responseDeals.Length >= apiMaximumRows;
        bool responseMayBeTruncated = hasMore is true || (hasMore is null && responseReachedMaximumRows);
        if (includedDeals.Length + excludedDeals.Length != responseDeals.Length)
            throw new InvalidDataException("Deal classification lost an API response record.");

        string status = hasMore is null
            ? "ApiResponseUnverifiable"
            : hasMore.Value ? "ApiResponseIncomplete"
            : duplicateDealIds > 0 ? "DuplicateDealIdsDetected"
            : financialMappingIssueCount > 0 ? "FinancialMappingIssuesDetected"
            : missingDealIdCount + invalidDealIdCount + missingOrderIdCount + missingPositionIdCount +
                missingSymbolIdCount + invalidSymbolIdCount + missingExecutionTimestampCount +
                invalidExecutionTimestampCount + unclassifiedDealCount > 0
                ? "MissingDealIdentifiersDetected"
            : responseDeals.Length > 0 && matchingDealCount == 0 ? "NoMatchingInstrumentDeals"
            : "Loaded";
        var errors = new List<string>();
        if (hasMore is null)
            errors.Add("cTrader response neobsahovala povinné hasMore; úplnost exportu nelze potvrdit.");
        else if (hasMore.Value)
            errors.Add("cTrader oznámil další výsledky nad limit 10 000; rozhraní DealList SDK 1.4.4 neposkytuje offset ani další stránkovací token. Zkrať interval a spusť export znovu.");
        if (duplicateDealIds > 0)
            errors.Add($"cTrader vrátil {duplicateDealIdValueCount} opakovaných DealId hodnot ({duplicateDealRecordCount} záznamů, {duplicateDealIds} opakování navíc); všechny záznamy s opakovaným ID jsou vyřazeny z hlavního seznamu.");
        if (missingDealIdCount + invalidDealIdCount + missingOrderIdCount + missingPositionIdCount > 0)
            errors.Add($"Identifikátory chybí/nejsou platné: DealId missing={missingDealIdCount}, invalid={invalidDealIdCount}; OrderId missing={missingOrderIdCount}; PositionId missing={missingPositionIdCount}.");
        if (missingSymbolIdCount + invalidSymbolIdCount > 0)
            errors.Add($"Příslušnost k symbolu nelze ověřit u {missingSymbolIdCount} záznamů bez SymbolId a {invalidSymbolIdCount} záznamů s neplatným SymbolId; jsou zahrnuty v exportu vyřazených dealů.");
        if (missingExecutionTimestampCount + invalidExecutionTimestampCount > 0)
            errors.Add($"Čas exekuce chybí u {missingExecutionTimestampCount} záznamů a je neplatný u {invalidExecutionTimestampCount}; tyto záznamy jsou zahrnuty v exportu vyřazených dealů.");
        if (unclassifiedDealCount > 0)
            errors.Add($"{unclassifiedDealCount} položek odpovědi nebylo možné klasifikovat jako ProtoOADeal; záznamy jsou zachovány jako Unclassified.");
        if (responseDeals.Length > 0 && matchingDealCount == 0)
            errors.Add($"API vrátilo {responseDeals.Length} záznamů, ale žádný nemá současně požadovaný SymbolId a čas v požadovaném intervalu; zkontroluj excluded-deals.json/csv.");
        if (financialMappingIssueCount > 0)
            errors.Add($"Bylo zjištěno {financialMappingIssueCount} problémů mapování finančních hodnot; dostupné původní raw hodnoty jsou zachovány a nepřevoditelné mapované částky zůstávají null.");
        string? error = errors.Count == 0 ? null : string.Join(" ", errors);

        return new CTraderDealHistorySnapshot
        {
            Status = status,
            AccountId = accountId,
            SymbolId = symbolId,
            InstrumentCode = instrumentCode,
            InstrumentName = string.IsNullOrWhiteSpace(instrumentName) ? null : instrumentName,
            AccountCurrency = accountCurrency,
            RequestedFromUtc = normalizedFromUtc,
            RequestedToUtcExclusive = normalizedToUtc,
            StartedAtUtc = startedAtUtc.ToUniversalTime(),
            CompletedAtUtc = completedAtUtc.ToUniversalTime(),
            ApiResponseDealCount = responseDeals.Length,
            IncludedDealCount = includedDeals.Length,
            MatchingDealCount = matchingDealCount,
            DuplicateDealIdCount = duplicateDealIds,
            MissingDealIdCount = missingDealIdCount,
            MissingOrderIdCount = missingOrderIdCount,
            MissingPositionIdCount = missingPositionIdCount,
            MissingSymbolIdCount = missingSymbolIdCount,
            UnverifiedSymbolAssociationCount = missingSymbolIdCount,
            UnverifiedExecutionTimestampCount = missingExecutionTimestampCount + invalidExecutionTimestampCount,
            ExcludedOtherSymbolOrOutOfRangeCount = excludedDeals.Count(deal =>
                deal.ClassificationReason is "OtherSymbolId" or "OutsideRequestedInterval" ||
                deal.AdditionalExclusionReasons.Contains("OtherSymbolId") ||
                deal.AdditionalExclusionReasons.Contains("OutsideRequestedInterval")),
            HasMore = hasMore,
            Error = error,
            ClassificationSummary = new CTraderDealClassificationSummary
            {
                ApiResponseDealCount = responseDeals.Length,
                IncludedDealCount = includedDeals.Length,
                ExcludedDealCount = excludedDeals.Length,
                UniqueDealIdCount = uniqueDealIdCount,
                DuplicateDealIdCount = duplicateDealIds,
                DuplicateDealIdValueCount = duplicateDealIdValueCount,
                DuplicateDealRecordCount = duplicateDealRecordCount,
                MissingDealIdCount = missingDealIdCount,
                InvalidDealIdCount = invalidDealIdCount,
                MissingSymbolIdCount = missingSymbolIdCount,
                InvalidSymbolIdCount = invalidSymbolIdCount,
                MissingExecutionTimestampCount = missingExecutionTimestampCount,
                InvalidExecutionTimestampCount = invalidExecutionTimestampCount,
                UnclassifiedDealCount = unclassifiedDealCount,
                FinancialMappingIssueCount = financialMappingIssueCount,
                HasMore = hasMore,
                ApiMaximumRows = apiMaximumRows,
                ApiResponseReachedMaximumRows = responseReachedMaximumRows,
                ApiResponseMayBeTruncated = responseMayBeTruncated,
                ExcludedDealCountByPrimaryReason = excludedCountsByPrimaryReason,
                ExcludedDealCountByReason = excludedCountsByReason
            },
            Deals = includedDeals,
            ExcludedDeals = excludedDeals
        };
    }

    public static bool IsWithinUtcInterval(DateTimeOffset? timestamp, DateTimeOffset fromInclusive, DateTimeOffset toExclusive)
    {
        if (!timestamp.HasValue)
            return false;
        DateTimeOffset utc = timestamp.Value.ToUniversalTime();
        return utc >= fromInclusive.ToUniversalTime() && utc < toExclusive.ToUniversalTime();
    }

    private static CTraderDealSnapshot Classify(
        ProtoOADeal? deal,
        long requestedSymbolId,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtcExclusive,
        bool duplicateDealId,
        IReadOnlyDictionary<long, CTraderDealSymbolIdentity>? symbolIdentities)
    {
        if (deal is null)
        {
            return new CTraderDealSnapshot
            {
                ClassificationReason = "Unclassified",
                DataQualityIssues = ["NullApiDealRecord"]
            };
        }

        CTraderDealSnapshot mapped = Map(deal);
        var exclusionReasons = new List<string>();
        if (duplicateDealId)
            exclusionReasons.Add("DuplicateDealId");
        if (!deal.HasSymbolId)
            exclusionReasons.Add("MissingSymbolId");
        else if (deal.SymbolId <= 0)
            exclusionReasons.Add("InvalidSymbolId");
        else if (deal.SymbolId != requestedSymbolId)
            exclusionReasons.Add("OtherSymbolId");

        if (!deal.HasExecutionTimestamp)
            exclusionReasons.Add("MissingExecutionTimestamp");
        else if (mapped.ExecutionTimestampUtc is null)
            exclusionReasons.Add("InvalidExecutionTimestamp");
        else if (!IsWithinUtcInterval(mapped.ExecutionTimestampUtc, fromUtc, toUtcExclusive))
            exclusionReasons.Add("OutsideRequestedInterval");

        var dataQualityIssues = new List<string>();
        if (!deal.HasDealId)
            dataQualityIssues.Add("MissingDealId");
        else if (deal.DealId <= 0)
            dataQualityIssues.Add("InvalidDealId");
        if (!deal.HasOrderId)
            dataQualityIssues.Add("MissingOrderId");
        if (!deal.HasPositionId)
            dataQualityIssues.Add("MissingPositionId");
        if (!deal.HasMoneyDigits && (deal.HasCommission || HasCloseMoneyValues(deal.ClosePositionDetail)))
            dataQualityIssues.Add("MissingMoneyDigits");
        bool hasMonetaryValues = deal.HasCommission || HasCloseMoneyValues(deal.ClosePositionDetail);
        if (hasMonetaryValues &&
            ((deal.HasMoneyDigits && deal.MoneyDigits > 28) ||
             (deal.ClosePositionDetail is { HasMoneyDigits: true, MoneyDigits: > 28 })))
            dataQualityIssues.Add("UnsupportedMoneyDigits");
        if (deal.HasExecutionPrice && TryConvertDecimal(deal.ExecutionPrice) is null)
            dataQualityIssues.Add("InvalidExecutionPrice");
        if (deal.HasBaseToUsdConversionRate && TryConvertDecimal(deal.BaseToUsdConversionRate) is null)
            dataQualityIssues.Add("InvalidBaseToUsdConversionRate");
        if (deal.ClosePositionDetail is { HasEntryPrice: true } closeDetail &&
            TryConvertDecimal(closeDetail.EntryPrice) is null)
            dataQualityIssues.Add("InvalidCloseEntryPrice");
        if (deal.ClosePositionDetail is { HasQuoteToDepositConversionRate: true } closeRate &&
            TryConvertDecimal(closeRate.QuoteToDepositConversionRate) is null)
            dataQualityIssues.Add("InvalidQuoteToDepositConversionRate");
        if (deal.HasCreateTimestamp && mapped.CreateTimestampUtc is null)
            dataQualityIssues.Add("InvalidCreateTimestamp");
        if (deal.HasUtcLastUpdateTimestamp && mapped.UtcLastUpdateTimestampUtc is null)
            dataQualityIssues.Add("InvalidUtcLastUpdateTimestamp");

        string? symbolCode = null;
        string? symbolName = null;
        if (deal.HasSymbolId && deal.SymbolId > 0 && symbolIdentities is not null)
        {
            if (symbolIdentities.TryGetValue(deal.SymbolId, out CTraderDealSymbolIdentity? identity))
            {
                symbolCode = identity.SymbolCode;
                symbolName = identity.SymbolName;
            }
            else
            {
                dataQualityIssues.Add("SymbolNotFoundInCurrentCatalog");
            }
        }

        string classificationReason = exclusionReasons.FirstOrDefault() ?? "Included";
        string? classificationDetail = null;
        if (exclusionReasons.Contains("OutsideRequestedInterval") && mapped.ExecutionTimestampUtc is DateTimeOffset executionUtc)
        {
            classificationDetail = executionUtc < fromUtc
                ? "BeforeIntervalStart"
                : "AtOrAfterExclusiveIntervalEnd";
        }
        else if (exclusionReasons.Contains("InvalidExecutionTimestamp"))
        {
            classificationDetail = "ExecutionTimestamp is outside the DateTimeOffset Unix-millisecond range.";
        }

        return mapped with
        {
            SymbolCode = symbolCode,
            SymbolName = symbolName,
            ClassificationReason = classificationReason,
            AdditionalExclusionReasons = exclusionReasons.Skip(1).ToArray(),
            DataQualityIssues = dataQualityIssues,
            ClassificationDetail = classificationDetail
        };
    }

    public static CTraderDealSnapshot Map(ProtoOADeal? deal)
    {
        ArgumentNullException.ThrowIfNull(deal);

        ProtoOAClosePositionDetail? protocolCloseDetail = deal.ClosePositionDetail;
        bool hasClosePositionDetail = protocolCloseDetail is not null &&
            (protocolCloseDetail.HasEntryPrice || protocolCloseDetail.HasGrossProfit ||
             protocolCloseDetail.HasSwap || protocolCloseDetail.HasCommission || protocolCloseDetail.HasBalance ||
             protocolCloseDetail.HasBalanceVersion ||
             protocolCloseDetail.HasQuoteToDepositConversionRate || protocolCloseDetail.HasClosedVolume ||
             protocolCloseDetail.HasMoneyDigits || protocolCloseDetail.HasPnlConversionFee);
        CTraderClosePositionDetailSnapshot? closeDetail = hasClosePositionDetail
            ? MapClosePositionDetail(protocolCloseDetail!)
            : null;

        return new CTraderDealSnapshot
        {
            DealId = deal.HasDealId ? deal.DealId : null,
            OrderId = deal.HasOrderId ? deal.OrderId : null,
            PositionId = deal.HasPositionId ? deal.PositionId : null,
            SymbolId = deal.HasSymbolId ? deal.SymbolId : null,
            CreateTimestampRawMilliseconds = deal.HasCreateTimestamp ? deal.CreateTimestamp : null,
            CreateTimestampUtc = deal.HasCreateTimestamp ? TryConvertUnixTimestamp(deal.CreateTimestamp) : null,
            ExecutionTimestampRawMilliseconds = deal.HasExecutionTimestamp ? deal.ExecutionTimestamp : null,
            ExecutionTimestampUtc = deal.HasExecutionTimestamp ? TryConvertUnixTimestamp(deal.ExecutionTimestamp) : null,
            UtcLastUpdateTimestampRawMilliseconds = deal.HasUtcLastUpdateTimestamp
                ? deal.UtcLastUpdateTimestamp : null,
            UtcLastUpdateTimestampUtc = deal.HasUtcLastUpdateTimestamp
                ? TryConvertUnixTimestamp(deal.UtcLastUpdateTimestamp) : null,
            VolumeRawApiUnits = deal.HasVolume ? deal.Volume : null,
            VolumeApiUnits = deal.HasVolume ? deal.Volume / 100m : null,
            FilledVolumeRawApiUnits = deal.HasFilledVolume ? deal.FilledVolume : null,
            FilledVolumeApiUnits = deal.HasFilledVolume ? deal.FilledVolume / 100m : null,
            ExecutionPriceRaw = deal.HasExecutionPrice ? deal.ExecutionPrice : null,
            ExecutionPrice = deal.HasExecutionPrice ? TryConvertDecimal(deal.ExecutionPrice) : null,
            TradeSide = deal.HasTradeSide ? deal.TradeSide.ToString() : null,
            DealStatus = deal.HasDealStatus ? deal.DealStatus.ToString() : null,
            MarginRate = deal.HasMarginRate ? deal.MarginRate : null,
            CommissionRaw = deal.HasCommission ? deal.Commission : null,
            CommissionMoneyDigits = deal.HasMoneyDigits ? deal.MoneyDigits : null,
            CommissionAccountCurrency = DecodeMoneyForSnapshot(
                deal.HasCommission ? deal.Commission : null,
                deal.HasMoneyDigits ? deal.MoneyDigits : null),
            BaseToUsdConversionRateRaw = deal.HasBaseToUsdConversionRate ? deal.BaseToUsdConversionRate : null,
            BaseToUsdConversionRate = deal.HasBaseToUsdConversionRate
                ? TryConvertDecimal(deal.BaseToUsdConversionRate)
                : null,
            ClosePositionDetail = closeDetail
        };
    }

    public static decimal? DecodeMoney(long? rawAmount, uint? moneyDigits)
    {
        if (!rawAmount.HasValue || !moneyDigits.HasValue)
            return null;
        if (moneyDigits.Value > 28)
            throw new ArgumentOutOfRangeException(nameof(moneyDigits), moneyDigits,
                "cTrader moneyDigits exceeds the precision supported by decimal.");

        decimal scale = 1m;
        for (uint digit = 0; digit < moneyDigits.Value; digit++)
            scale *= 10m;
        return rawAmount.Value / scale;
    }

    private static CTraderClosePositionDetailSnapshot MapClosePositionDetail(
        ProtoOAClosePositionDetail detail)
    {
        uint? moneyDigits = detail.HasMoneyDigits ? detail.MoneyDigits : null;
        long? grossProfitRaw = detail.HasGrossProfit ? detail.GrossProfit : null;
        long? swapRaw = detail.HasSwap ? detail.Swap : null;
        long? commissionRaw = detail.HasCommission ? detail.Commission : null;
        long? balanceRaw = detail.HasBalance ? detail.Balance : null;
        long? conversionFeeRaw = detail.HasPnlConversionFee ? detail.PnlConversionFee : null;

        return new CTraderClosePositionDetailSnapshot
        {
            EntryPriceRaw = detail.HasEntryPrice ? detail.EntryPrice : null,
            EntryPrice = detail.HasEntryPrice ? TryConvertDecimal(detail.EntryPrice) : null,
            BalanceVersionRaw = detail.HasBalanceVersion ? detail.BalanceVersion : null,
            GrossProfitRaw = grossProfitRaw,
            SwapRaw = swapRaw,
            CommissionRaw = commissionRaw,
            BalanceRaw = balanceRaw,
            QuoteToDepositConversionRateRaw = detail.HasQuoteToDepositConversionRate
                ? detail.QuoteToDepositConversionRate
                : null,
            QuoteToDepositConversionRate = detail.HasQuoteToDepositConversionRate
                ? TryConvertDecimal(detail.QuoteToDepositConversionRate)
                : null,
            ClosedVolumeRawApiUnits = detail.HasClosedVolume ? detail.ClosedVolume : null,
            MoneyDigits = moneyDigits,
            PnlConversionFeeRaw = conversionFeeRaw,
            GrossProfitAccountCurrency = DecodeMoneyForSnapshot(grossProfitRaw, moneyDigits),
            SwapAccountCurrency = DecodeMoneyForSnapshot(swapRaw, moneyDigits),
            CommissionAccountCurrency = DecodeMoneyForSnapshot(commissionRaw, moneyDigits),
            BalanceAccountCurrency = DecodeMoneyForSnapshot(balanceRaw, moneyDigits),
            PnlConversionFeeAccountCurrency = DecodeMoneyForSnapshot(conversionFeeRaw, moneyDigits)
        };
    }

    private static decimal? DecodeMoneyForSnapshot(long? rawAmount, uint? moneyDigits) =>
        moneyDigits is > 28 ? null : DecodeMoney(rawAmount, moneyDigits);

    private static decimal? TryConvertDecimal(double value)
    {
        if (!double.IsFinite(value) || value > (double)decimal.MaxValue || value < (double)decimal.MinValue)
            return null;
        try
        {
            decimal converted = (decimal)value;
            return value != 0d && converted == 0m ? null : converted;
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    private static bool HasCloseMoneyValues(ProtoOAClosePositionDetail? detail) => detail is not null &&
        (detail.HasGrossProfit || detail.HasSwap || detail.HasCommission || detail.HasBalance ||
         detail.HasPnlConversionFee);

    private static DateTimeOffset? TryConvertUnixTimestamp(long timestampMilliseconds)
    {
        try
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(timestampMilliseconds);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
