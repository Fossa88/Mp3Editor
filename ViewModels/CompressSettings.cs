// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

namespace Mp3Editor.ViewModels;

// What the compress form sends in: the Strength slider or a Target size.
// It's put back in the address after compressing, so the form remembers what you picked.
public class CompressSettings
{
    public int CompressionStrength { get; set; } = 50;   // 0 to 100
    public string? Mode { get; set; }                     // "strength" or "size"
    public decimal? TargetSize { get; set; }
    public string? TargetUnit { get; set; }               // "KB", "MB" or "GB"

    public bool IsSizeMode => Mode == "size";
    public bool IsValid => CompressionStrength is >= 0 and <= 100;

    public object RouteValues => new
    {
        compressionStrength = CompressionStrength,
        mode = Mode,
        targetSize = TargetSize,
        targetUnit = TargetUnit
    };
}
