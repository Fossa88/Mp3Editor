// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

using Heic.Net;
using ImageMagick;
using ImageMagick.Formats;

namespace Mp3Editor.Services;

public sealed class ImageCompressionService
{
    private const long MaximumPixelCount = 32_000_000;

    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".heif"] = "image/heif",
        [".heic"] = "image/heic"
    };

    public static bool IsSupportedExtension(string extension) => ContentTypes.ContainsKey(extension);

    public static bool IsHeifExtension(string extension) =>
        extension.Equals(".heif", StringComparison.OrdinalIgnoreCase)
        || extension.Equals(".heic", StringComparison.OrdinalIgnoreCase);

    public void Validate(byte[] data, string extension)
    {
        if (IsHeifExtension(extension))
        {
            _ = DecodeHeif(data);
            return;
        }

        _ = GetMagickImageInfo(data, extension);
    }

    public byte[] Compress(byte[] data, string extension, int strength)
    {
        if (strength is < 0 or > 100)
            throw new ArgumentOutOfRangeException(nameof(strength));

        if (IsHeifExtension(extension))
            return CompressHeif(data, strength);

        var imageInfo = GetMagickImageInfo(data, extension);
        try
        {
            using var image = new MagickImage(data);
            if (imageInfo.Format == MagickFormat.Png)
            {
                var colorCount = GetMaximumColorCount(strength);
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
            }
            else
            {
                image.Quality = (uint)(100 - strength * 9 / 10);
            }

            using var output = new MemoryStream();
            image.Write(output, imageInfo.Format);
            var compressed = output.ToArray();
            return compressed.Length < data.Length ? compressed : data;
        }
        catch (MagickException exception)
        {
            throw new InvalidDataException("The image could not be compressed.", exception);
        }
    }

    public (byte[] Data, string ContentType) CreatePreview(byte[] data, string extension)
    {
        if (IsHeifExtension(extension))
            return CreateHeifPreview(data);

        _ = GetMagickImageInfo(data, extension);
        return (data, ContentTypes[extension]);
    }

    public static string GetCompressedFileName(string fileName) =>
        IsHeifExtension(Path.GetExtension(fileName))
            ? Path.ChangeExtension(fileName, ".jpg")
            : fileName;

    private static MagickImageInfo GetMagickImageInfo(byte[] data, string extension)
    {
        if (!IsSupportedExtension(extension))
            throw new InvalidDataException("This image file extension is not supported.");

        if (IsHeifExtension(extension))
            throw new InvalidOperationException("HEIF images must be read with the HEIF decoder.");

        try
        {
            var imageInfo = new MagickImageInfo(data);
            if (!IsMatchingRasterFormat(extension, imageInfo.Format)
                || (long)imageInfo.Width * imageInfo.Height > MaximumPixelCount)
            {
                throw new InvalidDataException("The image is invalid or exceeds the supported dimensions.");
            }

            return imageInfo;
        }
        catch (MagickException exception)
        {
            throw new InvalidDataException("The image could not be read.", exception);
        }
    }

    private static bool IsMatchingRasterFormat(string extension, MagickFormat format) =>
        extension.ToLowerInvariant() switch
        {
            ".png" => format == MagickFormat.Png,
            ".jpg" or ".jpeg" => format == MagickFormat.Jpeg,
            _ => false
        };

    private static RgbaImage DecodeHeif(byte[] data)
    {
        try
        {
            var document = HeicDocument.Load(
                data,
                new HeicDecodeOptions(maxPixels: (int)MaximumPixelCount));
            var image = document.DecodePrimary();
            if ((long)image.Width * image.Height > MaximumPixelCount)
                throw new InvalidDataException("The image exceeds the supported dimensions.");

            return image;
        }
        catch (Exception exception) when (
            exception is ArgumentException
            or InvalidOperationException
            or NotSupportedException
            or UnsupportedHeicFeatureException
            or OverflowException)
        {
            throw new InvalidDataException("The HEIF image could not be read.", exception);
        }
    }

    private static byte[] CompressHeif(byte[] data, int strength)
    {
        try
        {
            using var image = CreateMagickImage(DecodeHeif(data));
            image.Quality = (uint)(100 - strength * 9 / 10);
            using var output = new MemoryStream();
            image.Write(output, MagickFormat.Jpeg);
            return output.ToArray();
        }
        catch (MagickException exception)
        {
            throw new InvalidDataException("The HEIF image could not be compressed.", exception);
        }
    }

    private static (byte[] Data, string ContentType) CreateHeifPreview(byte[] data)
    {
        try
        {
            using var image = CreateMagickImage(DecodeHeif(data));
            image.Quality = 85;
            using var output = new MemoryStream();
            image.Write(output, MagickFormat.Jpeg);
            return (output.ToArray(), "image/jpeg");
        }
        catch (MagickException exception)
        {
            throw new InvalidDataException("The HEIF image preview could not be created.", exception);
        }
    }

    private static MagickImage CreateMagickImage(RgbaImage rgbaImage)
    {
        var image = new MagickImage();
        image.ReadPixels(
            rgbaImage.Pixels.ToArray(),
            new PixelReadSettings(
                (uint)rgbaImage.Width,
                (uint)rgbaImage.Height,
                StorageType.Char,
                PixelMapping.RGBA));
        return image;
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
