namespace Mp3Editor.ViewModels;

public class VideoEditorViewModel
{
    public string FileName { get; set; } = "";
    public MediaDetailsViewModel Details { get; set; } = new();
    public int CompressionStrength { get; set; } = 50;
}
