// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

namespace Mp3Editor.Models;

public class SongFile
{
    public string FileName { get; set; } = "";
    public byte[] Data { get; set; } = [];

    // The file exactly as uploaded. Compressing always starts from this (so it doesn't stack up),
    // and "Reset to original" puts it back.
    public byte[] OriginalData { get; set; } = [];
    public string OriginalFileName { get; set; } = "";
    public bool IsCompressed { get; set; }

    // Song details (see SongDetails.All). null/empty = the file doesn't have it, so no card is shown.
    public string? Title { get; set; }
    public string? Artist { get; set; }
    public string? ReleaseDate { get; set; }
    public string? Album { get; set; }
    public string? Genre { get; set; }
    public string? TrackNumber { get; set; }
    public string? Composer { get; set; }

    // Details Gemini filled in. They get an "AI" tag until you edit them yourself.
    public HashSet<string> AiFilledDetails { get; } = [];

    public string? GetDetail(string key) => key switch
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

    // An empty value removes the detail
    public void SetDetail(string key, string? value)
    {
        value = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        switch (key)
        {
            case "Title": Title = value; break;
            case "Artist": Artist = value; break;
            case "ReleaseDate": ReleaseDate = value; break;
            case "Album": Album = value; break;
            case "Genre": Genre = value; break;
            case "TrackNumber": TrackNumber = value; break;
            case "Composer": Composer = value; break;
        }
    }
}
