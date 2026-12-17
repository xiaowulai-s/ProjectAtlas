namespace ProjectAtlas.App;

public sealed class SingleInstanceGuard : IDisposable
{
    private Mutex? _mutex;

    public bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: true, @"Local\ProjectAtlas.SingleInstance", out var createdNew);
        return createdNew;
    }

    public void Dispose()
    {
        if (_mutex is null)
        {
            return;
        }

        try
        {
            _mutex.ReleaseMutex();
        }
        catch
        {
        }

        _mutex.Dispose();
        _mutex = null;
    }
}
