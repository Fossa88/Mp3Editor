// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

using System.Globalization;

namespace Mp3Editor.Services;

public sealed class VideoCompressionService(FfmpegProcessRunner ffmpeg)
{
    public async Task ValidateAsync(byte[] data, CancellationToken cancellationToken)
    {
        var (directory, inputPath) = await CreateWorkspaceAsync(data, cancellationToken);
        try
        {
            await ffmpeg.RunAsync(
            [
                "-v", "error",
                "-nostdin",
                "-i", inputPath,
                "-map", "0:v:0",
                "-frames:v", "1",
                "-f", "null",
                "-"
            ],
            "This file could not be read as an MP4 video.",
            onProgress: null,
            cancellationToken);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    public async Task<byte[]> CompressAsync(
        byte[] data,
        int strength,
        TimeSpan duration,
        IProgress<double> progress,
        CancellationToken cancellationToken)
    {
        if (strength is < 0 or > 100)
            throw new ArgumentOutOfRangeException(nameof(strength));

        var (directory, inputPath) = await CreateWorkspaceAsync(data, cancellationToken);
        try
        {
            var outputPath = Path.Combine(directory, "compressed.mp4");
            var crf = 18 + strength * 22 / 100;
            await ffmpeg.RunAsync(
            [
                "-v", "error",
                "-nostdin",
                "-y",
                "-i", inputPath,
                "-map", "0:v:0",
                "-map", "0:a?",
                "-map_metadata", "0",
                "-c:v", "libx264",
                "-preset", "fast",
                "-crf", crf.ToString(CultureInfo.InvariantCulture),
                "-pix_fmt", "yuv420p",
                "-c:a", "aac",
                "-b:a", "128k",
                "-movflags", "+faststart",
                "-f", "mp4",
                outputPath
            ],
            "This MP4 video could not be compressed.",
            CompressionProgress.Track(progress, duration),
            cancellationToken);

            return await File.ReadAllBytesAsync(outputPath, cancellationToken);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    // Target size: works out a bitrate from the video's length and encodes in two passes
    // (the first pass measures the video, the second hits the bitrate), so the file lands at or under targetBytes.
    public async Task<byte[]> CompressToSizeAsync(
        byte[] data,
        long targetBytes,
        TimeSpan duration,
        IProgress<double> progress,
        CancellationToken cancellationToken)
    {
        const int MinimumVideoKbps = 50;
        var seconds = duration.TotalSeconds;
        if (seconds <= 0)
            throw new InvalidDataException("This video's length couldn't be read, so use Strength instead.");

        var totalKbps = targetBytes * 8 / 1000.0 / seconds * 0.95;   // 5% for the MP4 container
        var audioKbps = totalKbps switch { >= 1000 => 128, >= 400 => 96, >= 160 => 64, _ => 32 };
        var videoKbps = (int)(totalKbps - audioKbps);
        var smallest = FileSize.Format((long)((MinimumVideoKbps + 32) * 1000 / 8.0 * seconds / 0.95));
        var tooSmall = new TargetSizeException($"The smallest this video can get is about {smallest}. Try a bigger size.");
        if (videoKbps < MinimumVideoKbps)
            throw tooSmall;

        var (directory, inputPath) = await CreateWorkspaceAsync(data, cancellationToken);
        try
        {
            // If it comes out a little big, aim lower once and try again
            for (var attempt = 0; attempt < 2 && videoKbps >= MinimumVideoKbps; attempt++)
            {
                var result = await EncodeTwoPassAsync(
                    directory, inputPath, videoKbps, audioKbps,
                    CompressionProgress.Track(progress, duration, 0, 0.5),
                    CompressionProgress.Track(progress, duration, 0.5, 1),
                    cancellationToken);
                if (result.Length <= targetBytes)
                    return result;
                videoKbps = (int)(videoKbps * (targetBytes / (double)result.Length) * 0.95);
            }
            throw tooSmall;
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private async Task<byte[]> EncodeTwoPassAsync(
        string directory, string inputPath, int videoKbps, int audioKbps,
        Action<TimeSpan>? firstPassProgress, Action<TimeSpan>? secondPassProgress, CancellationToken cancellationToken)
    {
        var passLog = Path.Combine(directory, "pass");
        var outputPath = Path.Combine(directory, "sized.mp4");
        var videoBitrate = $"{videoKbps.ToString(CultureInfo.InvariantCulture)}k";
        const string FailureMessage = "This MP4 video could not be compressed.";

        await ffmpeg.RunAsync(
        [
            "-v", "error", "-nostdin", "-y",
            "-i", inputPath,
            "-map", "0:v:0",
            "-c:v", "libx264", "-preset", "fast", "-b:v", videoBitrate,
            "-pass", "1", "-passlogfile", passLog,
            "-pix_fmt", "yuv420p",
            "-an", "-f", "null", "-"
        ],
        FailureMessage,
        firstPassProgress,
        cancellationToken);

        await ffmpeg.RunAsync(
        [
            "-v", "error", "-nostdin", "-y",
            "-i", inputPath,
            "-map", "0:v:0",
            "-map", "0:a?",
            "-map_metadata", "0",
            "-c:v", "libx264", "-preset", "fast", "-b:v", videoBitrate,
            "-pass", "2", "-passlogfile", passLog,
            "-pix_fmt", "yuv420p",
            "-c:a", "aac", "-b:a", $"{audioKbps.ToString(CultureInfo.InvariantCulture)}k",
            "-movflags", "+faststart",
            "-f", "mp4",
            outputPath
        ],
        FailureMessage,
        secondPassProgress,
        cancellationToken);

        return await File.ReadAllBytesAsync(outputPath, cancellationToken);
    }

    private static async Task<(string Directory, string InputPath)> CreateWorkspaceAsync(
        byte[] data,
        CancellationToken cancellationToken)
    {
        var directory = Directory.CreateTempSubdirectory("mp4-compress-").FullName;
        var inputPath = Path.Combine(directory, "input.mp4");
        var inputWritten = false;
        try
        {
            await File.WriteAllBytesAsync(inputPath, data, cancellationToken);
            inputWritten = true;
            return (directory, inputPath);
        }
        finally
        {
            if (!inputWritten)
                Directory.Delete(directory, recursive: true);
        }
    }
}
