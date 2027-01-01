using OpenAPI.Net;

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

    public static async Task<T> WaitForResponseOrApiErrorAsync<T>(
        Task<T> responseTask,
        Task<ProtoOAErrorRes> apiErrorTask,
        TimeSpan timeout,
        CancellationTokenSource requestCancellation)
    {
        ArgumentNullException.ThrowIfNull(responseTask);
        ArgumentNullException.ThrowIfNull(apiErrorTask);
        ArgumentNullException.ThrowIfNull(requestCancellation);
        try
        {
            Task completedTask = await Task.WhenAny(responseTask, apiErrorTask)
                .WaitAsync(timeout, requestCancellation.Token);
            if (completedTask == responseTask)
                return await responseTask;

            throw new CTraderApiResponseException(await apiErrorTask);
        }
        finally
        {
            requestCancellation.Cancel();
        }
    }
}

public sealed class CTraderApiResponseException : Exception
{
    public CTraderApiResponseException(ProtoOAErrorRes response)
        : base(FormatMessage(response))
    {
        ArgumentNullException.ThrowIfNull(response);
        AccountId = response.HasCtidTraderAccountId ? response.CtidTraderAccountId : null;
        ErrorCode = response.HasErrorCode ? response.ErrorCode.ToString() : null;
        ApiDescription = response.HasDescription ? response.Description : null;
    }

    public long? AccountId { get; }
    public string? ErrorCode { get; }
    public string? ApiDescription { get; }

    private static string FormatMessage(ProtoOAErrorRes response)
    {
        ArgumentNullException.ThrowIfNull(response);
        string code = response.HasErrorCode ? response.ErrorCode.ToString() : "missing";
        string account = response.HasCtidTraderAccountId ? response.CtidTraderAccountId.ToString() : "missing";
        string description = response.HasDescription ? response.Description : "description missing";
        return $"cTrader ProtoOAErrorRes: code={code}, accountId={account}, description={description}. " +
            "The protocol error does not contain a request correlation ID; association with the in-flight diagnostic request is unverified.";
    }
}
