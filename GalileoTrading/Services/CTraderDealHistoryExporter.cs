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
        File.WriteAllText(Path.Combine(directory, "deal-export-status.csv"), WriteStatusCsv(snapshot),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    public static string WriteStatusCsv(CTraderDealHistorySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var csv = new StringBuilder();
        csv.AppendLine(string.Join(",", new[]
        {
            "Status", "AccountId", "SymbolId", "InstrumentCode", "AccountCurrency", "RequestedFromUtc",
            "RequestedToUtcExclusive", "StartedAtUtc", "CompletedAtUtc", "ApiResponseDealCount", "IncludedDealCount",
            "MatchingDealCount", "DuplicateDealIdCount", "MissingDealIdCount", "MissingOrderIdCount",
            "MissingPositionIdCount", "MissingSymbolIdCount", "UnverifiedSymbolAssociationCount",
            "UnverifiedExecutionTimestampCount", "ExcludedOtherSymbolOrOutOfRangeCount", "HasMore", "Error"
        }.Select(EscapeCsv)));
        object?[] values =
        [
            snapshot.Status, snapshot.AccountId, snapshot.SymbolId, snapshot.InstrumentCode, snapshot.AccountCurrency,
            snapshot.RequestedFromUtc, snapshot.RequestedToUtcExclusive, snapshot.StartedAtUtc, snapshot.CompletedAtUtc,
            snapshot.ApiResponseDealCount, snapshot.IncludedDealCount, snapshot.MatchingDealCount, snapshot.DuplicateDealIdCount,
            snapshot.MissingDealIdCount, snapshot.MissingOrderIdCount, snapshot.MissingPositionIdCount,
            snapshot.MissingSymbolIdCount, snapshot.UnverifiedSymbolAssociationCount, snapshot.UnverifiedExecutionTimestampCount,
            snapshot.ExcludedOtherSymbolOrOutOfRangeCount, snapshot.HasMore, snapshot.Error
        ];
        csv.AppendLine(string.Join(",", values.Select(value => EscapeCsv(FormatValue(value)))));
        return csv.ToString();
    }

    public static string WriteCsv(IReadOnlyList<CTraderDealSnapshot> deals)
    {
        ArgumentNullException.ThrowIfNull(deals);
        var csv = new StringBuilder();
        csv.AppendLine(string.Join(",", new[]
        {
            "DealId", "OrderId", "PositionId", "SymbolId", "CreateTimestampUtc", "ExecutionTimestampUtc",
            "VolumeRawApiUnits", "VolumeApiUnits", "FilledVolumeRawApiUnits", "FilledVolumeApiUnits",
            "ExecutionPrice", "TradeSide", "DealStatus", "CommissionRaw", "CommissionMoneyDigits",
            "CommissionAccountCurrency", "BaseToUsdConversionRate", "CloseEntryPrice", "CloseGrossProfitRaw",
            "CloseSwapRaw", "CloseCommissionRaw", "CloseBalanceRaw", "QuoteToDepositConversionRate",
            "ClosedVolumeRawApiUnits", "CloseMoneyDigits", "PnlConversionFeeRaw", "CloseGrossProfitAccountCurrency",
            "CloseSwapAccountCurrency", "CloseCommissionAccountCurrency", "CloseBalanceAccountCurrency",
            "PnlConversionFeeAccountCurrency"
        }.Select(EscapeCsv)));

        foreach (CTraderDealSnapshot deal in deals)
        {
            CTraderClosePositionDetailSnapshot? close = deal.ClosePositionDetail;
            object?[] values =
            [
                deal.DealId, deal.OrderId, deal.PositionId, deal.SymbolId,
                deal.CreateTimestampUtc, deal.ExecutionTimestampUtc,
                deal.VolumeRawApiUnits, deal.VolumeApiUnits, deal.FilledVolumeRawApiUnits, deal.FilledVolumeApiUnits,
                deal.ExecutionPrice, deal.TradeSide, deal.DealStatus, deal.CommissionRaw,
                deal.CommissionMoneyDigits, deal.CommissionAccountCurrency, deal.BaseToUsdConversionRate,
                close?.EntryPrice, close?.GrossProfitRaw, close?.SwapRaw, close?.CommissionRaw, close?.BalanceRaw,
                close?.QuoteToDepositConversionRate, close?.ClosedVolumeRawApiUnits, close?.MoneyDigits,
                close?.PnlConversionFeeRaw, close?.GrossProfitAccountCurrency, close?.SwapAccountCurrency,
                close?.CommissionAccountCurrency, close?.BalanceAccountCurrency, close?.PnlConversionFeeAccountCurrency
            ];
            csv.AppendLine(string.Join(",", values.Select(value => EscapeCsv(FormatValue(value)))));
        }

        return csv.ToString();
    }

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
