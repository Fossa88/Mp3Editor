// Author: Jay, Josh
// I acknowledge that this file was made with the help of claude.

namespace Mp3Editor.Models;

public class SongFile
{
    public string FileName { get; set; } = "";
    public byte[] Data { get; set; } = [];

    // null/empty shows as "N/A" on the metadata page
    public string? Title { get; set; }
    public string? Artist { get; set; }
    public string? ReleaseDate { get; set; }
}
