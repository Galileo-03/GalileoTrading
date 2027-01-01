using GalileoTrading.Models;
using OpenAPI.Net;

namespace GalileoTrading.Services;

public static class CTraderDealHistoryMapper
{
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
            VolumeRawApiUnits = deal.Volume,
            VolumeApiUnits = deal.Volume / 100m,
            FilledVolumeRawApiUnits = deal.FilledVolume,
            FilledVolumeApiUnits = deal.FilledVolume / 100m,
            ExecutionPrice = deal.HasExecutionPrice ? (decimal)deal.ExecutionPrice : null,
            TradeSide = deal.HasTradeSide ? deal.TradeSide.ToString() : "",
            DealStatus = deal.HasDealStatus ? deal.DealStatus.ToString() : "",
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
