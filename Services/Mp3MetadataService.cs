using System.Globalization;
using TagLib;
using TagLib.Id3v2;

namespace Mp3Editor.Services;

public sealed record Mp3Metadata(string? Title, string? Artist, string? ReleaseDate);

public sealed class Mp3MetadataService
{
    public Mp3Metadata Read(byte[] data, string fileName)
    {
        var abstraction = new MemoryFileAbstraction(fileName, data);
        using var file = TagLib.File.Create(abstraction);

        var id3v2Tag = file.GetTag(TagTypes.Id3v2, false) as TagLib.Id3v2.Tag;
        var releaseDate = id3v2Tag is null
            ? null
            : TextInformationFrame.Get(id3v2Tag, "TDRL", false)?.Text.FirstOrDefault();

        if (string.IsNullOrWhiteSpace(releaseDate) && file.Tag.Year > 0)
            releaseDate = file.Tag.Year.ToString(CultureInfo.InvariantCulture);

        return new Mp3Metadata(
            file.Tag.Title,
            file.Tag.Performers.FirstOrDefault(),
            releaseDate);
    }

    public byte[] Write(byte[] data, string fileName, string? title, string? artist, string? releaseDate)
    {
        var abstraction = new MemoryFileAbstraction(fileName, data);
        using var file = TagLib.File.Create(abstraction);

        file.Tag.Title = title?.Trim() ?? string.Empty;
        file.Tag.Performers = string.IsNullOrWhiteSpace(artist)
            ? []
            : [artist.Trim()];
        file.Tag.Year = GetYear(releaseDate);

        var id3v2Tag = (TagLib.Id3v2.Tag)file.GetTag(TagTypes.Id3v2, true);
        var releaseFrame = TextInformationFrame.Get(id3v2Tag, "TDRL", false);
        if (string.IsNullOrWhiteSpace(releaseDate))
        {
            if (releaseFrame is not null)
                id3v2Tag.RemoveFrame(releaseFrame);
        }
        else
        {
            releaseFrame ??= TextInformationFrame.Get(id3v2Tag, "TDRL", true);
            releaseFrame.Text = [releaseDate.Trim()];
        }

        file.Save();
        return abstraction.GetWrittenData();
    }

    private static uint GetYear(string? releaseDate)
    {
        if (string.IsNullOrWhiteSpace(releaseDate))
            return 0;

        return DateTime.TryParse(
            releaseDate,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsedDate)
                ? (uint)parsedDate.Year
                : 0;
    }

    private sealed class MemoryFileAbstraction(string name, byte[] originalData) : TagLib.File.IFileAbstraction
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
            ?? throw new InvalidOperationException("TagLibSharp did not write the updated MP3 data.");
    }
}
