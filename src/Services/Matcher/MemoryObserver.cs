namespace Matcher;

internal sealed class MemoryObserver
{
    private readonly Lock _gate = new();
    private int _gcCountStart;

    public void Start()
    {
        _gcCountStart = GC.CollectionCount(0);

        var thread = new Thread(() =>
        {
            while (true)
            {
                lock (_gate)
                {
                    if (GC.CollectionCount(0) > _gcCountStart)
                    {
                        Environment.FailFast("GC occurred");
                    }
                }

                Thread.Sleep(100);
            }
        });

        thread.IsBackground = true;

        thread.Start();
    }

    public void EnterCold() => _gate.Enter();

    public void ExitCold()
    {
        _gcCountStart = GC.CollectionCount(0);
        _gate.Exit();
    }
}
