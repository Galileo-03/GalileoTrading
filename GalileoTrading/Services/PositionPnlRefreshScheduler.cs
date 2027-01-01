using System.Globalization;

namespace GalileoTrading.Services;

public sealed class PositionPnlRefreshScheduler(TimeSpan minimumInterval)
{
    private readonly object _sync = new();
    private DateTimeOffset? _lastRequestStartedAtUtc;
    private bool _pending;
    private int _coalescedRequestCount;

    public bool HasPending
    {
        get { lock (_sync) return _pending; }
    }

    public int CoalescedRequestCount
    {
        get { lock (_sync) return _coalescedRequestCount; }
    }

    public bool Request()
    {
        lock (_sync)
        {
            bool coalesced = _pending;
            if (coalesced)
                _coalescedRequestCount++;
            _pending = true;
            return coalesced;
        }
    }

    public bool TryStart(DateTimeOffset nowUtc)
    {
        lock (_sync)
        {
            if (!_pending || GetDelayUntilNextRequestCore(nowUtc) > TimeSpan.Zero)
                return false;

            _pending = false;
            _lastRequestStartedAtUtc = nowUtc;
            return true;
        }
    }

    public TimeSpan GetDelayUntilNextRequest(DateTimeOffset nowUtc)
    {
        lock (_sync)
            return GetDelayUntilNextRequestCore(nowUtc);
    }

    public void RecordApiRequestSentAt(DateTimeOffset sentAtUtc)
    {
        lock (_sync)
            _lastRequestStartedAtUtc = sentAtUtc;
    }

    public void MarkSatisfied()
    {
        lock (_sync)
            _pending = false;
    }

    public void Stop()
    {
        lock (_sync)
        {
            _pending = false;
            _lastRequestStartedAtUtc = null;
        }
    }

    private TimeSpan GetDelayUntilNextRequestCore(DateTimeOffset nowUtc)
    {
        if (!_lastRequestStartedAtUtc.HasValue)
            return TimeSpan.Zero;
        TimeSpan remaining = minimumInterval - (nowUtc - _lastRequestStartedAtUtc.Value);
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }
}

public enum PositionPnlRefreshBlockReason
{
    AccountRefresh,
    PositionsRefresh,
    RequestInProgress,
    MinimumInterval
}

public sealed record PositionPnlApiTiming(
    string Source,
    DateTimeOffset RequestStartedAtUtc,
    TimeSpan AccountGateWait,
    DateTimeOffset? RequestSentAtUtc,
    DateTimeOffset? ResponseReceivedAtUtc,
    TimeSpan RequestDuration,
    bool IsAvailable,
    bool WasCancelled,
    string FailureKind);

public sealed class PositionPnlRefreshDiagnostics
{
    private readonly object _sync = new();
    private DateTimeOffset _windowStartedAtUtc = DateTimeOffset.UtcNow;
    private DateTimeOffset? _lastTickAtUtc;
    private DateTimeOffset? _lastTickObservedAtUtc;
    private int _timerTicks;
    private int _coalescedTicks;
    private int _deferredForAccount;
    private int _deferredForPositions;
    private int _deferredForRequest;
    private int _deferredForMinimumInterval;
    private int _requestCount;
    private int _failedRequestCount;
    private double _timerTickIntervalTotalMs;
    private double _accountGateWaitTotalMs;
    private double _requestDurationTotalMs;
    private double _maxTimerTickIntervalMs;
    private double _maxAccountGateWaitMs;
    private double _maxRequestDurationMs;
    private DateTimeOffset? _lastRequestStartedAtUtc;
    private DateTimeOffset? _lastRequestSentAtUtc;
    private DateTimeOffset? _lastResponseReceivedAtUtc;
    private readonly Dictionary<string, int> _requestsBySource = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _failuresByKind = new(StringComparer.Ordinal);

    public bool Enabled { get; set; } = true;

    public void RecordTimerTick(DateTimeOffset nowUtc)
    {
        lock (_sync)
        {
            if (!Enabled)
                return;

            _timerTicks++;
            _lastTickObservedAtUtc = nowUtc;
            if (_lastTickAtUtc.HasValue)
            {
                double intervalMs = (nowUtc - _lastTickAtUtc.Value).TotalMilliseconds;
                _timerTickIntervalTotalMs += intervalMs;
                _maxTimerTickIntervalMs = Math.Max(_maxTimerTickIntervalMs, intervalMs);
            }
            _lastTickAtUtc = nowUtc;
        }
    }

    public void RecordDeferred(PositionPnlRefreshBlockReason reason)
    {
        lock (_sync)
        {
            if (!Enabled)
                return;

            switch (reason)
            {
                case PositionPnlRefreshBlockReason.AccountRefresh:
                    _deferredForAccount++;
                    break;
                case PositionPnlRefreshBlockReason.PositionsRefresh:
                    _deferredForPositions++;
                    break;
                case PositionPnlRefreshBlockReason.RequestInProgress:
                    _deferredForRequest++;
                    break;
                case PositionPnlRefreshBlockReason.MinimumInterval:
                    _deferredForMinimumInterval++;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(reason));
            }
        }
    }

    public void RecordCoalescedTick()
    {
        lock (_sync)
        {
            if (Enabled)
                _coalescedTicks++;
        }
    }

    public void RecordApiRequest(PositionPnlApiTiming timing)
    {
        ArgumentNullException.ThrowIfNull(timing);
        lock (_sync)
        {
            if (!Enabled)
                return;

            _requestCount++;
            if (!timing.IsAvailable)
            {
                _failedRequestCount++;
                string failureKind = string.IsNullOrWhiteSpace(timing.FailureKind)
                    ? timing.WasCancelled ? "cancelled" : "unclassified"
                    : timing.FailureKind;
                _failuresByKind[failureKind] = _failuresByKind.GetValueOrDefault(failureKind) + 1;
            }
            _lastRequestStartedAtUtc = timing.RequestStartedAtUtc;
            _lastRequestSentAtUtc = timing.RequestSentAtUtc;
            _lastResponseReceivedAtUtc = timing.ResponseReceivedAtUtc;
            _requestsBySource[timing.Source] = _requestsBySource.GetValueOrDefault(timing.Source) + 1;
            double gateWaitMs = timing.AccountGateWait.TotalMilliseconds;
            double durationMs = timing.RequestDuration.TotalMilliseconds;
            _accountGateWaitTotalMs += gateWaitMs;
            _requestDurationTotalMs += durationMs;
            _maxAccountGateWaitMs = Math.Max(_maxAccountGateWaitMs, gateWaitMs);
            _maxRequestDurationMs = Math.Max(_maxRequestDurationMs, durationMs);
        }
    }

    public bool TryCreateSummary(DateTimeOffset nowUtc, out string summary)
    {
        lock (_sync)
        {
            if (!Enabled || nowUtc - _windowStartedAtUtc < TimeSpan.FromMinutes(1))
            {
                summary = "";
                return false;
            }

            double minutes = Math.Max((nowUtc - _windowStartedAtUtc).TotalMinutes, 1d / 60d);
            double averageTickMs = _timerTicks > 1 ? _timerTickIntervalTotalMs / (_timerTicks - 1) : 0d;
            double averageGateWaitMs = _requestCount > 0 ? _accountGateWaitTotalMs / _requestCount : 0d;
            double averageRequestMs = _requestCount > 0 ? _requestDurationTotalMs / _requestCount : 0d;
            string sources = string.Join(", ", _requestsBySource.OrderBy(pair => pair.Key)
                .Select(pair => $"{pair.Key}={pair.Value}"));
            string failures = string.Join(", ", _failuresByKind.OrderBy(pair => pair.Key)
                .Select(pair => $"{pair.Key}={pair.Value}"));
            summary = string.Format(CultureInfo.InvariantCulture,
                "P/L refresh 1m: timer={0} (avg interval {1:F0} ms, max {2:F0} ms, last UTC={3}), API={4} ({5:F1}/min; {6}; fail={7} [{8}]), account gate wait avg/max={9:F0}/{10:F0} ms, request avg/max={11:F0}/{12:F0} ms, deferred account/positions/in-flight/min-interval={13}/{14}/{15}/{16}, coalesced={17}, last request start/send/response UTC={18}/{19}/{20}.",
                _timerTicks, averageTickMs, _maxTimerTickIntervalMs, FormatTimestamp(_lastTickObservedAtUtc),
                _requestCount, _requestCount / minutes,
                string.IsNullOrEmpty(sources) ? "no source requests" : sources, _failedRequestCount,
                string.IsNullOrEmpty(failures) ? "none" : failures, averageGateWaitMs, _maxAccountGateWaitMs,
                averageRequestMs, _maxRequestDurationMs, _deferredForAccount, _deferredForPositions,
                _deferredForRequest, _deferredForMinimumInterval, _coalescedTicks,
                FormatTimestamp(_lastRequestStartedAtUtc),
                FormatTimestamp(_lastRequestSentAtUtc), FormatTimestamp(_lastResponseReceivedAtUtc));
            ResetWindow(nowUtc);
            return true;
        }
    }

    private void ResetWindow(DateTimeOffset nowUtc)
    {
        _windowStartedAtUtc = nowUtc;
        _lastTickAtUtc = null;
        _lastTickObservedAtUtc = null;
        _timerTicks = 0;
        _coalescedTicks = 0;
        _deferredForAccount = 0;
        _deferredForPositions = 0;
        _deferredForRequest = 0;
        _deferredForMinimumInterval = 0;
        _requestCount = 0;
        _failedRequestCount = 0;
        _timerTickIntervalTotalMs = 0;
        _accountGateWaitTotalMs = 0;
        _requestDurationTotalMs = 0;
        _maxTimerTickIntervalMs = 0;
        _maxAccountGateWaitMs = 0;
        _maxRequestDurationMs = 0;
        _lastRequestStartedAtUtc = null;
        _lastRequestSentAtUtc = null;
        _lastResponseReceivedAtUtc = null;
        _requestsBySource.Clear();
        _failuresByKind.Clear();
    }

    private static string FormatTimestamp(DateTimeOffset? timestamp) => timestamp.HasValue
        ? timestamp.Value.ToUniversalTime().ToString("HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)
        : "n/a";
}
