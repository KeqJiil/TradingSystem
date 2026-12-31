namespace Matcher.Host;

internal class FsPort
{
    private readonly string _folder;

    public FsPort(string folder)
    {
        _folder = folder;
        Directory.CreateDirectory(folder);
    }
    
    public void Save(long offset, ReadOnlySpan<byte> body)
    {
        var path = Path.Combine(_folder, offset.ToString("D20"));
        if (File.Exists(path)) return;

        var tmp = path + ".tmp";
        
        using (var stream = File.Create(tmp, bufferSize: 0))
        {
            stream.Write(body);
            stream.Flush(true);
        }

        File.Move(tmp, path, overwrite: true);
    }

    public bool TryLoadLatest(out long offset, out ReadOnlySpan<byte> body)
    {
        offset = -1;
        body = new ReadOnlySpan<byte>();
        
        var files = Directory.GetFiles(_folder);

        if (files.Length == 0)
        {
            return false;
        }

        string? latest = null;
        var latestNumber = 0L;
        for (var i = 0; i < files.Length; i++)
        {
            var res = Int64.TryParse(Path.GetFileName(files[i]), out var currNumber);
            if (!res) continue;
            
            if (latest is null)
            {
                latest ??= files[i];
                latestNumber = currNumber;
                continue;
            }
            
            if (latestNumber < currNumber)
            {
                latestNumber = currNumber;
                latest = files[i];
            }
        }

        if (latest is null) return false;

        offset = latestNumber;
        body = File.ReadAllBytes(latest!);

        return true;
    }
}