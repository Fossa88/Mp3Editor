// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

using System.Globalization;
using TagLib;
using TagLib.Id3v2;
using TagLib.Mpeg4;

namespace Mp3Editor.Services;

// Reads and writes song details in MP3 (ID3v2 tags) and MP4 (Apple/iTunes tags) files.
public sealed class Mp3MetadataService
{
    // MP4 release date box "©day" (TagLib's own BoxType.Day is internal, so build the 4 bytes here)
    private static readonly ByteVector Mp4ReleaseDateBox = new(0xa9, (byte)'d', (byte)'a', (byte)'y');

    public int ReadAudioBitrate(byte[] data, string fileName)
    {
        var abstraction = new TagLibMemoryFileAbstraction(fileName, data);
        using var file = TagLib.File.Create(abstraction);
        return file.Properties.AudioBitrate;
    }

    // Length of the song / video (used to work out the bitrate for a target file size)
    public TimeSpan ReadDuration(byte[] data, string fileName)
    {
        var abstraction = new TagLibMemoryFileAbstraction(fileName, data);
        using var file = TagLib.File.Create(abstraction);
        return file.Properties.Duration;
    }

    public MediaMetadata Read(byte[] data, string fileName)
    {
        var abstraction = new TagLibMemoryFileAbstraction(fileName, data);
        using var file = TagLib.File.Create(abstraction);
        var tag = file.Tag;

        // Full release date if the file has one (MP3: TDRL, or TDRC which most apps use; MP4: ©day),
        // otherwise just the year
        string? releaseDate = null;
        if (file.GetTag(TagTypes.Id3v2, false) is TagLib.Id3v2.Tag id3v2Tag)
            releaseDate = TextInformationFrame.Get(id3v2Tag, "TDRL", false)?.Text.FirstOrDefault()
                ?? TextInformationFrame.Get(id3v2Tag, "TDRC", false)?.Text.FirstOrDefault();
        else if (file.GetTag(TagTypes.Apple, false) is AppleTag appleTag)
            releaseDate = appleTag.GetText(Mp4ReleaseDateBox).FirstOrDefault();

        if (string.IsNullOrWhiteSpace(releaseDate) && tag.Year > 0)
            releaseDate = tag.Year.ToString(CultureInfo.InvariantCulture);

        return new MediaMetadata(
            Clean(tag.Title),
            Clean(tag.FirstPerformer),
            CleanDate(releaseDate),
            Clean(tag.Album),
            Clean(tag.FirstGenre),
            tag.Track > 0 ? tag.Track.ToString(CultureInfo.InvariantCulture) : null,
            Clean(tag.FirstComposer));
    }

    // Writes every detail. An empty value removes that detail from the file.
    public byte[] Write(byte[] data, string fileName, MediaMetadata metadata)
    {
        var abstraction = new TagLibMemoryFileAbstraction(fileName, data);
        using var file = TagLib.File.Create(abstraction);
        var tag = file.Tag;

        tag.Title = Clean(metadata.Title);
        tag.Performers = ToArray(metadata.Artist);
        tag.Album = Clean(metadata.Album);
        tag.Genres = ToArray(metadata.Genre);
        tag.Composers = ToArray(metadata.Composer);
        tag.Track = GetTrack(metadata.TrackNumber);
        tag.Year = GetYear(metadata.ReleaseDate);

        var releaseDate = Clean(metadata.ReleaseDate);
        if (file.GetTag(TagTypes.Id3v2, true) is TagLib.Id3v2.Tag id3v2Tag)        // MP3
        {
            var releaseFrame = TextInformationFrame.Get(id3v2Tag, "TDRL", false);
            if (releaseDate is null)
            {
                if (releaseFrame is not null)
                    id3v2Tag.RemoveFrame(releaseFrame);
            }
            else
            {
                releaseFrame ??= TextInformationFrame.Get(id3v2Tag, "TDRL", true);
                releaseFrame.Text = [releaseDate];
            }
        }
        else if (releaseDate is not null && file.GetTag(TagTypes.Apple, true) is AppleTag appleTag)  // MP4
        {
            appleTag.SetText(Mp4ReleaseDateBox, releaseDate);   // keep the full date, not just the year
        }

        file.Save();
        return abstraction.GetWrittenData();
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string[] ToArray(string? value) => Clean(value) is string text ? [text] : [];

    // "2019-11-29T08:00:00Z" (how iTunes saves dates) -> "2019-11-29"
    private static string? CleanDate(string? value)
    {
        value = Clean(value);
        if (value is { Length: > 10 } && DateTime.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed))
            return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return value;
    }

    // "3" or "3/12" -> 3
    private static uint GetTrack(string? trackNumber)
    {
        var text = Clean(trackNumber)?.Split('/')[0];
        return uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var track) ? track : 0;
    }

    private static uint GetYear(string? releaseDate)
    {
        releaseDate = Clean(releaseDate);
        if (releaseDate is null)
            return 0;

        if (releaseDate.Length == 4 && uint.TryParse(releaseDate, NumberStyles.None, CultureInfo.InvariantCulture, out var year))
            return year;

        return DateTime.TryParse(
            releaseDate,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var parsedDate)
                ? (uint)parsedDate.Year
                : 0;
    }
}
