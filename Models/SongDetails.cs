// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

namespace Mp3Editor.Models;

// One kind of detail we can read/write in MP3 and MP4 files.
public sealed record SongDetail(string Key, string Label);

// Every detail we support, in the order the cards show up.
// Only details the file actually has are shown; the rest are in the "Add a detail" dropdown.
public static class SongDetails
{
    public static readonly IReadOnlyList<SongDetail> All =
    [
        new("Title", "Song Title"),
        new("Artist", "Artist"),
        new("Album", "Album"),
        new("Genre", "Genre"),
        new("ReleaseDate", "Release Date"),
        new("TrackNumber", "Track Number"),
        new("Composer", "Composer")
    ];

    public static SongDetail? Find(string? key) => All.FirstOrDefault(detail => detail.Key == key);
}
