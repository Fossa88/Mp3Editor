namespace Mp3Editor.ViewModels;

public class ImageEditorViewModel
{
    public string FileName { get; set; } = "";
    public CompressControlsViewModel Compress { get; set; } = new();
    public bool IsPng { get; set; }
    public bool IsHeif { get; set; }
}
