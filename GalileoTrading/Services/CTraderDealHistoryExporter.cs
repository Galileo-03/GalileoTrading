using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed class CTraderDealHistoryExporter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly string _outputRoot;

    public CTraderDealHistoryExporter(string? outputRoot = null)
    {
        _outputRoot = outputRoot ?? ResolveDefaultOutputRoot();
    }

    public string CreateRunDirectory(string instrumentCode, string suffix = "deals")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instrumentCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(suffix);
        string timestamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd'T'HHmmss.fffffff'Z'", CultureInfo.InvariantCulture) +
            "-" + Guid.NewGuid().ToString("N");
        string directory = Path.Combine(_outputRoot, SanitizePathSegment(instrumentCode), timestamp + "-" + SanitizePathSegment(suffix));
        Directory.CreateDirectory(directory);
        return directory;
    }

    public void Write(string directory, CTraderDealHistorySnapshot snapshot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(snapshot);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "deal-history.json"),
            JsonSerializer.Serialize(snapshot, JsonOptions), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.WriteAllText(Path.Combine(directory, "deals.csv"), WriteCsv(snapshot.Deals),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        CTraderExcludedDealExportSnapshot excludedSnapshot = CreateExcludedSnapshot(snapshot);
        File.WriteAllText(Path.Combine(directory, "excluded-deals.json"),
            JsonSerializer.Serialize(excludedSnapshot, JsonOptions), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.WriteAllText(Path.Combine(directory, "excluded-deals.csv"), WriteExcludedCsv(snapshot),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.WriteAllText(Path.Combine(directory, "deal-export-status.csv"), WriteStatusCsv(snapshot),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static string WriteStatusCsv(CTraderDealHistorySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var csv = new StringBuilder();
        csv.AppendLine(string.Join(",", new[]
        {
            "Status", "AccountId", "SymbolId", "InstrumentCode", "InstrumentName", "AccountCurrency", "RequestedFromUtc",
            "RequestedToUtcExclusive", "StartedAtUtc", "CompletedAtUtc", "ApiResponseDealCount", "IncludedDealCount",
            "MatchingDealCount", "DuplicateDealIdCount", "MissingDealIdCount", "MissingOrderIdCount",
            "MissingPositionIdCount", "MissingSymbolIdCount", "UnverifiedSymbolAssociationCount",
            "UnverifiedExecutionTimestampCount", "ExcludedOtherSymbolOrOutOfRangeCount", "ExcludedDealCount",
            "UniqueDealIdCount", "DuplicateDealIdValueCount", "DuplicateDealRecordCount", "InvalidDealIdCount",
            "InvalidSymbolIdCount", "MissingExecutionTimestampCount", "InvalidExecutionTimestampCount",
            "UnclassifiedDealCount", "FinancialMappingIssueCount", "ApiMaximumRows", "ApiResponseReachedMaximumRows", "ApiResponseMayBeTruncated",
            "ExcludedDealCountByPrimaryReason", "ExcludedDealCountByReason", "HasMore", "Error"
        }.Select(EscapeCsv)));
        object?[] values =
        [
            snapshot.Status, snapshot.AccountId, snapshot.SymbolId, snapshot.InstrumentCode, snapshot.InstrumentName,
            snapshot.AccountCurrency,
            snapshot.RequestedFromUtc, snapshot.RequestedToUtcExclusive, snapshot.StartedAtUtc, snapshot.CompletedAtUtc,
            snapshot.ApiResponseDealCount, snapshot.IncludedDealCount, snapshot.MatchingDealCount, snapshot.DuplicateDealIdCount,
            snapshot.MissingDealIdCount, snapshot.MissingOrderIdCount, snapshot.MissingPositionIdCount,
            snapshot.MissingSymbolIdCount, snapshot.UnverifiedSymbolAssociationCount, snapshot.UnverifiedExecutionTimestampCount,
            snapshot.ExcludedOtherSymbolOrOutOfRangeCount, snapshot.ClassificationSummary.ExcludedDealCount,
            snapshot.ClassificationSummary.UniqueDealIdCount, snapshot.ClassificationSummary.DuplicateDealIdValueCount,
            snapshot.ClassificationSummary.DuplicateDealRecordCount, snapshot.ClassificationSummary.InvalidDealIdCount,
            snapshot.ClassificationSummary.InvalidSymbolIdCount, snapshot.ClassificationSummary.MissingExecutionTimestampCount,
            snapshot.ClassificationSummary.InvalidExecutionTimestampCount, snapshot.ClassificationSummary.UnclassifiedDealCount,
            snapshot.ClassificationSummary.FinancialMappingIssueCount,
            snapshot.ClassificationSummary.ApiMaximumRows, snapshot.ClassificationSummary.ApiResponseReachedMaximumRows,
            snapshot.ClassificationSummary.ApiResponseMayBeTruncated,
            FormatReasonCounts(snapshot.ClassificationSummary.ExcludedDealCountByPrimaryReason),
            FormatReasonCounts(snapshot.ClassificationSummary.ExcludedDealCountByReason), snapshot.HasMore, snapshot.Error
        ];
        csv.AppendLine(string.Join(",", values.Select(value => EscapeCsv(FormatValue(value)))));
        return csv.ToString();
    }

    public static string WriteCsv(IReadOnlyList<CTraderDealSnapshot> deals)
    {
        ArgumentNullException.ThrowIfNull(deals);
        var csv = new StringBuilder();
        csv.AppendLine(string.Join(",", GetDealCsvHeaders().Select(EscapeCsv)));
        foreach (CTraderDealSnapshot deal in deals)
            csv.AppendLine(string.Join(",", GetDealCsvValues(deal).Select(value => EscapeCsv(FormatValue(value)))));

        return csv.ToString();
    }

    public static string WriteExcludedCsv(CTraderDealHistorySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var csv = new StringBuilder();
        string[] contextHeaders =
        [
            "AccountId", "RequestedInstrumentCode", "RequestedInstrumentName", "RequestedSymbolId",
            "RequestedFromUtc", "RequestedToUtcExclusive", "ApiResponseDealCount", "IncludedDealCount",
            "ExcludedDealCount", "HasMore", "ApiMaximumRows", "PrimaryReasonPrecedence",
            "ReasonCountSemantics", "ExcludedDealCountByPrimaryReason"
        ];
        csv.AppendLine(string.Join(",", contextHeaders.Concat(GetDealCsvHeaders()).Select(EscapeCsv)));

        foreach (CTraderDealSnapshot deal in snapshot.ExcludedDeals)
        {
            object?[] contextValues =
            [
                snapshot.AccountId, snapshot.InstrumentCode, snapshot.InstrumentName, snapshot.SymbolId,
                snapshot.RequestedFromUtc, snapshot.RequestedToUtcExclusive, snapshot.ApiResponseDealCount,
                snapshot.IncludedDealCount, snapshot.ClassificationSummary.ExcludedDealCount, snapshot.HasMore,
                snapshot.ClassificationSummary.ApiMaximumRows,
                snapshot.ClassificationSummary.PrimaryReasonPrecedence,
                snapshot.ClassificationSummary.ReasonCountSemantics,
                FormatReasonCounts(snapshot.ClassificationSummary.ExcludedDealCountByPrimaryReason)
            ];
            csv.AppendLine(string.Join(",", contextValues.Concat(GetDealCsvValues(deal))
                .Select(value => EscapeCsv(FormatValue(value)))));
        }

        return csv.ToString();
    }

    private static CTraderExcludedDealExportSnapshot CreateExcludedSnapshot(CTraderDealHistorySnapshot snapshot) => new()
    {
        AccountId = snapshot.AccountId,
        RequestedInstrumentCode = snapshot.InstrumentCode,
        RequestedInstrumentName = snapshot.InstrumentName,
        RequestedSymbolId = snapshot.SymbolId,
        RequestedFromUtc = snapshot.RequestedFromUtc,
        RequestedToUtcExclusive = snapshot.RequestedToUtcExclusive,
        ApiResponseDealCount = snapshot.ApiResponseDealCount,
        IncludedDealCount = snapshot.IncludedDealCount,
        ExcludedDealCount = snapshot.ClassificationSummary.ExcludedDealCount,
        HasMore = snapshot.HasMore,
        ApiMaximumRows = snapshot.ClassificationSummary.ApiMaximumRows,
        PrimaryReasonPrecedence = snapshot.ClassificationSummary.PrimaryReasonPrecedence,
        ReasonCountSemantics = snapshot.ClassificationSummary.ReasonCountSemantics,
        ExcludedDealCountByPrimaryReason = snapshot.ClassificationSummary.ExcludedDealCountByPrimaryReason,
        ExcludedDealCountByReason = snapshot.ClassificationSummary.ExcludedDealCountByReason,
        Deals = snapshot.ExcludedDeals
    };

    private static string[] GetDealCsvHeaders() =>
    [
        "DealId", "OrderId", "PositionId", "SymbolId", "CreateTimestampUtc", "ExecutionTimestampUtc",
        "VolumeRawApiUnits", "VolumeApiUnits", "FilledVolumeRawApiUnits", "FilledVolumeApiUnits",
        "ExecutionPriceRaw", "ExecutionPrice", "TradeSide", "DealStatus", "CommissionRaw", "CommissionMoneyDigits",
        "CommissionAccountCurrency", "BaseToUsdConversionRateRaw", "BaseToUsdConversionRate", "CloseEntryPriceRaw",
        "CloseEntryPrice", "CloseGrossProfitRaw", "CloseSwapRaw", "CloseCommissionRaw", "CloseBalanceRaw",
        "QuoteToDepositConversionRateRaw", "QuoteToDepositConversionRate",
        "ClosedVolumeRawApiUnits", "CloseMoneyDigits", "PnlConversionFeeRaw", "CloseGrossProfitAccountCurrency",
        "CloseSwapAccountCurrency", "CloseCommissionAccountCurrency", "CloseBalanceAccountCurrency",
        "PnlConversionFeeAccountCurrency", "SymbolCode", "SymbolName", "ClassificationReason",
        "AdditionalExclusionReasons", "DataQualityIssues", "ClassificationDetail", "CreateTimestampRawMilliseconds",
        "ExecutionTimestampRawMilliseconds", "UtcLastUpdateTimestampRawMilliseconds", "UtcLastUpdateTimestampUtc",
        "MarginRate", "CloseBalanceVersionRaw"
    ];

    private static object?[] GetDealCsvValues(CTraderDealSnapshot deal)
    {
        CTraderClosePositionDetailSnapshot? close = deal.ClosePositionDetail;
        return
        [
            deal.DealId, deal.OrderId, deal.PositionId, deal.SymbolId,
            deal.CreateTimestampUtc, deal.ExecutionTimestampUtc,
            deal.VolumeRawApiUnits, deal.VolumeApiUnits, deal.FilledVolumeRawApiUnits, deal.FilledVolumeApiUnits,
            deal.ExecutionPriceRaw, deal.ExecutionPrice, deal.TradeSide, deal.DealStatus, deal.CommissionRaw,
            deal.CommissionMoneyDigits, deal.CommissionAccountCurrency, deal.BaseToUsdConversionRateRaw,
            deal.BaseToUsdConversionRate, close?.EntryPriceRaw, close?.EntryPrice, close?.GrossProfitRaw,
            close?.SwapRaw, close?.CommissionRaw, close?.BalanceRaw, close?.QuoteToDepositConversionRateRaw,
            close?.QuoteToDepositConversionRate, close?.ClosedVolumeRawApiUnits, close?.MoneyDigits,
            close?.PnlConversionFeeRaw, close?.GrossProfitAccountCurrency, close?.SwapAccountCurrency,
            close?.CommissionAccountCurrency, close?.BalanceAccountCurrency, close?.PnlConversionFeeAccountCurrency,
            deal.SymbolCode, deal.SymbolName, deal.ClassificationReason,
            string.Join(";", deal.AdditionalExclusionReasons), string.Join(";", deal.DataQualityIssues),
            deal.ClassificationDetail, deal.CreateTimestampRawMilliseconds, deal.ExecutionTimestampRawMilliseconds,
            deal.UtcLastUpdateTimestampRawMilliseconds, deal.UtcLastUpdateTimestampUtc, deal.MarginRate,
            close?.BalanceVersionRaw
        ];
    }

    private static string FormatReasonCounts(IReadOnlyDictionary<string, int> reasonCounts) =>
        string.Join(";", reasonCounts.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"{pair.Key}={pair.Value}"));

    private static string FormatValue(object? value) => value switch
    {
        null => "",
        DateTimeOffset timestamp => timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture) ?? "",
        _ => value.ToString() ?? ""
    };

    private static string EscapeCsv(string value) => $"\"{value.Replace("\"", "\"\"")}\"";

    private static string ResolveDefaultOutputRoot()
    {
        string? repositoryRoot = FindRepositoryRoot(AppContext.BaseDirectory) ??
            FindRepositoryRoot(Environment.CurrentDirectory);
        string root = repositoryRoot ?? Environment.CurrentDirectory;
        return Path.Combine(root, "TestResults", "HistoryDiagnostics");
    }

    private static string? FindRepositoryRoot(string start)
    {
        for (DirectoryInfo? directory = new(Path.GetFullPath(start)); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "GalileoTrading.sln")))
                return directory.FullName;
        }
        return null;
    }

    private static string SanitizePathSegment(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string sanitized = string.Concat(value.Select(character => invalid.Contains(character) ? '_' : character));
        return string.IsNullOrWhiteSpace(sanitized) ? "instrument" : sanitized;
    }
}
