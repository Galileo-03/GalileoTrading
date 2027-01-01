using System.Globalization;
using System.Reflection;
using GalileoTrading.Models;
using OpenAPI.Net;

namespace GalileoTrading.Services;

public static class CTraderFinancialDiagnosticsMapper
{
    public static CTraderInstrumentFinancialMetadataSnapshot MapInstrumentMetadata(
        long accountId,
        string accountCurrency,
        string instrumentCode,
        string instrumentName,
        ProtoOASymbol symbol,
        long? baseAssetId,
        long? quoteAssetId,
        ProtoOAAsset? baseAsset,
        ProtoOAAsset? quoteAsset,
        DateTimeOffset capturedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        ArgumentException.ThrowIfNullOrWhiteSpace(instrumentCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(instrumentName);
        if (capturedAtUtc.Offset != TimeSpan.Zero)
            capturedAtUtc = capturedAtUtc.ToUniversalTime();

        InstrumentFinancialMetadata financial = CTraderFinancialMetadataMapper.MapSymbol(symbol, capturedAtUtc.UtcDateTime);
        string decodeRule = symbol.HasCommissionType ? GetCommissionDecodeRule((int)symbol.CommissionType) : "Not decoded: commission type is missing.";
        decimal? pnlFraction = symbol.HasPnlConversionFeeRate
            ? CTraderFinancialMetadataMapper.DecodePnlConversionFeeFraction(symbol.PnlConversionFeeRate)
            : null;

        return new CTraderInstrumentFinancialMetadataSnapshot
        {
            AccountId = accountId,
            SymbolId = symbol.SymbolId,
            InstrumentCode = instrumentCode,
            InstrumentName = instrumentName,
            CapturedAtUtc = capturedAtUtc,
            AccountCurrency = accountCurrency,
            BaseAsset = MapAsset(baseAssetId, baseAsset),
            QuoteAsset = MapAsset(quoteAssetId, quoteAsset),
            LotSizeRawProtocol = symbol.HasLotSize ? symbol.LotSize : null,
            LotSizeRawUnits = symbol.HasLotSize ? symbol.LotSize / 100m : null,
            LotSizeApiUnitsDerived = symbol.HasLotSize
                ? TradeEconomicsCalculator.GetApiUnitsPerLot(symbol.LotSize)
                : null,
            LotSizeDecodeRule = "ProtoOASymbol.LotSize is cTrader hundredth-volume units; LotSizeRawUnits = raw / 100 contract units per lot; LotSizeApiUnitsDerived is raw API volume units per lot (same protocol scale).",
            CommissionBaseRaw = ReadOptionalLong(symbol, "Commission"),
            CommissionBaseAvailability = symbol.GetType().GetProperty("Commission", BindingFlags.Instance | BindingFlags.Public) is null
                ? "Not exposed by generated ProtoOASymbol."
                : "Obsolete ProtoOASymbol.commission field retained as raw base amount; total depends on commissionType; no decode applied.",
            MeasurementUnitsRaw = financial.MeasurementUnits,
            MeasurementUnitsDecoded = financial.MeasurementUnits,
            MeasurementUnitsDecodeSource = financial.MeasurementUnitsSource,
            MinVolumeRawProtocol = symbol.HasMinVolume ? symbol.MinVolume : null,
            MinVolumeApiUnits = symbol.HasMinVolume ? symbol.MinVolume / 100m : null,
            MaxVolumeRawProtocol = symbol.HasMaxVolume ? symbol.MaxVolume : null,
            MaxVolumeApiUnits = symbol.HasMaxVolume ? symbol.MaxVolume / 100m : null,
            StepVolumeRawProtocol = symbol.HasStepVolume ? symbol.StepVolume : null,
            StepVolumeApiUnits = symbol.HasStepVolume ? symbol.StepVolume / 100m : null,
            CommissionTypeRaw = financial.CommissionTypeValue,
            CommissionType = financial.CommissionType,
            PreciseTradingCommissionRateRaw = financial.PreciseTradingCommissionRateRaw,
            PreciseTradingCommissionRateDecoded = financial.TradingCommissionRate,
            TradingCommissionRateUnit = financial.TradingCommissionRateUnit,
            TradingCommissionRateLegacyRaw = ReadOptionalNumeric(symbol, "TradingCommissionRate"),
            TradingCommissionRateLegacyAvailability = DescribeOptionalMember(symbol, "TradingCommissionRate"),
            TradingCommissionRateDecodeRule = decodeRule,
            MinCommissionTypeRaw = financial.MinCommissionTypeValue,
            MinCommissionType = financial.MinCommissionType,
            MinCommissionAssetRaw = financial.MinCommissionAsset,
            MinCommissionAssetCurrency = financial.MinCommissionAsset,
            PreciseMinCommissionRaw = financial.PreciseMinCommissionRaw,
            PreciseMinCommissionDecoded = financial.PreciseMinCommissionAmount,
            PreciseMinCommissionUnit = financial.MinCommissionAsset is null
                ? "Raw precision 1e-8; commission asset not identified."
                : $"{financial.MinCommissionAsset}; raw precision 1e-8.",
            MinCommissionLegacyRaw = ReadOptionalNumeric(symbol, "MinCommission"),
            MinCommissionLegacyAvailability = DescribeOptionalMember(symbol, "MinCommission"),
            PnlConversionFeeRateRaw = financial.PnlConversionFeeRateRaw,
            PnlConversionFeeRateFraction = pnlFraction,
            PnlConversionFeeRatePercent = pnlFraction * 100m,
            PnlConversionFeeDecodeRule = symbol.HasPnlConversionFeeRate
                ? "ProtoOASymbol.PnlConversionFeeRate / 10,000 = fraction; fraction x 100 = percent."
                : "Not supplied by ProtoOASymbol.",
            OtherInstrumentMetadata = financial
        };
    }

    public static CTraderFinancialDiagnosticsRunSnapshot CreateRun(
        Guid runId,
        long accountId,
        long symbolId,
        string instrumentCode,
        DateTimeOffset startedAtUtc,
        DateTimeOffset? completedAtUtc,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtcExclusive,
        string status,
        string? error,
        CTraderInstrumentFinancialMetadataSnapshot? metadata,
        CTraderDealHistorySnapshot? dealHistory,
        string? instrumentName = null,
        FinancialConditionSnapshotPersistenceStatus? financialConditionSnapshotPersistence = null)
    {
        CTraderDealSnapshot[] deals = dealHistory?.Deals.ToArray() ?? [];
        return new CTraderFinancialDiagnosticsRunSnapshot
        {
            RunId = runId,
            AccountId = accountId,
            SymbolId = symbolId,
            InstrumentCode = instrumentCode,
            InstrumentName = string.IsNullOrWhiteSpace(instrumentName)
                ? metadata?.InstrumentName ?? dealHistory?.InstrumentName
                : instrumentName,
            StartedAtUtc = startedAtUtc.ToUniversalTime(),
            CompletedAtUtc = completedAtUtc?.ToUniversalTime(),
            FromUtc = fromUtc.ToUniversalTime(),
            ToUtcExclusive = toUtcExclusive.ToUniversalTime(),
            Status = status,
            Error = error,
            InstrumentMetadata = metadata,
            FinancialConditionSnapshotPersistence = financialConditionSnapshotPersistence,
            DealHistory = dealHistory,
            PositionGroups = Group(deals.Where(deal => deal.SymbolId == symbolId && deal.ExecutionTimestampUtc.HasValue).ToArray(), deal => deal.PositionId, "PositionId"),
            OrderGroups = Group(deals.Where(deal => deal.SymbolId == symbolId && deal.ExecutionTimestampUtc.HasValue).ToArray(), deal => deal.OrderId, "OrderId")
        };
    }

    public static IReadOnlyList<CTraderDealGroupDiagnostic> GroupByPositionId(IReadOnlyList<CTraderDealSnapshot> deals) =>
        Group(deals, deal => deal.PositionId, "PositionId");

    public static IReadOnlyList<CTraderDealGroupDiagnostic> GroupByOrderId(IReadOnlyList<CTraderDealSnapshot> deals) =>
        Group(deals, deal => deal.OrderId, "OrderId");

    private static IReadOnlyList<CTraderDealGroupDiagnostic> Group(
        IReadOnlyList<CTraderDealSnapshot> deals,
        Func<CTraderDealSnapshot, long?> keySelector,
        string grouping)
    {
        ArgumentNullException.ThrowIfNull(deals);
        return deals.GroupBy(keySelector)
            .SelectMany(group => group.Key.HasValue
                ? new[] { CreateGroup(group.Key, grouping, group.ToArray()) }
                : group.OrderBy(deal => deal.ExecutionTimestampUtc).ThenBy(deal => deal.DealId)
                    .Select(deal => CreateGroup(null, grouping, [deal])))
            .OrderBy(group => group.GroupId.HasValue ? 0 : 1)
            .ThenBy(group => group.GroupId)
            .ThenBy(group => group.Deals[0].ExecutionTimestampUtc)
            .ThenBy(group => group.Deals[0].DealId)
            .ToArray();
    }

    private static CTraderDealGroupDiagnostic CreateGroup(long? groupId, string grouping, CTraderDealSnapshot[] deals)
    {
        CTraderDealSnapshot[] ordered = deals
            .OrderBy(deal => deal.ExecutionTimestampUtc)
            .ThenBy(deal => deal.DealId)
            .ToArray();
        CTraderDealSnapshot[] closeDeals = ordered.Where(deal => deal.ClosePositionDetail is not null).ToArray();
        bool allDealCommissionsAvailable = ordered.All(deal => deal.CommissionAccountCurrency.HasValue);
        bool allCloseCommissionsAvailable = closeDeals.Length > 0 && closeDeals.All(deal => deal.ClosePositionDetail!.CommissionAccountCurrency.HasValue);
        decimal? dealCommissionSum = groupId.HasValue && allDealCommissionsAvailable
            ? ordered.Sum(deal => deal.CommissionAccountCurrency!.Value)
            : null;
        decimal? closeCommissionSum = groupId.HasValue && closeDeals.Length == 1 && allCloseCommissionsAvailable
            ? closeDeals.Sum(deal => deal.ClosePositionDetail!.CommissionAccountCurrency!.Value)
            : null;
        decimal? commissionDifference = groupId.HasValue && closeDeals.Length == 1 && allDealCommissionsAvailable && allCloseCommissionsAvailable
            ? dealCommissionSum - closeCommissionSum
            : null;
        string commissionComparisonStatus = !groupId.HasValue
            ? "NotCompared; grouping identifier is missing"
            : closeDeals.Length == 0
            ? "NoClosePositionDetailToCompare"
            : closeDeals.Length > 1
                ? "NotCompared; multiple close details may be cumulative and their semantics are not established"
            : !allDealCommissionsAvailable || !allCloseCommissionsAvailable
                ? "IncompleteMoneyValues"
                : "Compared; single close detail only; no fee is added or inferred";

        CTraderDealSnapshot[] nonCloseDeals = ordered.Where(deal => deal.ClosePositionDetail is null).ToArray();
        bool openFillsAvailable = nonCloseDeals.Length > 0 && nonCloseDeals.All(deal => deal.FilledVolumeRawApiUnits.HasValue);
        bool closedVolumesAvailable = closeDeals.Length == 1 && closeDeals[0].ClosePositionDetail!.ClosedVolumeRawApiUnits.HasValue;
        long? observedNonCloseVolume = groupId.HasValue && openFillsAvailable
            ? nonCloseDeals.Sum(deal => deal.FilledVolumeRawApiUnits!.Value)
            : null;
        long? observedClosedVolume = groupId.HasValue && closedVolumesAvailable
            ? closeDeals[0].ClosePositionDetail!.ClosedVolumeRawApiUnits
            : null;
        string closureAssessment = !groupId.HasValue
            ? "Unverified; grouping identifier is missing and this deal was not aggregated with other unidentified deals."
            : closeDeals.Length > 1
            ? "Unverified; multiple close details are present and their closed-volume aggregation semantics are not established."
            : !openFillsAvailable || !closedVolumesAvailable
            ? "Unverified; non-close fills or the closed volume are missing from the requested export."
            : observedClosedVolume < observedNonCloseVolume
                ? "Observed close volume is below observed non-close fill volume; partial closure is possible, final position state is unverified."
                : observedClosedVolume == observedNonCloseVolume
                    ? "Observed close volume matches observed non-close fill volume; final position state is unverified."
                    : "Observed close volume exceeds observed non-close fill volume; history scope or protocol values need review.";

        return new CTraderDealGroupDiagnostic
        {
            Grouping = grouping,
            GroupId = groupId,
            DealCount = ordered.Length,
            DistinctPositionIds = ordered.Select(deal => deal.PositionId).Distinct().Order().ToArray(),
            DistinctOrderIds = ordered.Select(deal => deal.OrderId).Distinct().Order().ToArray(),
            Deals = ordered.Select(deal => new CTraderDealGroupItemSnapshot
            {
                DealId = deal.DealId,
                OrderId = deal.OrderId,
                PositionId = deal.PositionId,
                ExecutionTimestampUtc = deal.ExecutionTimestampUtc,
                VolumeRawApiUnits = deal.VolumeRawApiUnits,
                VolumeApiUnits = deal.VolumeApiUnits,
                FilledVolumeRawApiUnits = deal.FilledVolumeRawApiUnits,
                FilledVolumeApiUnits = deal.FilledVolumeApiUnits,
                ExecutionPrice = deal.ExecutionPrice,
                TradeSide = deal.TradeSide,
                DealStatus = deal.DealStatus,
                CommissionRaw = deal.CommissionRaw,
                CommissionMoneyDigits = deal.CommissionMoneyDigits,
                CommissionAccountCurrency = deal.CommissionAccountCurrency,
                CloseCommissionRaw = deal.ClosePositionDetail?.CommissionRaw,
                CloseMoneyDigits = deal.ClosePositionDetail?.MoneyDigits,
                CloseCommissionAccountCurrency = deal.ClosePositionDetail?.CommissionAccountCurrency,
                ClosedVolumeRawApiUnits = deal.ClosePositionDetail?.ClosedVolumeRawApiUnits
            }).ToArray(),
            DealCommissionAmountCount = ordered.Count(deal => deal.CommissionAccountCurrency.HasValue),
            DealCommissionSumAccountCurrency = dealCommissionSum,
            ClosePositionDetailCount = closeDeals.Length,
            ClosePositionDetailCommissionAmountsAccountCurrency = closeDeals
                .Select(deal => deal.ClosePositionDetail!.CommissionAccountCurrency).ToArray(),
            ClosePositionDetailCommissionSumAccountCurrency = closeCommissionSum,
            DealMinusCloseDetailCommissionDifference = commissionDifference,
            CommissionComparisonStatus = commissionComparisonStatus,
            ObservedNonCloseFilledVolumeRawApiUnits = observedNonCloseVolume,
            ObservedClosedVolumeRawApiUnits = observedClosedVolume,
            ClosureAssessment = grouping == "PositionId" ? closureAssessment : "Not assessed by order grouping."
        };
    }

    private static CTraderAssetFinancialSnapshot MapAsset(long? assetId, ProtoOAAsset? asset) => new()
    {
        AssetId = assetId,
        AssetName = asset is { HasName: true } ? asset.Name : null,
        CurrencyCode = asset is { HasName: true } ? asset.Name : null
    };

    private static decimal? ReadOptionalNumeric(ProtoOASymbol symbol, string memberName)
    {
        Type type = symbol.GetType();
        PropertyInfo? member = type.GetProperty(memberName, BindingFlags.Instance | BindingFlags.Public);
        if (member is null)
            return null;
        PropertyInfo? hasMember = type.GetProperty("Has" + memberName, BindingFlags.Instance | BindingFlags.Public);
        if (hasMember?.PropertyType == typeof(bool) && hasMember.GetValue(symbol) is false)
            return null;
        object? value = member.GetValue(symbol);
        return value is null ? null : Convert.ToDecimal(value, CultureInfo.InvariantCulture);
    }

    private static long? ReadOptionalLong(ProtoOASymbol symbol, string memberName)
    {
        Type type = symbol.GetType();
        PropertyInfo? member = type.GetProperty(memberName, BindingFlags.Instance | BindingFlags.Public);
        if (member is null)
            return null;
        PropertyInfo? hasMember = type.GetProperty("Has" + memberName, BindingFlags.Instance | BindingFlags.Public);
        if (hasMember?.PropertyType == typeof(bool) && hasMember.GetValue(symbol) is false)
            return null;
        object? value = member.GetValue(symbol);
        return value is null ? null : Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    private static string DescribeOptionalMember(ProtoOASymbol symbol, string memberName) =>
        symbol.GetType().GetProperty(memberName, BindingFlags.Instance | BindingFlags.Public) is null
            ? $"Not exposed by generated ProtoOASymbol in cTrader.OpenAPI.Net 1.4.4; retained as null."
            : $"Exposed by generated ProtoOASymbol; raw value preserved if present; no decode rule applied without verified units.";

    private static string GetCommissionDecodeRule(int commissionType) => commissionType switch
    {
        1 => "PreciseTradingCommissionRate / 100,000,000; USD per 1,000,000 USD traded.",
        2 => "PreciseTradingCommissionRate / 100,000,000; USD per lot.",
        3 => "PreciseTradingCommissionRate / 100,000; percent of traded value.",
        4 => "PreciseTradingCommissionRate / 100,000,000; quote currency per lot.",
        _ => "Unsupported commission type; raw value preserved and decoded value left null."
    };
}
