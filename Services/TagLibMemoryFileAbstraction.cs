// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

namespace Mp3Editor.Services;

internal sealed class TagLibMemoryFileAbstraction(string name, byte[] originalData)
    : TagLib.File.IFileAbstraction
{
    private MemoryStream? _writeStream;

    public string Name { get; } = name;

    public Stream ReadStream => new MemoryStream(originalData, writable: false);

    public Stream WriteStream
    {
        get
        {
            _writeStream ??= new MemoryStream();
            _writeStream.SetLength(0);
            _writeStream.Write(originalData);
            _writeStream.Position = 0;
            return _writeStream;
        }
    }

    public void CloseStream(Stream stream)
    {
        if (!ReferenceEquals(stream, _writeStream))
            stream.Dispose();
    }

    public byte[] GetWrittenData() =>
        _writeStream?.ToArray()
        ?? throw new InvalidOperationException("TagLibSharp did not write the updated file data.");
}
