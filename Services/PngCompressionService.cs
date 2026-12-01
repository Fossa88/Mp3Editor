using ImageMagick;
using ImageMagick.Formats;

namespace Mp3Editor.Services;

public sealed class PngCompressionService
{
    private const long MaximumPixelCount = 32_000_000;

    public byte[] Compress(byte[] data, int strength)
    {
        if (strength is < 0 or > 100)
            throw new ArgumentOutOfRangeException(nameof(strength));

        try
        {
            var imageInfo = new MagickImageInfo(data);
            if (imageInfo.Format != MagickFormat.Png
                || (long)imageInfo.Width * imageInfo.Height > MaximumPixelCount)
            {
                throw new InvalidDataException("The PNG is invalid or exceeds the supported image dimensions.");
            }

            var colorCount = GetMaximumColorCount(strength);
            using var image = new MagickImage(data);
            image.Quantize(new QuantizeSettings
            {
                Colors = (uint)colorCount,
                DitherMethod = DitherMethod.No
            });
            image.Settings.SetDefines(new PngWriteDefines
            {
                ColorType = ColorType.Palette,
                BitDepth = GetBitDepth(colorCount),
                CompressionLevel = 9
            });

            using var output = new MemoryStream();
            image.Write(output, MagickFormat.Png);
            var compressed = output.ToArray();
            return compressed.Length < data.Length ? compressed : data;
        }
        catch (MagickException exception)
        {
            throw new InvalidDataException("The PNG could not be compressed.", exception);
        }
    }

    private static int GetMaximumColorCount(int strength) =>
        Math.Clamp((int)Math.Round(256 * Math.Pow(2, -strength / 12.5)), 2, 256);

    private static uint GetBitDepth(int colorCount) => colorCount switch
    {
        <= 2 => 1,
        <= 4 => 2,
        <= 16 => 4,
        _ => 8
    };
}
