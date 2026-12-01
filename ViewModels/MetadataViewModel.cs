// Author: Jay, Josh
// I acknowledge that this file was made with the help of claude.

namespace Mp3Editor.ViewModels;

// Only what the metadata page shows: no file bytes, no storage details
public class MetadataViewModel
{
    public string FileName { get; set; } = "";
    public List<FieldViewModel> Fields { get; set; } = [];
    public int CompressionStrength { get; set; } = 50;
}

// One card on the metadata page (Song Title / Artist / Release Date)
public class FieldViewModel
{
    public string Key { get; set; } = "";     // "Title", "Artist", "ReleaseDate"
    public string Label { get; set; } = "";   // card heading
    public string? Value { get; set; }
    public bool IsEditing { get; set; }       // true -> show text box + Save

    public string DisplayValue => string.IsNullOrWhiteSpace(Value) ? "N/A" : Value;
}
