namespace Mp3Editor.ViewModels;

public class ImageEditorViewModel
{
    public string FileName { get; set; } = "";
    public int CompressionStrength { get; set; } = 50;
    public bool IsPng { get; set; }
    public bool IsHeif { get; set; }
}
