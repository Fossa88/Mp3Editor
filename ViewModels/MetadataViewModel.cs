// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

namespace Mp3Editor.ViewModels;

// Only what the MP3 page shows: no file bytes, no storage details
public class MetadataViewModel
{
    public string FileName { get; set; } = "";
    public MediaDetailsViewModel Details { get; set; } = new();
    public CompressControlsViewModel Compress { get; set; } = new();
}

// The details section (cards + "Add a detail" + "Fill in with AI"), shared by the MP3 and MP4 pages
public class MediaDetailsViewModel
{
    public string PageAction { get; set; } = "Metadata";   // page the Edit / Add / Cancel links go back to
    public List<FieldViewModel> Fields { get; set; } = [];  // only details the file has (or the one being added)
    public List<AddableFieldViewModel> AddableFields { get; set; } = [];  // the "Add a detail" dropdown
    public bool IsAiConfigured { get; set; }                // false when GEMINI_API_KEY is missing
    public string? Notice { get; set; }                     // e.g. "Gemini filled in 4 details..."
    public string? Error { get; set; }
}

// One card on the details section (Song Title, Artist, Album, ...)
public class FieldViewModel
{
    public string Key { get; set; } = "";     // "Title", "Artist", "Album", ...
    public string Label { get; set; } = "";   // card heading
    public string? Value { get; set; }
    public bool IsEditing { get; set; }       // true -> show text box + Save
    public bool IsAiFilled { get; set; }      // true -> show the "AI" tag

    public string DisplayValue => string.IsNullOrWhiteSpace(Value) ? "N/A" : Value;
}

public record AddableFieldViewModel(string Key, string Label);
