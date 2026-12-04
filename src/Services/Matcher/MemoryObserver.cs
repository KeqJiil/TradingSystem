namespace Matcher;

internal sealed class MemoryObserver
{
    private int _gcCountStart;
    
    public void Start()
    {
        _gcCountStart = GC.CollectionCount(0);
        
        var thread = new Thread(() =>
        {
            while (true)
            {
                var gc = GC.CollectionCount(0);

                if (gc > _gcCountStart)
                {
                    Environment.FailFast("GC occurred");
                }
                
                Thread.Sleep(100);
            }
        });
        
        thread.IsBackground = true;

        thread.Start();
    }
}