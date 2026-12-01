using System.Diagnostics;

namespace Mp3Editor.Services;

public sealed class FfmpegProcessRunner(ILogger<FfmpegProcessRunner> logger)
{
    private static readonly TimeSpan ProcessTimeout = TimeSpan.FromMinutes(30);

    public async Task RunAsync(
        IReadOnlyCollection<string> arguments,
        string failureMessage,
        CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("The bundled FFmpeg executable is available only on Windows.");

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

            throw new TimeoutException("FFmpeg processing exceeded the 30-minute limit.");
        }

        var errorOutput = await errorOutputTask;
        if (process.ExitCode != 0)
        {
            logger.LogWarning("FFmpeg exited with code {ExitCode}: {ErrorOutput}", process.ExitCode, errorOutput);
            throw new InvalidDataException(failureMessage);
        }
    }
}
