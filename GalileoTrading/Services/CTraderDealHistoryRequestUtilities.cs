namespace GalileoTrading.Services;

public static class CTraderDealHistoryRequestUtilities
{
    public static (DateTimeOffset FromUtc, DateTimeOffset ToUtcExclusive) NormalizeAndValidateInterval(
        DateTimeOffset fromInclusive,
        DateTimeOffset toExclusive)
    {
        DateTimeOffset fromUtc = fromInclusive.ToUniversalTime();
        DateTimeOffset toUtc = toExclusive.ToUniversalTime();
        if (fromUtc < DateTimeOffset.UnixEpoch || toUtc <= fromUtc)
            throw new ArgumentOutOfRangeException(nameof(toExclusive), "Požadovaný UTC interval dealů není platný.");
        return (fromUtc, toUtc);
    }

    public static Task<T> WaitForResponseAsync<T>(Task<T> responseTask, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(responseTask);
        cancellationToken.ThrowIfCancellationRequested();
        return responseTask.WaitAsync(timeout, cancellationToken);
    }
}
