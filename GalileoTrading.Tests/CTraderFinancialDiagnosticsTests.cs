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
        Assert.Equal(1, incomplete.DuplicateDealIdCount);
        Assert.Equal(1, incomplete.ExcludedOtherSymbolOrOutOfRangeCount);
        Assert.True(incomplete.HasMore);
        Assert.Equal(from, incomplete.RequestedFromUtc);
        Assert.Equal(to, incomplete.RequestedToUtcExclusive);
        Assert.Contains("offset", incomplete.Error);
        Assert.All(incomplete.Deals, deal => Assert.True(deal.ExecutionTimestampUtc >= from && deal.ExecutionTimestampUtc < to));

        CTraderDealHistorySnapshot duplicate = CTraderDealHistoryMapper.MapHistory(
            protocolDeals.Take(2).Append(protocolDeals[3]), 1, 8, "XAUUSD", "EUR", from, to, from, to, false);
        Assert.Equal("DuplicateDealIdsDetected", duplicate.Status);
        Assert.Equal(1, duplicate.DuplicateDealIdCount);
        Assert.NotNull(duplicate.Error);

        CTraderDealHistorySnapshot unverifiable = CTraderDealHistoryMapper.MapHistory(
            [], 1, 8, "XAUUSD", "EUR", from, to, from, to, null);
        Assert.Equal("ApiResponseUnverifiable", unverifiable.Status);
        Assert.Null(unverifiable.HasMore);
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
}
