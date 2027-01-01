namespace GalileoTrading.Services;

public sealed class NonOverlappingRefreshGate
{
    private int _isRunning;

    public bool TryEnter() => Interlocked.CompareExchange(ref _isRunning, 1, 0) == 0;

    public void Exit()
    {
        if (Interlocked.Exchange(ref _isRunning, 0) == 0)
            throw new InvalidOperationException("Refresh gate was not acquired.");
    }
}
