// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

namespace Mp3Editor.ViewModels;

// The compress controls shared by the MP3, image and video pages:
// Strength slider or Target size (KB / MB / GB), plus Reset to original
public class CompressControlsViewModel
{
    public int Strength { get; set; } = 50;
    public bool IsSizeMode { get; set; }          // "Target size" picked instead of "Strength"
    public decimal TargetSize { get; set; }
    public string TargetUnit { get; set; } = "MB";
    public string CurrentSize { get; set; } = ""; // e.g. "1.2 MB"
    public string OriginalSize { get; set; } = "";
    public bool IsCompressed { get; set; }        // shows "Reset to original"
    public string? Notice { get; set; }           // e.g. "Compressed from 4.2 MB to 1.1 MB."
    public string? Error { get; set; }            // e.g. "The smallest this video can get is about 2 MB."
    public bool IsWorking { get; set; }           // compressing in the background: show the progress bar + Stop
    public int ProgressPercent { get; set; }      // 0 to 100
}
