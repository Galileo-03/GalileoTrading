using System.Text.Json;
using GalileoTrading.Models;
using GalileoTrading.Services;
using OpenAPI.Net;

namespace GalileoTrading.Tests;

public sealed class CTraderFinancialDiagnosticsTests
{
    [Fact]
    public void MapInstrumentMetadata_PreservesIdentityRawAndDecodedFinancialValues()
    {
        var symbol = new ProtoOASymbol
        {
            SymbolId = 42,
            LotSize = 10_000_000,
            MinVolume = 100,
            MaxVolume = 2_000_000,
            StepVolume = 100,
            CommissionType = (ProtoOACommissionType)3,
            PreciseTradingCommissionRate = 500,
            MinCommissionType = ProtoOAMinCommissionType.QuoteCurrency,
            PreciseMinCommission = 250_000_000,
            MinCommissionAsset = "USD",
            PnlConversionFeeRate = 1
        };
        typeof(ProtoOASymbol).GetProperty("Commission")!.SetValue(symbol, 150_000_000L);
        byte[] fieldTagAndValue = [0xC2, 0x02, 0x05, (byte)'u', (byte)'n', (byte)'i', (byte)'t', (byte)'s'];
        byte[] symbolBytes = Google.Protobuf.MessageExtensions.ToByteArray(symbol).Concat(fieldTagAndValue).ToArray();
        ProtoOASymbol withUnits = ProtoOASymbol.Parser.ParseFrom(symbolBytes);
        var baseAsset = new ProtoOAAsset { AssetId = 3, Name = "EUR" };
        var quoteAsset = new ProtoOAAsset { AssetId = 4, Name = "USD" };

        CTraderInstrumentFinancialMetadataSnapshot snapshot = CTraderFinancialDiagnosticsMapper.MapInstrumentMetadata(
            1001, "EUR", "XAUUSD", "Gold", withUnits, 3, 4, baseAsset, quoteAsset,
            DateTimeOffset.Parse("2027-01-02T03:04:05Z"));

        Assert.Equal(1001, snapshot.AccountId);
        Assert.Equal(42, snapshot.SymbolId);
        Assert.Equal("Gold", snapshot.InstrumentName);
        Assert.Equal("EUR", snapshot.BaseAsset.CurrencyCode);
        Assert.Equal("USD", snapshot.QuoteAsset.CurrencyCode);
        Assert.Equal(10_000_000, snapshot.LotSizeRawProtocol);
        Assert.Equal(100_000m, snapshot.LotSizeRawUnits);
        Assert.Equal(10_000_000m, snapshot.LotSizeApiUnitsDerived);
        Assert.Contains("contract units per lot", snapshot.LotSizeDecodeRule);
        Assert.Contains("same protocol scale", snapshot.LotSizeDecodeRule);
        Assert.Equal(150_000_000, snapshot.CommissionBaseRaw);
        Assert.Contains("base amount", snapshot.CommissionBaseAvailability);
        Assert.Equal(100, snapshot.MinVolumeRawProtocol);
        Assert.Equal(1m, snapshot.MinVolumeApiUnits);
        Assert.Equal("units", snapshot.MeasurementUnitsRaw);
        Assert.Equal("units", snapshot.MeasurementUnitsDecoded);
        Assert.Equal(3, snapshot.CommissionTypeRaw);
        Assert.Equal(500, snapshot.PreciseTradingCommissionRateRaw);
        Assert.Equal(0.005m, snapshot.PreciseTradingCommissionRateDecoded);
        Assert.Equal("percent of traded value", snapshot.TradingCommissionRateUnit);
        Assert.Equal(250_000_000, snapshot.PreciseMinCommissionRaw);
        Assert.Equal(2.5m, snapshot.PreciseMinCommissionDecoded);
        Assert.Equal("USD", snapshot.MinCommissionAssetCurrency);
        Assert.Equal(1, snapshot.PnlConversionFeeRateRaw);
        Assert.Equal(0.0001m, snapshot.PnlConversionFeeRateFraction);
        Assert.Equal(0.01m, snapshot.PnlConversionFeeRatePercent);
        Assert.Contains("CapturedAtUtc", snapshot.MetadataValidityNote);
        Assert.Null(snapshot.TradingCommissionRateLegacyRaw);
        Assert.Null(snapshot.MinCommissionLegacyRaw);
    }

    [Fact]
    public void MapInstrumentMetadata_KeepsMissingMetadataNullAndUnknownCommissionRaw()
    {
        var snapshot = CTraderFinancialDiagnosticsMapper.MapInstrumentMetadata(
            1001, "EUR", "XBRUSD", "Brent", new ProtoOASymbol
            {
                SymbolId = 51,
                CommissionType = (ProtoOACommissionType)99,
                PreciseTradingCommissionRate = 12_345
            }, null, null, null, null, DateTimeOffset.UtcNow);

        Assert.Null(snapshot.BaseAsset.AssetId);
        Assert.Null(snapshot.QuoteAsset.CurrencyCode);
        Assert.Null(snapshot.LotSizeRawProtocol);
        Assert.Null(snapshot.MeasurementUnitsRaw);
        Assert.Null(snapshot.CommissionBaseRaw);
        Assert.Equal(99, snapshot.CommissionTypeRaw);
        Assert.Equal(12_345, snapshot.PreciseTradingCommissionRateRaw);
        Assert.Null(snapshot.PreciseTradingCommissionRateDecoded);
        Assert.Contains("Unsupported", snapshot.TradingCommissionRateDecodeRule);
        Assert.Null(snapshot.PnlConversionFeeRateRaw);
        Assert.Null(snapshot.PnlConversionFeeRateFraction);
    }

    [Fact]
    public void MapHistory_UsesUtcInclusiveStartExclusiveEndAndMarksIncompleteOrDuplicateResponses()
    {
        DateTimeOffset from = DateTimeOffset.Parse("2027-01-01T00:00:00Z");
        DateTimeOffset to = from.AddMinutes(1);
        long fromMs = from.ToUnixTimeMilliseconds();
        long toMs = to.ToUnixTimeMilliseconds();
        ProtoOADeal[] protocolDeals =
        [
            new() { DealId = 1, SymbolId = 8, ExecutionTimestamp = fromMs, Commission = 100, MoneyDigits = 2 },
            new() { DealId = 2, SymbolId = 8, ExecutionTimestamp = toMs - 1, Commission = 200, MoneyDigits = 2 },
            new() { DealId = 3, SymbolId = 8, ExecutionTimestamp = toMs, Commission = 300, MoneyDigits = 2 },
            new() { DealId = 1, SymbolId = 8, ExecutionTimestamp = fromMs, Commission = 100, MoneyDigits = 2 }
        ];

        CTraderDealHistorySnapshot incomplete = CTraderDealHistoryMapper.MapHistory(
            protocolDeals, 1, 8, "XAUUSD", "EUR", from, to, from, to, true);

        Assert.Equal("ApiResponseIncomplete", incomplete.Status);
        Assert.Equal(3, incomplete.MatchingDealCount);
        Assert.Equal(1, incomplete.IncludedDealCount);
        Assert.Equal(3, incomplete.ClassificationSummary.ExcludedDealCount);
        Assert.Equal(1, incomplete.DuplicateDealIdCount);
        Assert.Equal(1, incomplete.ExcludedOtherSymbolOrOutOfRangeCount);
        Assert.True(incomplete.HasMore);
        Assert.Equal(from, incomplete.RequestedFromUtc);
        Assert.Equal(to, incomplete.RequestedToUtcExclusive);
        Assert.Contains("offset", incomplete.Error);
        Assert.All(incomplete.Deals, deal => Assert.True(deal.ExecutionTimestampUtc >= from && deal.ExecutionTimestampUtc < to));
        Assert.Equal(2, incomplete.ExcludedDeals.Count(deal => deal.ClassificationReason == "DuplicateDealId"));
        Assert.Equal("OutsideRequestedInterval", Assert.Single(incomplete.ExcludedDeals,
            deal => deal.DealId == 3).ClassificationReason);
        Assert.Equal(4, incomplete.ClassificationSummary.ApiResponseDealCount);
        Assert.Equal(incomplete.ClassificationSummary.ApiResponseDealCount,
            incomplete.ClassificationSummary.IncludedDealCount + incomplete.ClassificationSummary.ExcludedDealCount);
        Assert.Equal(1, incomplete.ClassificationSummary.DuplicateDealIdValueCount);
        Assert.Equal(2, incomplete.ClassificationSummary.DuplicateDealRecordCount);
        Assert.Equal(1, incomplete.ClassificationSummary.ExcludedDealCountByPrimaryReason["OutsideRequestedInterval"]);
        Assert.Equal(2, incomplete.ClassificationSummary.ExcludedDealCountByPrimaryReason["DuplicateDealId"]);

        CTraderDealHistorySnapshot duplicate = CTraderDealHistoryMapper.MapHistory(
            protocolDeals.Take(2).Append(protocolDeals[3]), 1, 8, "XAUUSD", "EUR", from, to, from, to, false);
        Assert.Equal("DuplicateDealIdsDetected", duplicate.Status);
        Assert.Equal(1, duplicate.DuplicateDealIdCount);
        Assert.Equal(1, duplicate.IncludedDealCount);
        Assert.Equal(2, duplicate.ExcludedDeals.Count);
        Assert.NotNull(duplicate.Error);

        CTraderDealHistorySnapshot unverifiable = CTraderDealHistoryMapper.MapHistory(
            [], 1, 8, "XAUUSD", "EUR", from, to, from, to, null);
        Assert.Equal("ApiResponseUnverifiable", unverifiable.Status);
        Assert.Null(unverifiable.HasMore);
    }

    [Fact]
    public void MapHistory_ExcludesUnverifiableInstrumentOrTimeAndPreservesAllIdentifiers()
    {
        DateTimeOffset from = DateTimeOffset.Parse("2027-01-01T00:00:00Z");
        DateTimeOffset to = from.AddMinutes(1);
        long fromMs = from.ToUnixTimeMilliseconds();
        ProtoOADeal[] protocolDeals =
        [
            new() { SymbolId = 8, ExecutionTimestamp = fromMs, Commission = 0, MoneyDigits = 2 },
            new() { DealId = 2, OrderId = 3, PositionId = 4, ExecutionTimestamp = fromMs + 1 },
            new() { DealId = 8, OrderId = 9, PositionId = 10, SymbolId = 8 },
            new() { DealId = 5, OrderId = 6, PositionId = 7, SymbolId = 9, ExecutionTimestamp = fromMs + 2 }
        ];

        CTraderDealHistorySnapshot history = CTraderDealHistoryMapper.MapHistory(
            protocolDeals, 1, 8, "XAUUSD", "EUR", from, to, from, to, false);

        Assert.Equal("MissingDealIdentifiersDetected", history.Status);
        Assert.Equal(1, history.IncludedDealCount);
        Assert.Equal(1, history.MatchingDealCount);
        Assert.Equal(1, history.UnverifiedSymbolAssociationCount);
        Assert.Equal(1, history.UnverifiedExecutionTimestampCount);
        Assert.Equal(1, history.MissingDealIdCount);
        Assert.Equal(1, history.MissingOrderIdCount);
        Assert.Equal(1, history.MissingPositionIdCount);
        Assert.Equal(1, history.MissingSymbolIdCount);
        Assert.Equal(1, history.ExcludedOtherSymbolOrOutOfRangeCount);
        Assert.Equal(0, history.DuplicateDealIdCount);
        Assert.Equal(1, history.Deals.Count);
        Assert.Equal(3, history.ExcludedDeals.Count);
        CTraderDealSnapshot missingIds = Assert.Single(history.Deals, deal => deal.DealId is null);
        Assert.Null(missingIds.OrderId);
        Assert.Null(missingIds.PositionId);
        Assert.Equal(0L, missingIds.CommissionRaw);
        Assert.Equal(0m, missingIds.CommissionAccountCurrency);
        Assert.Equal("MissingSymbolId", Assert.Single(history.ExcludedDeals,
            deal => deal.DealId == 2).ClassificationReason);
        Assert.Null(Assert.Single(history.ExcludedDeals, deal => deal.DealId == 2).SymbolId);
        Assert.Equal("MissingExecutionTimestamp", Assert.Single(history.ExcludedDeals,
            deal => deal.DealId == 8).ClassificationReason);
        Assert.Null(Assert.Single(history.ExcludedDeals, deal => deal.DealId == 8).ExecutionTimestampUtc);
        Assert.Equal("OtherSymbolId", Assert.Single(history.ExcludedDeals,
            deal => deal.DealId == 5).ClassificationReason);
        Assert.Contains("nelze ověřit", history.Error);
    }

    [Fact]
    public void MapHistory_ClassifiesSymbolTimeBoundariesAndAllReasonsForDuplicateRecords()
    {
        DateTimeOffset from = DateTimeOffset.Parse("2027-01-01T00:00:00Z");
        DateTimeOffset to = from.AddMinutes(1);
        long fromMs = from.ToUnixTimeMilliseconds();
        long toMs = to.ToUnixTimeMilliseconds();
        ProtoOADeal[] protocolDeals =
        [
            new() { DealId = 10, SymbolId = 8, ExecutionTimestamp = fromMs },
            new() { DealId = 11, SymbolId = 9, ExecutionTimestamp = fromMs },
            new() { DealId = 12, SymbolId = 8, ExecutionTimestamp = fromMs - 1 },
            new() { DealId = 13, SymbolId = 8, ExecutionTimestamp = toMs },
            new() { DealId = 14, ExecutionTimestamp = fromMs },
            new() { DealId = 15, SymbolId = 0, ExecutionTimestamp = fromMs },
            new() { DealId = 16, SymbolId = 8 },
            new() { DealId = 17, SymbolId = 8, ExecutionTimestamp = long.MaxValue },
            new() { DealId = 99, SymbolId = 8, ExecutionTimestamp = fromMs },
            new() { DealId = 99, SymbolId = 9, ExecutionTimestamp = toMs }
        ];

        CTraderDealHistorySnapshot history = CTraderDealHistoryMapper.MapHistory(
            protocolDeals, 1, 8, "XAUUSD", "EUR", from, to, from, to, false, "Gold", apiMaximumRows: 10);

        Assert.Equal(10, history.ClassificationSummary.ApiResponseDealCount);
        Assert.Equal(1, history.IncludedDealCount);
        Assert.Equal(9, history.ClassificationSummary.ExcludedDealCount);
        Assert.Equal(history.ClassificationSummary.ApiResponseDealCount,
            history.IncludedDealCount + history.ClassificationSummary.ExcludedDealCount);
        Assert.Equal("Included", Assert.Single(history.Deals).ClassificationReason);
        Assert.Equal(2, history.MatchingDealCount);
        Assert.Equal("OtherSymbolId", Assert.Single(history.ExcludedDeals, deal => deal.DealId == 11).ClassificationReason);
        Assert.Equal("OutsideRequestedInterval", Assert.Single(history.ExcludedDeals, deal => deal.DealId == 12).ClassificationReason);
        Assert.Equal("BeforeIntervalStart", Assert.Single(history.ExcludedDeals, deal => deal.DealId == 12).ClassificationDetail);
        Assert.Equal("AtOrAfterExclusiveIntervalEnd", Assert.Single(history.ExcludedDeals, deal => deal.DealId == 13).ClassificationDetail);
        Assert.Equal("MissingSymbolId", Assert.Single(history.ExcludedDeals, deal => deal.DealId == 14).ClassificationReason);
        Assert.Equal("InvalidSymbolId", Assert.Single(history.ExcludedDeals, deal => deal.DealId == 15).ClassificationReason);
        Assert.Equal("MissingExecutionTimestamp", Assert.Single(history.ExcludedDeals, deal => deal.DealId == 16).ClassificationReason);
        Assert.Equal("InvalidExecutionTimestamp", Assert.Single(history.ExcludedDeals, deal => deal.DealId == 17).ClassificationReason);
        CTraderDealSnapshot[] duplicateRecords = history.ExcludedDeals.Where(deal => deal.DealId == 99).ToArray();
        Assert.Equal(2, duplicateRecords.Length);
        Assert.All(duplicateRecords, deal => Assert.Equal("DuplicateDealId", deal.ClassificationReason));
        Assert.Contains("OtherSymbolId", duplicateRecords[1].AdditionalExclusionReasons);
        Assert.Contains("OutsideRequestedInterval", duplicateRecords[1].AdditionalExclusionReasons);
        Assert.Equal("AtOrAfterExclusiveIntervalEnd", duplicateRecords[1].ClassificationDetail);
        Assert.Equal(1, history.ClassificationSummary.DuplicateDealIdValueCount);
        Assert.Equal(2, history.ClassificationSummary.DuplicateDealRecordCount);
        Assert.Equal(1, history.ClassificationSummary.DuplicateDealIdCount);
        Assert.Equal(9, history.ClassificationSummary.UniqueDealIdCount);
        Assert.Equal(1, history.ClassificationSummary.MissingSymbolIdCount);
        Assert.Equal(1, history.ClassificationSummary.InvalidSymbolIdCount);
        Assert.Equal(1, history.ClassificationSummary.MissingExecutionTimestampCount);
        Assert.Equal(1, history.ClassificationSummary.InvalidExecutionTimestampCount);
        Assert.Equal(history.ClassificationSummary.ExcludedDealCount,
            history.ClassificationSummary.ExcludedDealCountByPrimaryReason.Values.Sum());
        Assert.True(history.ClassificationSummary.ApiResponseReachedMaximumRows);
        Assert.False(history.ClassificationSummary.ApiResponseMayBeTruncated);
    }

    [Fact]
    public void MapHistory_WarnsWhenApiRecordsContainNoMatchingSymbolAndInterval()
    {
        DateTimeOffset from = DateTimeOffset.Parse("2027-01-01T00:00:00Z");
        CTraderDealHistorySnapshot history = CTraderDealHistoryMapper.MapHistory(
        [
            new ProtoOADeal
            {
                DealId = 1,
                OrderId = 2,
                PositionId = 3,
                SymbolId = 9,
                ExecutionTimestamp = from.ToUnixTimeMilliseconds()
            }
        ], 1, 8, "XBRUSD", "EUR", from, from.AddMinutes(1), from, from, false, "Brent Crude");

        Assert.Equal("NoMatchingInstrumentDeals", history.Status);
        Assert.Equal(0, history.MatchingDealCount);
        Assert.Equal("OtherSymbolId", Assert.Single(history.ExcludedDeals).ClassificationReason);
        Assert.Contains("žádný nemá", history.Error);
    }

    [Fact]
    public void MapHistory_RetainsAnUnclassifiableResponseEntryInExcludedResults()
    {
        DateTimeOffset from = DateTimeOffset.Parse("2027-01-01T00:00:00Z");

        CTraderDealHistorySnapshot history = CTraderDealHistoryMapper.MapHistory(
            [null!], 1, 8, "XAUUSD", "EUR", from, from.AddMinutes(1), from, from, false);

        Assert.Equal(1, history.ApiResponseDealCount);
        Assert.Equal(0, history.IncludedDealCount);
        Assert.Equal(1, history.ClassificationSummary.ExcludedDealCount);
        CTraderDealSnapshot excluded = Assert.Single(history.ExcludedDeals);
        Assert.Equal("Unclassified", excluded.ClassificationReason);
        Assert.Contains("NullApiDealRecord", excluded.DataQualityIssues);
        Assert.Equal(1, history.ClassificationSummary.UnclassifiedDealCount);
        Assert.Equal(history.ApiResponseDealCount,
            history.IncludedDealCount + history.ClassificationSummary.ExcludedDealCount);
    }

    [Fact]
    public void MapHistory_PreservesRawFinancialValuesWhenDecimalMappingIsUnavailable()
    {
        DateTimeOffset from = DateTimeOffset.Parse("2027-01-01T00:00:00Z");
        ProtoOADeal deal = new()
        {
            DealId = 1,
            SymbolId = 8,
            ExecutionTimestamp = from.ToUnixTimeMilliseconds(),
            ExecutionPrice = double.NaN,
            BaseToUsdConversionRate = double.PositiveInfinity,
            Commission = 100,
            MoneyDigits = 29,
            ClosePositionDetail = new ProtoOAClosePositionDetail
            {
                EntryPrice = double.MaxValue,
                GrossProfit = 0,
                MoneyDigits = 29
            }
        };

        CTraderDealHistorySnapshot history = CTraderDealHistoryMapper.MapHistory(
            [deal], 1, 8, "XAUUSD", "EUR", from, from.AddMinutes(1), from, from, false);

        CTraderDealSnapshot mapped = Assert.Single(history.Deals);
        Assert.Equal("FinancialMappingIssuesDetected", history.Status);
        Assert.Equal(100L, mapped.CommissionRaw);
        Assert.Null(mapped.CommissionAccountCurrency);
        Assert.Equal(29u, mapped.CommissionMoneyDigits);
        Assert.Equal(double.NaN, mapped.ExecutionPriceRaw);
        Assert.Null(mapped.ExecutionPrice);
        Assert.Equal(double.PositiveInfinity, mapped.BaseToUsdConversionRateRaw);
        Assert.Null(mapped.BaseToUsdConversionRate);
        Assert.Equal(double.MaxValue, mapped.ClosePositionDetail?.EntryPriceRaw);
        Assert.Null(mapped.ClosePositionDetail?.EntryPrice);
        Assert.Equal(0L, mapped.ClosePositionDetail?.GrossProfitRaw);
        Assert.Null(mapped.ClosePositionDetail?.GrossProfitAccountCurrency);
        Assert.Contains("UnsupportedMoneyDigits", mapped.DataQualityIssues);
        Assert.Contains("InvalidExecutionPrice", mapped.DataQualityIssues);
        Assert.Contains("InvalidBaseToUsdConversionRate", mapped.DataQualityIssues);
        Assert.Contains("InvalidCloseEntryPrice", mapped.DataQualityIssues);
        Assert.Equal(4, history.ClassificationSummary.FinancialMappingIssueCount);
    }

    [Fact]
    public void GroupingByPositionAndOrder_SumsDealFeesSeparatelyFromSingleCloseDetailAndReportsVolumeEvidence()
    {
        CTraderDealSnapshot[] deals =
        [
            new()
            {
                DealId = 1, PositionId = 17, OrderId = 90, TradeSide = "Buy", FilledVolumeRawApiUnits = 1_000,
                CommissionRaw = -25, CommissionMoneyDigits = 2, CommissionAccountCurrency = -0.25m,
                ExecutionTimestampUtc = DateTimeOffset.Parse("2027-01-01T00:00:00Z")
            },
            new()
            {
                DealId = 2, PositionId = 17, OrderId = 91, TradeSide = "Sell", FilledVolumeRawApiUnits = 500,
                CommissionRaw = -25, CommissionMoneyDigits = 2, CommissionAccountCurrency = -0.25m,
                ExecutionTimestampUtc = DateTimeOffset.Parse("2027-01-01T00:01:00Z"),
                ClosePositionDetail = new CTraderClosePositionDetailSnapshot
                {
                    CommissionRaw = -50, MoneyDigits = 2, CommissionAccountCurrency = -0.5m,
                    ClosedVolumeRawApiUnits = 500
                }
            },
            new()
            {
                DealId = 3, PositionId = 17, OrderId = 90, TradeSide = "Buy", FilledVolumeRawApiUnits = 500,
                CommissionRaw = -25, CommissionMoneyDigits = 2, CommissionAccountCurrency = -0.25m,
                ExecutionTimestampUtc = DateTimeOffset.Parse("2027-01-01T00:00:30Z")
            }
        ];

        CTraderDealGroupDiagnostic position = Assert.Single(CTraderFinancialDiagnosticsMapper.GroupByPositionId(deals));
        CTraderDealGroupDiagnostic[] orders = CTraderFinancialDiagnosticsMapper.GroupByOrderId(deals).ToArray();

        Assert.Equal(3, position.DealCount);
        Assert.Equal(-0.75m, position.DealCommissionSumAccountCurrency);
        Assert.Equal(-0.5m, position.ClosePositionDetailCommissionSumAccountCurrency);
        Assert.Equal(-0.25m, position.DealMinusCloseDetailCommissionDifference);
        Assert.Equal("Compared; single close detail only; no fee is added or inferred", position.CommissionComparisonStatus);
        Assert.Equal(1_500, position.ObservedNonCloseFilledVolumeRawApiUnits);
        Assert.Equal(500, position.ObservedClosedVolumeRawApiUnits);
        Assert.Contains("partial closure is possible", position.ClosureAssessment);
        Assert.Equal(2, orders.Length);
        Assert.Equal("OrderId", orders[0].Grouping);
        Assert.Equal(90, orders[0].GroupId);
        Assert.Equal(2, orders[0].DealCount);
        Assert.Equal(-0.5m, orders[0].DealCommissionSumAccountCurrency);
    }

    [Fact]
    public void Grouping_DoesNotCompareMultipleCloseDetailsOrTurnMissingFeesIntoZero()
    {
        CTraderDealSnapshot[] deals =
        [
            new()
            {
                DealId = 1, PositionId = 2, OrderId = 3, CommissionAccountCurrency = 1m,
                FilledVolumeRawApiUnits = 100
            },
            new()
            {
                DealId = 2, PositionId = 2, OrderId = 4, CommissionAccountCurrency = null,
                ClosePositionDetail = new CTraderClosePositionDetailSnapshot { CommissionAccountCurrency = 0.5m, ClosedVolumeRawApiUnits = 50 }
            },
            new()
            {
                DealId = 3, PositionId = 2, OrderId = 5, CommissionAccountCurrency = 0m,
                ClosePositionDetail = new CTraderClosePositionDetailSnapshot { CommissionAccountCurrency = 0.5m, ClosedVolumeRawApiUnits = 50 }
            }
        ];

        CTraderDealGroupDiagnostic group = Assert.Single(CTraderFinancialDiagnosticsMapper.GroupByPositionId(deals));

        Assert.Null(group.DealCommissionSumAccountCurrency);
        Assert.Equal(2, group.DealCommissionAmountCount);
        Assert.Null(group.ClosePositionDetailCommissionSumAccountCurrency);
        Assert.Equal(new decimal?[] { 0.5m, 0.5m }, group.ClosePositionDetailCommissionAmountsAccountCurrency);
        Assert.Null(group.DealMinusCloseDetailCommissionDifference);
        Assert.Contains("multiple close details", group.CommissionComparisonStatus);
        Assert.Equal(100, group.ObservedNonCloseFilledVolumeRawApiUnits);
        Assert.Null(group.ObservedClosedVolumeRawApiUnits);
        Assert.Contains("multiple close details", group.ClosureAssessment);
    }

    [Fact]
    public void Grouping_DoesNotMergeDealsWithMissingPositionOrOrderIdentifiers()
    {
        CTraderDealSnapshot[] deals =
        [
            new() { DealId = 1, SymbolId = 4, CommissionAccountCurrency = 0m },
            new() { DealId = 2, SymbolId = 4, CommissionAccountCurrency = 0m }
        ];

        CTraderDealGroupDiagnostic[] positions = CTraderFinancialDiagnosticsMapper.GroupByPositionId(deals).ToArray();
        CTraderDealGroupDiagnostic[] orders = CTraderFinancialDiagnosticsMapper.GroupByOrderId(deals).ToArray();

        Assert.Equal(2, positions.Length);
        Assert.All(positions, group =>
        {
            Assert.Null(group.GroupId);
            Assert.Equal(1, group.DealCount);
            Assert.Null(group.DealCommissionSumAccountCurrency);
            Assert.Contains("identifier is missing", group.ClosureAssessment);
        });
        Assert.Equal(2, orders.Length);
        Assert.All(orders, group => Assert.Null(group.GroupId));
    }

    [Fact]
    public async Task WaitForResponseAsync_ObservesCancellation()
    {
        var response = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CTraderDealHistoryRequestUtilities.WaitForResponseAsync(response.Task, TimeSpan.FromSeconds(5), cancellation.Token));
    }

    [Fact]
    public async Task WaitForResponseAsync_CancelsAnOutstandingRead()
    {
        var response = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        Task<int> waiting = CTraderDealHistoryRequestUtilities.WaitForResponseAsync(
            response.Task, TimeSpan.FromSeconds(5), cancellation.Token);

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
    }

    [Fact]
    public async Task WaitForResponseOrApiErrorAsync_ReportsProtocolErrorAndCancelsPendingResponse()
    {
        var response = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var apiError = new ProtoOAErrorRes
        {
            CtidTraderAccountId = 12,
            ErrorCode = "TRADING_BAD_VOLUME",
            Description = "Invalid volume"
        };
        using var requestCancellation = new CancellationTokenSource();

        CTraderApiResponseException exception = await Assert.ThrowsAsync<CTraderApiResponseException>(() =>
            CTraderDealHistoryRequestUtilities.WaitForResponseOrApiErrorAsync(
                response.Task, Task.FromResult(apiError), TimeSpan.FromSeconds(5), requestCancellation));

        Assert.Equal(12, exception.AccountId);
        Assert.Equal("TRADING_BAD_VOLUME", exception.ErrorCode);
        Assert.Equal("Invalid volume", exception.ApiDescription);
        Assert.True(requestCancellation.IsCancellationRequested);
        Assert.Contains("request correlation ID", exception.Message);
    }

    [Fact]
    public async Task WaitForResponseOrApiErrorAsync_ReportsTimeoutSeparately()
    {
        var response = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var apiError = new TaskCompletionSource<ProtoOAErrorRes>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var requestCancellation = new CancellationTokenSource();

        await Assert.ThrowsAsync<TimeoutException>(() =>
            CTraderDealHistoryRequestUtilities.WaitForResponseOrApiErrorAsync(
                response.Task, apiError.Task, TimeSpan.FromMilliseconds(10), requestCancellation));

        Assert.True(requestCancellation.IsCancellationRequested);
    }

    [Fact]
    public void Exporter_WritesLinkedJsonAndCsvIncludingCompletionAndIntervalStatus()
    {
        string root = Path.Combine(Path.GetTempPath(), "GalileoFinancialDiagnostics-" + Guid.NewGuid().ToString("N"));
        string directory = Path.Combine(root, "XAUUSD");
        try
        {
            DateTimeOffset from = DateTimeOffset.Parse("2027-01-01T00:00:00Z");
            DateTimeOffset to = from.AddDays(1);
            CTraderDealHistorySnapshot history = new()
            {
                Status = "ApiResponseIncomplete",
                AccountId = 12,
                SymbolId = 4,
                InstrumentCode = "XAUUSD",
                AccountCurrency = "EUR",
                RequestedFromUtc = from,
                RequestedToUtcExclusive = to,
                StartedAtUtc = from,
                CompletedAtUtc = to,
                HasMore = true,
                Error = "More records available",
                Deals = []
            };
            CTraderFinancialDiagnosticsRunSnapshot run = CTraderFinancialDiagnosticsMapper.CreateRun(
                Guid.NewGuid(), 12, 4, "XAUUSD", from, to, from, to, "CompletedWithWarnings", history.Error,
                new CTraderInstrumentFinancialMetadataSnapshot
                {
                    AccountId = 12, SymbolId = 4, InstrumentCode = "XAUUSD", InstrumentName = "Gold",
                    CapturedAtUtc = from, AccountCurrency = "EUR"
                }, history);

            new CTraderFinancialDiagnosticsExporter(root).Write(directory, run);

            string json = File.ReadAllText(Path.Combine(directory, "financial-diagnostics.json"));
            using JsonDocument document = JsonDocument.Parse(json);
            Assert.Equal(run.RunId, document.RootElement.GetProperty("runId").GetGuid());
            Assert.Equal("CompletedWithWarnings", document.RootElement.GetProperty("status").GetString());
            Assert.Equal("ApiResponseIncomplete", document.RootElement.GetProperty("dealHistory").GetProperty("status").GetString());
            Assert.True(File.Exists(Path.Combine(directory, "instrument-metadata.json")));
            Assert.True(File.Exists(Path.Combine(directory, "deals.csv")));
            string runStatusCsv = File.ReadAllText(Path.Combine(directory, "diagnostic-run-status.csv"));
            Assert.Contains("CompletedWithWarnings", runStatusCsv);
            Assert.Contains("ApiResponseIncomplete", runStatusCsv);
            Assert.Contains("ToUtcExclusive", File.ReadAllText(Path.Combine(directory, "instrument-metadata.csv")));
            string dealStatusCsv = File.ReadAllText(Path.Combine(directory, "deal-export-status.csv"));
            Assert.Contains("ApiResponseIncomplete", dealStatusCsv);
            Assert.Contains("More records available", dealStatusCsv);
            Assert.Contains("DealHistoryError", File.ReadAllText(Path.Combine(directory, "positions.csv")));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Exporter_PreservesNullIdentifiersAndZeroAmountsInJsonAndCsv()
    {
        string root = Path.Combine(Path.GetTempPath(), "GalileoFinancialDiagnostics-" + Guid.NewGuid().ToString("N"));
        DateTimeOffset now = DateTimeOffset.Parse("2027-01-01T00:00:00Z");
        var history = new CTraderDealHistorySnapshot
        {
            Status = "MissingDealIdentifiersDetected",
            AccountId = 12,
            SymbolId = 4,
            InstrumentCode = "XAUUSD",
            AccountCurrency = "EUR",
            RequestedFromUtc = now,
            RequestedToUtcExclusive = now.AddDays(1),
            StartedAtUtc = now,
            CompletedAtUtc = now.AddMinutes(1),
            ApiResponseDealCount = 1,
            IncludedDealCount = 1,
            MatchingDealCount = 1,
            MissingDealIdCount = 1,
            ClassificationSummary = new CTraderDealClassificationSummary
            {
                ApiResponseDealCount = 1,
                IncludedDealCount = 1,
                MissingDealIdCount = 1
            },
            Deals = [new CTraderDealSnapshot
            {
                SymbolId = 4,
                ClassificationReason = "Included",
                DataQualityIssues = ["MissingDealId", "MissingOrderId", "MissingPositionId"],
                ExecutionTimestampUtc = now,
                CommissionRaw = 0,
                CommissionMoneyDigits = 2,
                CommissionAccountCurrency = 0m
            }]
        };
        var metadata = new CTraderInstrumentFinancialMetadataSnapshot
        {
            AccountId = 12,
            SymbolId = 4,
            InstrumentCode = "XAUUSD",
            InstrumentName = "Gold",
            CapturedAtUtc = now,
            AccountCurrency = "EUR",
            CommissionBaseRaw = 150_000_000,
            CommissionBaseAvailability = "raw base amount"
        };
        CTraderFinancialDiagnosticsRunSnapshot run = CTraderFinancialDiagnosticsMapper.CreateRun(
            Guid.NewGuid(), 12, 4, "XAUUSD", now, now.AddMinutes(1), now, now.AddDays(1),
            "CompletedWithWarnings", history.Error, metadata, history);

        try
        {
            new CTraderFinancialDiagnosticsExporter(root).Write(root, run);

            using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "deal-history.json")));
            JsonElement deal = document.RootElement.GetProperty("deals")[0];
            Assert.Equal(JsonValueKind.Null, deal.GetProperty("dealId").ValueKind);
            Assert.Equal(JsonValueKind.Null, deal.GetProperty("orderId").ValueKind);
            Assert.Equal(JsonValueKind.Null, deal.GetProperty("positionId").ValueKind);
            Assert.Equal(0, deal.GetProperty("commissionRaw").GetInt64());
            Assert.Equal(0, deal.GetProperty("commissionAccountCurrency").GetDecimal());
            using JsonDocument diagnosticsDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "financial-diagnostics.json")));
            Assert.Equal(150_000_000, diagnosticsDocument.RootElement.GetProperty("instrumentMetadata").GetProperty("commissionBaseRaw").GetInt64());
            Assert.Equal(1, diagnosticsDocument.RootElement.GetProperty("dealHistory").GetProperty("missingDealIdCount").GetInt32());
            Assert.Equal(JsonValueKind.Null, diagnosticsDocument.RootElement.GetProperty("positionGroups")[0].GetProperty("groupId").ValueKind);

            string[] metadataRows = File.ReadAllLines(Path.Combine(root, "instrument-metadata.csv"));
            string[] metadataHeader = ParseCsvRow(metadataRows[0]);
            string[] metadataValues = ParseCsvRow(metadataRows[1]);
            Assert.True(metadataHeader.Length == metadataValues.Length,
                $"Metadata CSV column mismatch: header={metadataHeader.Length} [{string.Join("|", metadataHeader)}], values={metadataValues.Length} [{string.Join("|", metadataValues)}]");
            int commissionBaseIndex = Array.IndexOf(metadataHeader, "CommissionBaseRaw");
            Assert.True(commissionBaseIndex >= 0);
            Assert.Equal("150000000", metadataValues[commissionBaseIndex]);

            string[] dealRows = File.ReadAllLines(Path.Combine(root, "deals.csv"));
            string[] dealHeader = ParseCsvRow(dealRows[0]);
            string[] dealValues = ParseCsvRow(dealRows[1]);
            Assert.Equal(dealHeader.Length, dealValues.Length);
            Assert.Equal("", dealValues[Array.IndexOf(dealHeader, "DealId")]);
            Assert.Equal("", dealValues[Array.IndexOf(dealHeader, "OrderId")]);
            Assert.Equal("", dealValues[Array.IndexOf(dealHeader, "PositionId")]);
            Assert.Equal("0", dealValues[Array.IndexOf(dealHeader, "CommissionRaw")]);
            Assert.Equal("0", dealValues[Array.IndexOf(dealHeader, "CommissionAccountCurrency")]);

            foreach (string statusFile in new[] { "deal-export-status.csv", "diagnostic-run-status.csv" })
            {
                string[] statusRows = File.ReadAllLines(Path.Combine(root, statusFile));
                Assert.Equal(ParseCsvRow(statusRows[0]).Length, ParseCsvRow(statusRows[1]).Length);
            }
            foreach (string groupsFile in new[] { "positions.csv", "orders.csv" })
            {
                string[] groupRows = File.ReadAllLines(Path.Combine(root, groupsFile));
                Assert.Equal(2, groupRows.Length);
                Assert.Equal(ParseCsvRow(groupRows[0]).Length, ParseCsvRow(groupRows[1]).Length);
            }
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Exporter_WritesExcludedDealsWithContextReasonsAndRawFieldsInJsonAndCsv()
    {
        string root = Path.Combine(Path.GetTempPath(), "GalileoExcludedDeals-" + Guid.NewGuid().ToString("N"));
        DateTimeOffset from = DateTimeOffset.Parse("2027-01-01T00:00:00Z");
        DateTimeOffset to = from.AddDays(1);
        var symbolIdentities = new Dictionary<long, CTraderDealSymbolIdentity>
        {
            [8] = new() { SymbolId = 8, SymbolCode = "XAUUSD", SymbolName = "Gold" },
            [9] = new() { SymbolId = 9, SymbolCode = "JAPAN225", SymbolName = "Japan Index" }
        };
        CTraderDealHistorySnapshot history = CTraderDealHistoryMapper.MapHistory(
        [
            new ProtoOADeal
            {
                DealId = 1,
                OrderId = 11,
                PositionId = 21,
                SymbolId = 8,
                ExecutionTimestamp = from.ToUnixTimeMilliseconds(),
                Commission = 0,
                MoneyDigits = 2
            },
            new ProtoOADeal
            {
                DealId = 2,
                OrderId = 12,
                PositionId = 22,
                SymbolId = 9,
                ExecutionTimestamp = from.ToUnixTimeMilliseconds(),
                Volume = 100,
                FilledVolume = 100,
                ExecutionPrice = 1.25,
                TradeSide = ProtoOATradeSide.Sell,
                DealStatus = ProtoOADealStatus.Filled,
                MarginRate = 0.8,
                UtcLastUpdateTimestamp = from.AddMinutes(1).ToUnixTimeMilliseconds(),
                Commission = 0,
                MoneyDigits = 2,
                ClosePositionDetail = new ProtoOAClosePositionDetail
                {
                    GrossProfit = 0,
                    Swap = 0,
                    Commission = 0,
                    PnlConversionFee = 0,
                    Balance = 0,
                    BalanceVersion = 31,
                    MoneyDigits = 2,
                    QuoteToDepositConversionRate = 1.1
                }
            }
        ], 12, 8, "XAUUSD", "EUR", from, to, from, to, false, "Gold", symbolIdentities);
        CTraderFinancialDiagnosticsRunSnapshot run = CTraderFinancialDiagnosticsMapper.CreateRun(
            Guid.NewGuid(), 12, 8, "XAUUSD", from, to, from, to, "Loaded", null, null, history);

        try
        {
            new CTraderFinancialDiagnosticsExporter(root).Write(root, run);

            using JsonDocument excludedJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "excluded-deals.json")));
            JsonElement excludedRoot = excludedJson.RootElement;
            Assert.Equal("Gold", excludedRoot.GetProperty("requestedInstrumentName").GetString());
            Assert.Contains("DuplicateDealId > MissingSymbolId", excludedRoot.GetProperty("primaryReasonPrecedence").GetString());
            Assert.Equal(8, excludedRoot.GetProperty("requestedSymbolId").GetInt64());
            Assert.Equal(1, excludedRoot.GetProperty("excludedDealCount").GetInt32());
            JsonElement excludedDeal = excludedRoot.GetProperty("deals")[0];
            Assert.Equal("OtherSymbolId", excludedDeal.GetProperty("classificationReason").GetString());
            Assert.Equal("JAPAN225", excludedDeal.GetProperty("symbolCode").GetString());
            Assert.Equal("Japan Index", excludedDeal.GetProperty("symbolName").GetString());
            Assert.Equal(0L, excludedDeal.GetProperty("commissionRaw").GetInt64());
            Assert.Equal(2u, excludedDeal.GetProperty("commissionMoneyDigits").GetUInt32());
            Assert.Equal(0L, excludedDeal.GetProperty("closePositionDetail").GetProperty("grossProfitRaw").GetInt64());
            Assert.Equal(31L, excludedDeal.GetProperty("closePositionDetail").GetProperty("balanceVersionRaw").GetInt64());
            Assert.Equal(JsonValueKind.Null, excludedDeal.GetProperty("createTimestampRawMilliseconds").ValueKind);

            using JsonDocument financialJson = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "financial-diagnostics.json")));
            Assert.Equal("Gold", financialJson.RootElement.GetProperty("instrumentName").GetString());
            JsonElement summary = financialJson.RootElement.GetProperty("dealHistory").GetProperty("classificationSummary");
            Assert.Equal(2, summary.GetProperty("apiResponseDealCount").GetInt32());
            Assert.Equal(1, summary.GetProperty("includedDealCount").GetInt32());
            Assert.Equal(1, summary.GetProperty("excludedDealCount").GetInt32());
            Assert.Equal(1, financialJson.RootElement.GetProperty("dealHistory").GetProperty("excludedDeals").GetArrayLength());

            string[] csvLines = File.ReadAllLines(Path.Combine(root, "excluded-deals.csv"));
            string[] csvHeader = ParseCsvRow(csvLines[0]);
            string[] csvValues = ParseCsvRow(csvLines[1]);
            Assert.Equal(csvHeader.Length, csvValues.Length);
            Assert.Equal("Gold", csvValues[Array.IndexOf(csvHeader, "RequestedInstrumentName")]);
            Assert.Equal("8", csvValues[Array.IndexOf(csvHeader, "RequestedSymbolId")]);
            Assert.Equal("OtherSymbolId", csvValues[Array.IndexOf(csvHeader, "ClassificationReason")]);
            Assert.Equal("JAPAN225", csvValues[Array.IndexOf(csvHeader, "SymbolCode")]);
            Assert.Equal("0", csvValues[Array.IndexOf(csvHeader, "CommissionRaw")]);
            Assert.Equal("0", csvValues[Array.IndexOf(csvHeader, "CloseGrossProfitRaw")]);
            Assert.Equal("", csvValues[Array.IndexOf(csvHeader, "CreateTimestampRawMilliseconds")]);
            Assert.True(File.Exists(Path.Combine(root, "excluded-deals.json")));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    private static string[] ParseCsvRow(string row)
    {
        var values = new List<string>();
        var value = new System.Text.StringBuilder();
        bool quoted = false;
        for (int index = 0; index < row.Length; index++)
        {
            char current = row[index];
            if (quoted && current == '"' && index + 1 < row.Length && row[index + 1] == '"')
            {
                value.Append('"');
                index++;
            }
            else if (current == '"')
                quoted = !quoted;
            else if (current == ',' && !quoted)
            {
                values.Add(value.ToString());
                value.Clear();
            }
            else
                value.Append(current);
        }
        values.Add(value.ToString());
        return values.ToArray();
    }
}
