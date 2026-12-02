// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

using System.Globalization;
using TagLib;

namespace Mp3Editor.Services;

public sealed class PngMetadataService
{
    private const string ReleaseDateKeyword = "ReleaseDate";

    public MediaMetadata Read(byte[] data, string fileName)
    {
        var abstraction = new TagLibMemoryFileAbstraction(fileName, data);
        using var file = TagLib.File.Create(abstraction);
        var tag = file.GetTag(TagTypes.Png, false) as TagLib.Png.PngTag;

        var releaseDate = tag?.GetKeyword(ReleaseDateKeyword);
        if (string.IsNullOrWhiteSpace(releaseDate))
            releaseDate = tag?.DateTime?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        return new MediaMetadata(tag?.Title, tag?.Creator, releaseDate);
    }

    public byte[] Write(byte[] data, string fileName, string? title, string? artist, string? releaseDate)
    {
        var abstraction = new TagLibMemoryFileAbstraction(fileName, data);
        using var file = TagLib.File.Create(abstraction);
        var tag = (TagLib.Png.PngTag)file.GetTag(TagTypes.Png, true);

        tag.Title = title?.Trim() ?? string.Empty;
        tag.Creator = artist?.Trim() ?? string.Empty;

        var dateValue = releaseDate?.Trim();
        tag.SetKeyword(ReleaseDateKeyword, dateValue ?? string.Empty);
        tag.DateTime = DateTime.TryParse(
            dateValue,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsedDate)
                ? parsedDate
                : null;

        file.Save();
        return abstraction.GetWrittenData();
    }
}
