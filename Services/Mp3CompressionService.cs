using System.Globalization;

namespace Mp3Editor.Services;

public sealed class Mp3CompressionService(FfmpegProcessRunner ffmpeg, Mp3MetadataService metadataService)
{
    private static readonly int[] SupportedBitrates = [32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];

    public async Task<byte[]> CompressAsync(
        byte[] data,
        string fileName,
        int strength,
        CancellationToken cancellationToken)
    {
        if (strength is < 0 or > 100)
            throw new ArgumentOutOfRangeException(nameof(strength));

        if (strength == 0)
            return data;

        var sourceBitrate = metadataService.ReadAudioBitrate(data, fileName);
        if (sourceBitrate <= 32)
            return data;

        var targetBitrate = GetTargetBitrate(sourceBitrate, strength);
        var directory = Directory.CreateTempSubdirectory("mp3-compress-").FullName;
        var inputPath = Path.Combine(directory, "input.mp3");
        try
        {
            await File.WriteAllBytesAsync(inputPath, data, cancellationToken);
            var outputPath = Path.Combine(directory, "compressed.mp3");
            await ffmpeg.RunAsync(
            [
                "-v", "error",
                "-nostdin",
                "-y",
                "-i", inputPath,
                "-map", "0:a:0",
                "-map", "0:v?",
                "-map_metadata", "0",
                "-c:a", "libmp3lame",
                "-b:a", $"{targetBitrate.ToString(CultureInfo.InvariantCulture)}k",
                "-c:v", "copy",
                "-id3v2_version", "3",
                "-write_id3v1", "1",
                "-f", "mp3",
                outputPath
            ],
            "This MP3 file could not be compressed.",
            cancellationToken);

            return await File.ReadAllBytesAsync(outputPath, cancellationToken);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static int GetTargetBitrate(int sourceBitrate, int strength)
    {
        var desiredBitrate = Math.Max(32, sourceBitrate - (sourceBitrate - 32) * strength / 100);
        return SupportedBitrates.Last(bitrate => bitrate <= desiredBitrate);
    }
}
