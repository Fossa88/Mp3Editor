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
            cancellationToken);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    public async Task<byte[]> CompressAsync(byte[] data, int strength, CancellationToken cancellationToken)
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
                "-crf", crf.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "-pix_fmt", "yuv420p",
                "-c:a", "aac",
                "-b:a", "128k",
                "-movflags", "+faststart",
                "-f", "mp4",
                outputPath
            ],
            "This MP4 video could not be compressed.",
            cancellationToken);

            return await File.ReadAllBytesAsync(outputPath, cancellationToken);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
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
