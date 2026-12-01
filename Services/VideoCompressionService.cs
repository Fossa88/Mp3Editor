using System.Diagnostics;

namespace Mp3Editor.Services;

public sealed class VideoCompressionService(ILogger<VideoCompressionService> logger)
{
    private static readonly TimeSpan ProcessTimeout = TimeSpan.FromMinutes(30);

    public async Task ValidateAsync(byte[] data, CancellationToken cancellationToken)
    {
        var (directory, inputPath) = await CreateWorkspaceAsync(data, cancellationToken);
        try
        {
            await RunFfmpegAsync(
            [
                "-v", "error",
                "-nostdin",
                "-i", inputPath,
                "-map", "0:v:0",
                "-frames:v", "1",
                "-f", "null",
                "-"
            ],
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
            await RunFfmpegAsync(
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

    private async Task RunFfmpegAsync(IReadOnlyCollection<string> arguments, CancellationToken cancellationToken)
    {
        var executablePath = Path.Combine(AppContext.BaseDirectory, "Resources", "ffmpeg.exe");
        if (!File.Exists(executablePath))
            throw new FileNotFoundException("The bundled FFmpeg executable was not found.", executablePath);

        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            WorkingDirectory = Path.GetTempPath(),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
            throw new InvalidOperationException("FFmpeg could not be started.");

        var errorOutputTask = process.StandardError.ReadToEndAsync();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ProcessTimeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);

            if (cancellationToken.IsCancellationRequested)
                throw;

            throw new TimeoutException("Video processing exceeded the 30-minute limit.");
        }

        var errorOutput = await errorOutputTask;
        if (process.ExitCode != 0)
        {
            logger.LogWarning("FFmpeg exited with code {ExitCode}: {ErrorOutput}", process.ExitCode, errorOutput);
            throw new InvalidDataException("This file could not be read or compressed as an MP4 video.");
        }
    }
}
