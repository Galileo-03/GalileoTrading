namespace GalileoTrading.Services;

public sealed class PositionRefreshSession : IDisposable
{
    private CancellationTokenSource? _cancellation;

    public int Generation { get; private set; }
    public CancellationTokenSource? Cancellation => _cancellation;

    public CancellationTokenSource Start()
    {
        CancelCurrent();
        Generation++;
        _cancellation = new CancellationTokenSource();
        return _cancellation;
    }

    public void Stop()
    {
        Generation++;
        CancelCurrent();
    }

    public bool IsCurrent(int generation, CancellationTokenSource cancellation) =>
        Generation == generation && ReferenceEquals(_cancellation, cancellation) && !cancellation.IsCancellationRequested;

    public void Dispose() => Stop();

    private void CancelCurrent()
    {
        CancellationTokenSource? cancellation = _cancellation;
        _cancellation = null;
        if (cancellation is null)
            return;

        cancellation.Cancel();
        cancellation.Dispose();
    }
}
