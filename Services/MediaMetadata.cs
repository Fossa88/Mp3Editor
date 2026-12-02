// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

namespace Mp3Editor.Services;

// Details read from / written to a file. Album and the rest are optional because
// PNGs only have Title / Artist / Release Date.
public sealed record MediaMetadata(
    string? Title,
    string? Artist,
    string? ReleaseDate,
    string? Album = null,
    string? Genre = null,
    string? TrackNumber = null,
    string? Composer = null)
{
    public bool IsEmpty =>
        new[] { Title, Artist, ReleaseDate, Album, Genre, TrackNumber, Composer }.All(string.IsNullOrWhiteSpace);

    // One detail by its key (see SongDetails.All)
    public string? Get(string key) => key switch
    {
        "Title" => Title,
        "Artist" => Artist,
        "ReleaseDate" => ReleaseDate,
        "Album" => Album,
        "Genre" => Genre,
        "TrackNumber" => TrackNumber,
        "Composer" => Composer,
        _ => null
    };
}
