namespace Mp3Editor.Services;

// Details read from / written to a file. Album and the rest are optional so the
// PNG service (which only has Title / Artist / Release Date) keeps working as is.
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
}
