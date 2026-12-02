// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

namespace Mp3Editor.ViewModels;

public class ImageEditorViewModel
{
    public string FileName { get; set; } = "";
    public CompressControlsViewModel Compress { get; set; } = new();
    public bool IsPng { get; set; }
    public bool IsHeif { get; set; }
}
