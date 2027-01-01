using GalileoTrading.Models;
using GalileoTrading.Services;
using OpenAPI.Net;
using Xunit;

namespace GalileoTrading.Tests;

public sealed class CTraderDealHistoryMapperTests
{
    [Fact]
    public void Map_PreservesDealAndCloseCommissionsSeparatelyUsingTheirMoneyDigits()
    {
        var deal = new ProtoOADeal
        {
            DealId = 12,
            OrderId = 8,
            PositionId = 4,
            SymbolId = 2,
            CreateTimestamp = 1_798_761_600_000,
            ExecutionTimestamp = 1_798_761_601_000,
            UtcLastUpdateTimestamp = 1_798_761_602_000,
            Volume = 12_345,
            FilledVolume = 12_300,
            MarginRate = 1.25,
            Commission = 25_500_000,
            MoneyDigits = 8,
            ClosePositionDetail = new ProtoOAClosePositionDetail
            {
                BalanceVersion = 42,
                Commission = 47_000_000,
                GrossProfit = 1_234_000_000,
                PnlConversionFee = 1_250_000,
                MoneyDigits = 8
            }
        };

        CTraderDealSnapshot mapped = CTraderDealHistoryMapper.Map(deal);

        Assert.Equal(123.45m, mapped.VolumeApiUnits);
        Assert.Equal(123m, mapped.FilledVolumeApiUnits);
        Assert.Equal(1_798_761_600_000, mapped.CreateTimestampRawMilliseconds);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1_798_761_600_000), mapped.CreateTimestampUtc);
        Assert.Equal(1_798_761_601_000, mapped.ExecutionTimestampRawMilliseconds);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1_798_761_602_000), mapped.UtcLastUpdateTimestampUtc);
        Assert.Equal(1.25, mapped.MarginRate);
        Assert.Equal(0.255m, mapped.CommissionAccountCurrency);
        Assert.Equal(42L, mapped.ClosePositionDetail?.BalanceVersionRaw);
        Assert.Equal(0.47m, mapped.ClosePositionDetail?.CommissionAccountCurrency);
        Assert.Equal(12.34m, mapped.ClosePositionDetail?.GrossProfitAccountCurrency);
        Assert.Equal(0.0125m, mapped.ClosePositionDetail?.PnlConversionFeeAccountCurrency);
    }

    [Fact]
    public void Map_DoesNotTurnMissingMoneyDigitsOrMissingCommissionIntoZero()
    {
        var deal = new ProtoOADeal
        {
            DealId = 12,
            Commission = 0
        };

        CTraderDealSnapshot mapped = CTraderDealHistoryMapper.Map(deal);

        Assert.Equal(0L, mapped.CommissionRaw);
        Assert.Null(mapped.CommissionMoneyDigits);
        Assert.Null(mapped.CommissionAccountCurrency);
        Assert.Null(mapped.ClosePositionDetail);

        CTraderDealSnapshot missingCommission = CTraderDealHistoryMapper.Map(new ProtoOADeal());
        Assert.Null(missingCommission.CommissionRaw);
        Assert.Null(missingCommission.CommissionAccountCurrency);
        Assert.Null(missingCommission.VolumeRawApiUnits);
        Assert.Null(missingCommission.FilledVolumeRawApiUnits);
        Assert.Null(missingCommission.TradeSide);
        Assert.Null(missingCommission.DealStatus);
    }

    [Fact]
    public void Map_PreservesMissingIdentifiersAsNullInsteadOfZero()
    {
        CTraderDealSnapshot mapped = CTraderDealHistoryMapper.Map(new ProtoOADeal());

        Assert.Null(mapped.DealId);
        Assert.Null(mapped.OrderId);
        Assert.Null(mapped.PositionId);
        Assert.Null(mapped.SymbolId);
    }

    [Fact]
    public void DecodeMoney_RejectsScaleBeyondDecimalPrecision()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CTraderDealHistoryMapper.DecodeMoney(1, 29));
    }

    [Fact]
    public void Csv_KeepsDealAndCloseCommissionColumnsDistinct()
    {
        string csv = CTraderDealHistoryExporter.WriteCsv(
        [
            new CTraderDealSnapshot
            {
                DealId = 7,
                CommissionRaw = 100,
                CommissionMoneyDigits = 2,
                CommissionAccountCurrency = 1m,
                ClosePositionDetail = new CTraderClosePositionDetailSnapshot
                {
                    CommissionRaw = 250,
                    MoneyDigits = 2,
                    CommissionAccountCurrency = 2.5m
                }
            }
        ]);

        string[] lines = csv.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        string[] header = lines[0].Split(',').Select(Unquote).ToArray();
        string[] row = lines[1].Split(',').Select(Unquote).ToArray();

        int dealCommissionIndex = Array.IndexOf(header, "CommissionAccountCurrency");
        int closeCommissionIndex = Array.IndexOf(header, "CloseCommissionAccountCurrency");
        Assert.True(dealCommissionIndex >= 0);
        Assert.True(closeCommissionIndex >= 0);
        Assert.Equal(header.Length, row.Length);
        Assert.Equal("1", row[dealCommissionIndex]);
        Assert.Equal("2.5", row[closeCommissionIndex]);
    }

    private static string Unquote(string value) => value.Trim('"').Replace("\"\"", "\"");
}
