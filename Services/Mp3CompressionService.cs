// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

using System.Globalization;

namespace Mp3Editor.Services;

public sealed class Mp3CompressionService(FfmpegProcessRunner ffmpeg, Mp3MetadataService metadataService)
{
    private static readonly int[] SupportedBitrates = [32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];

    public async Task<byte[]> CompressAsync(
        byte[] data,
        string fileName,
        int strength,
        IProgress<double> progress,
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
        var duration = metadataService.ReadDuration(data, fileName);
        return await EncodeAsync(data, targetBitrate, CompressionProgress.Track(progress, duration), cancellationToken);
    }

    // Target size: picks the highest bitrate that keeps the MP3 at or under targetBytes
    public async Task<byte[]> CompressToSizeAsync(
        byte[] data,
        string fileName,
        long targetBytes,
        IProgress<double> progress,
        CancellationToken cancellationToken)
    {
        var duration = metadataService.ReadDuration(data, fileName);
        var seconds = duration.TotalSeconds;
        if (seconds <= 0)
            throw new InvalidDataException("This MP3's length couldn't be read, so use Strength instead.");

        // Tags and cover art aren't audio, so leave room for them
        var sourceBitrate = Math.Max(metadataService.ReadAudioBitrate(data, fileName), 32);
        var audioBytes = (long)(sourceBitrate * 1000 / 8.0 * seconds);
        var extraBytes = Math.Max(0, data.Length - audioBytes);
        var smallest = FileSize.Format((long)(SupportedBitrates[0] * 1000 / 8.0 * seconds) + extraBytes);
        var tooSmall = new TargetSizeException($"The smallest this MP3 can get is about {smallest}. Try a bigger size.");

        var budgetKbps = (targetBytes - extraBytes) * 8 / 1000.0 / seconds * 0.98;   // 2% to spare
        var fits = SupportedBitrates.Where(bitrate => bitrate <= budgetKbps && bitrate <= sourceBitrate).ToList();
        if (fits.Count == 0)
            throw tooSmall;

        // Try the best bitrate that should fit; if it's still a little over, step down once
        foreach (var bitrate in fits.AsEnumerable().Reverse().Take(2))
        {
            var result = await EncodeAsync(data, bitrate, CompressionProgress.Track(progress, duration), cancellationToken);
            if (result.Length <= targetBytes)
                return result;
        }
        throw tooSmall;
    }

    private async Task<byte[]> EncodeAsync(
        byte[] data, int targetBitrate, Action<TimeSpan>? onProgress, CancellationToken cancellationToken)
    {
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
            onProgress,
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
