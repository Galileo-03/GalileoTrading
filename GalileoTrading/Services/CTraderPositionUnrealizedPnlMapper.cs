using GalileoTrading.Models;

namespace GalileoTrading.Services;

public sealed record PositionUnrealizedPnlMapping(
    IReadOnlyList<OpenPosition> Positions,
    decimal? GrossTotal,
    decimal? NetTotal,
    bool IsAvailable,
    uint? MoneyDigits,
    string Status,
    int MissingPositionCount,
    int DuplicatePositionIdCount,
    int UnexpectedPositionIdCount);

public static class CTraderPositionUnrealizedPnlMapper
{
    public static PositionUnrealizedPnlMapping Map(
        long expectedAccountId,
        IReadOnlyList<OpenPosition> openPositions,
        CTraderPositionUnrealizedPnlResponse response,
        DateTimeOffset? updatedAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(openPositions);
        ArgumentNullException.ThrowIfNull(response);

        int expectedDuplicates = openPositions.Count - openPositions.Select(position => position.PositionId).Distinct().Count();
        var expectedIds = openPositions.Select(position => position.PositionId).ToHashSet();
        var responseGroups = response.Positions.GroupBy(position => position.PositionId).ToArray();
        int responseDuplicates = responseGroups.Sum(group => group.Count() - 1);
        var responseIds = responseGroups.Select(group => group.Key).ToHashSet();
        int missingCount = expectedIds.Count(positionId => !responseIds.Contains(positionId));
        int unexpectedCount = responseIds.Count(positionId => !expectedIds.Contains(positionId));
        int duplicateCount = expectedDuplicates + responseDuplicates;

        var issues = new List<string>();
        if (response.AccountId != expectedAccountId)
            issues.Add($"AccountId odpovědi {response.AccountId} neodpovídá požadovanému účtu {expectedAccountId}.");
        if (response.MoneyDigits > 28)
            issues.Add($"MoneyDigits={response.MoneyDigits} přesahuje bezpečný rozsah decimal.");
        if (duplicateCount > 0)
            issues.Add($"Nalezeny duplicitní PositionId (počet nadbytečných výskytů: {duplicateCount}).");
        if (missingCount > 0)
            issues.Add($"V odpovědi chybí {missingCount} očekávaných PositionId.");
        if (unexpectedCount > 0)
            issues.Add($"Odpověď obsahuje {unexpectedCount} neočekávaných PositionId.");

        if (issues.Count > 0)
            return Unavailable(openPositions, string.Join(" ", issues), response.MoneyDigits,
                missingCount, duplicateCount, unexpectedCount);

        decimal scale = Scale(response.MoneyDigits);
        DateTimeOffset capturedAtUtc = (updatedAtUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var valuesByPositionId = response.Positions.ToDictionary(position => position.PositionId);
        OpenPosition[] mappedPositions = openPositions.Select(position =>
        {
            CTraderPositionUnrealizedPnlValue value = valuesByPositionId[position.PositionId];
            return position with
            {
                GrossUnrealizedPnl = value.GrossUnrealizedPnlRaw * scale,
                NetUnrealizedPnl = value.NetUnrealizedPnlRaw * scale,
                GrossUnrealizedPnlRaw = value.GrossUnrealizedPnlRaw,
                NetUnrealizedPnlRaw = value.NetUnrealizedPnlRaw,
                UnrealizedPnlMoneyDigits = response.MoneyDigits,
                UnrealizedPnlIsAvailable = true,
                UnrealizedPnlUnavailableReason = null,
                UnrealizedPnlUpdatedAtUtc = capturedAtUtc
            };
        }).ToArray();

        return new PositionUnrealizedPnlMapping(
            mappedPositions,
            mappedPositions.Sum(position => position.GrossUnrealizedPnl!.Value),
            mappedPositions.Sum(position => position.NetUnrealizedPnl!.Value),
            true,
            response.MoneyDigits,
            "Všechny otevřené PositionId mají právě jednu odpovídající hodnotu P/L.",
            0,
            0,
            0);
    }

    public static PositionUnrealizedPnlMapping ConfirmedEmpty()
    {
        return new PositionUnrealizedPnlMapping(
            Array.Empty<OpenPosition>(), 0m, 0m, true, null,
            "Nulový P/L potvrzen úspěšným aktuálním reconcile bez otevřených pozic.",
            0, 0, 0);
    }

    public static PositionUnrealizedPnlMapping Unavailable(
        IReadOnlyList<OpenPosition> openPositions,
        string reason,
        uint? moneyDigits = null)
    {
        ArgumentNullException.ThrowIfNull(openPositions);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        return Unavailable(openPositions, reason, moneyDigits, 0, 0, 0);
    }

    private static PositionUnrealizedPnlMapping Unavailable(
        IReadOnlyList<OpenPosition> openPositions,
        string reason,
        uint? moneyDigits,
        int missingCount,
        int duplicateCount,
        int unexpectedCount)
    {
        OpenPosition[] unavailablePositions = openPositions.Select(position => position with
        {
            GrossUnrealizedPnl = null,
            NetUnrealizedPnl = null,
            GrossUnrealizedPnlRaw = null,
            NetUnrealizedPnlRaw = null,
            UnrealizedPnlMoneyDigits = moneyDigits,
            UnrealizedPnlIsAvailable = false,
            UnrealizedPnlUnavailableReason = reason
        }).ToArray();
        return new PositionUnrealizedPnlMapping(
            unavailablePositions, null, null, false, moneyDigits, reason,
            missingCount, duplicateCount, unexpectedCount);
    }

    private static decimal Scale(uint moneyDigits)
    {
        decimal scale = 1m;
        for (uint digit = 0; digit < moneyDigits; digit++)
            scale /= 10m;
        return scale;
    }
}
