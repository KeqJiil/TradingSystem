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
    }
}