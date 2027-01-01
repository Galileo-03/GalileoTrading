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
        bool? hasMore)
    {
        ArgumentNullException.ThrowIfNull(protocolDeals);
        var (normalizedFromUtc, normalizedToUtc) =
            CTraderDealHistoryRequestUtilities.NormalizeAndValidateInterval(fromUtc, toUtcExclusive);
        ProtoOADeal[] responseDeals = protocolDeals.ToArray();
        ProtoOADeal[] matchingDeals = responseDeals
            .Where(deal => deal.SymbolId == symbolId && deal.HasExecutionTimestamp &&
                IsWithinUtcInterval(DateTimeOffset.FromUnixTimeMilliseconds(deal.ExecutionTimestamp), normalizedFromUtc, normalizedToUtc))
            .OrderBy(deal => deal.ExecutionTimestamp)
            .ThenBy(deal => deal.DealId)
            .ToArray();
        int duplicateDealIds = matchingDeals.Length - matchingDeals.Select(deal => deal.DealId).Distinct().Count();
        string status = hasMore is null
            ? "ApiResponseUnverifiable"
            : hasMore.Value ? "ApiResponseIncomplete"
            : duplicateDealIds > 0 ? "DuplicateDealIdsDetected"
            : "Loaded";
        var errors = new List<string>();
        if (hasMore is null)
            errors.Add("cTrader response neobsahovala povinné hasMore; úplnost exportu nelze potvrdit.");
        else if (hasMore.Value)
            errors.Add("cTrader oznámil další výsledky nad limit 10 000; rozhraní DealList SDK 1.4.4 neposkytuje offset ani další stránkovací token. Zkrať interval a spusť export znovu.");
        if (duplicateDealIds > 0)
            errors.Add($"cTrader vrátil {duplicateDealIds} duplicitních DealId; záznamy jsou zachovány a výsledek vyžaduje kontrolu.");
        string? error = errors.Count == 0 ? null : string.Join(" ", errors);

        return new CTraderDealHistorySnapshot
        {
            Status = status,
            AccountId = accountId,
            SymbolId = symbolId,
            InstrumentCode = instrumentCode,
            AccountCurrency = accountCurrency,
            RequestedFromUtc = normalizedFromUtc,
            RequestedToUtcExclusive = normalizedToUtc,
            StartedAtUtc = startedAtUtc.ToUniversalTime(),
            CompletedAtUtc = completedAtUtc.ToUniversalTime(),
            ApiResponseDealCount = responseDeals.Length,
            MatchingDealCount = matchingDeals.Length,
            DuplicateDealIdCount = duplicateDealIds,
            ExcludedOtherSymbolOrOutOfRangeCount = responseDeals.Length - matchingDeals.Length,
            HasMore = hasMore,
            Error = error,
            Deals = matchingDeals.Select(Map).ToArray()
        };
    }

    public static bool IsWithinUtcInterval(DateTimeOffset? timestamp, DateTimeOffset fromInclusive, DateTimeOffset toExclusive)
    {
        if (!timestamp.HasValue)
            return false;
        DateTimeOffset utc = timestamp.Value.ToUniversalTime();
        return utc >= fromInclusive.ToUniversalTime() && utc < toExclusive.ToUniversalTime();
    }

    public static CTraderDealSnapshot Map(ProtoOADeal? deal)
    {
        ArgumentNullException.ThrowIfNull(deal);

        ProtoOAClosePositionDetail? protocolCloseDetail = deal.ClosePositionDetail;
        bool hasClosePositionDetail = protocolCloseDetail is not null &&
            (protocolCloseDetail.HasEntryPrice || protocolCloseDetail.HasGrossProfit ||
             protocolCloseDetail.HasSwap || protocolCloseDetail.HasCommission || protocolCloseDetail.HasBalance ||
             protocolCloseDetail.HasQuoteToDepositConversionRate || protocolCloseDetail.HasClosedVolume ||
             protocolCloseDetail.HasMoneyDigits || protocolCloseDetail.HasPnlConversionFee);
        CTraderClosePositionDetailSnapshot? closeDetail = hasClosePositionDetail
            ? MapClosePositionDetail(protocolCloseDetail!)
            : null;

        return new CTraderDealSnapshot
        {
            DealId = deal.DealId,
            OrderId = deal.OrderId,
            PositionId = deal.PositionId,
            SymbolId = deal.SymbolId,
            CreateTimestampUtc = deal.HasCreateTimestamp
                ? DateTimeOffset.FromUnixTimeMilliseconds(deal.CreateTimestamp)
                : null,
            ExecutionTimestampUtc = deal.HasExecutionTimestamp
                ? DateTimeOffset.FromUnixTimeMilliseconds(deal.ExecutionTimestamp)
                : null,
            VolumeRawApiUnits = deal.HasVolume ? deal.Volume : null,
            VolumeApiUnits = deal.HasVolume ? deal.Volume / 100m : null,
            FilledVolumeRawApiUnits = deal.HasFilledVolume ? deal.FilledVolume : null,
            FilledVolumeApiUnits = deal.HasFilledVolume ? deal.FilledVolume / 100m : null,
            ExecutionPrice = deal.HasExecutionPrice ? (decimal)deal.ExecutionPrice : null,
            TradeSide = deal.HasTradeSide ? deal.TradeSide.ToString() : null,
            DealStatus = deal.HasDealStatus ? deal.DealStatus.ToString() : null,
            CommissionRaw = deal.HasCommission ? deal.Commission : null,
            CommissionMoneyDigits = deal.HasMoneyDigits ? deal.MoneyDigits : null,
            CommissionAccountCurrency = DecodeMoney(
                deal.HasCommission ? deal.Commission : null,
                deal.HasMoneyDigits ? deal.MoneyDigits : null),
            BaseToUsdConversionRate = deal.HasBaseToUsdConversionRate
                ? (decimal)deal.BaseToUsdConversionRate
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
            EntryPrice = detail.HasEntryPrice ? (decimal)detail.EntryPrice : null,
            GrossProfitRaw = grossProfitRaw,
            SwapRaw = swapRaw,
            CommissionRaw = commissionRaw,
            BalanceRaw = balanceRaw,
            QuoteToDepositConversionRate = detail.HasQuoteToDepositConversionRate
                ? (decimal)detail.QuoteToDepositConversionRate
                : null,
            ClosedVolumeRawApiUnits = detail.HasClosedVolume ? detail.ClosedVolume : null,
            MoneyDigits = moneyDigits,
            PnlConversionFeeRaw = conversionFeeRaw,
            GrossProfitAccountCurrency = DecodeMoney(grossProfitRaw, moneyDigits),
            SwapAccountCurrency = DecodeMoney(swapRaw, moneyDigits),
            CommissionAccountCurrency = DecodeMoney(commissionRaw, moneyDigits),
            BalanceAccountCurrency = DecodeMoney(balanceRaw, moneyDigits),
            PnlConversionFeeAccountCurrency = DecodeMoney(conversionFeeRaw, moneyDigits)
        };
    }
}
