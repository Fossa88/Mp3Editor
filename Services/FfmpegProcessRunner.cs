// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

using System.Diagnostics;

namespace Mp3Editor.Services;

// Thrown when no FFmpeg can be found. The compress actions catch it and show the message instead of crashing.
public sealed class FfmpegUnavailableException(string message) : Exception(message);

public sealed class FfmpegProcessRunner(ILogger<FfmpegProcessRunner> logger, IConfiguration configuration)
{
    // Compression runs in the background now (see CompressionJobs), so this is only a safety net
    // for a stuck FFmpeg, not a limit anyone should hit
    private static readonly TimeSpan ProcessTimeout = TimeSpan.FromHours(2);
    private static readonly object FindLock = new();
    private static string? _executablePath;

    // onProgress (if given) is told how far into the file FFmpeg has got, about twice a second
    public async Task RunAsync(
        IReadOnlyCollection<string> arguments,
        string failureMessage,
        Action<TimeSpan>? onProgress,
        CancellationToken cancellationToken)
    {
        var executablePath = FindFfmpeg();

        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            WorkingDirectory = Path.GetTempPath(),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = onProgress is not null
        };
        if (onProgress is not null)
        {
            // FFmpeg writes "out_time_us=12345678" lines to stdout while it works
            startInfo.ArgumentList.Add("-progress");
            startInfo.ArgumentList.Add("pipe:1");
            startInfo.ArgumentList.Add("-nostats");
        }
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
            throw new InvalidOperationException("FFmpeg could not be started.");

        var errorOutputTask = process.StandardError.ReadToEndAsync();
        var progressTask = onProgress is null
            ? Task.CompletedTask
            : ReadProgressAsync(process.StandardOutput, onProgress);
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

            throw new TimeoutException("FFmpeg ran for over 2 hours without finishing, so it was stopped.");
        }

        await progressTask;
        var errorOutput = await errorOutputTask;
        if (process.ExitCode != 0)
        {
            logger.LogWarning("FFmpeg exited with code {ExitCode}: {ErrorOutput}", process.ExitCode, errorOutput);
            throw new InvalidDataException(failureMessage);
        }
    }

    private static async Task ReadProgressAsync(StreamReader output, Action<TimeSpan> onProgress)
    {
        while (await output.ReadLineAsync() is { } line)
        {
            // "out_time_us=N/A" shows up before the first frame is done, so skip anything that isn't a number
            if (line.StartsWith("out_time_us=", StringComparison.Ordinal)
                && long.TryParse(line.AsSpan("out_time_us=".Length), out var microseconds)
                && microseconds >= 0)
            {
                onProgress(TimeSpan.FromTicks(microseconds * 10));
            }
        }
    }

    // Where FFmpeg is, checked in this order:
    // 1. FFMPEG_PATH in .env / app settings (if you want to point at a specific one)
    // 2. Windows: the ffmpeg.exe bundled by the Soenneker.Libraries.FFmpeg package
    // 3. Linux (Azure): ffmpeg/ffmpeg next to the app, added by the GitHub deploy workflow
    // 4. Installed on the computer: Mac "brew install ffmpeg", Linux "apt install ffmpeg"
    private string FindFfmpeg()
    {
        lock (FindLock)
        {
            if (_executablePath is not null && File.Exists(_executablePath))
                return _executablePath;

            _executablePath = FromSetting() ?? FromWindowsBundle() ?? FromLinuxBundle() ?? FromInstalled();
            if (_executablePath is not null)
            {
                logger.LogInformation("Using FFmpeg at {Path}", _executablePath);
                return _executablePath;
            }

            logger.LogError("FFmpeg not found. On a Mac run 'brew install ffmpeg', or set FFMPEG_PATH in .env.");
            throw new FfmpegUnavailableException(
                "Audio and video compression isn't available here yet because FFmpeg isn't installed on this server.");
        }
    }

    private string? FromSetting()
    {
        var path = configuration["FFMPEG_PATH"]?.Trim();
        return !string.IsNullOrEmpty(path) && File.Exists(path) ? path : null;
    }

    private static string? FromWindowsBundle()
    {
        if (!OperatingSystem.IsWindows())
            return null;
        var path = Path.Combine(AppContext.BaseDirectory, "Resources", "ffmpeg.exe");
        return File.Exists(path) ? path : null;
    }

    private string? FromLinuxBundle()
    {
        if (OperatingSystem.IsWindows())
            return null;
        var path = Path.Combine(AppContext.BaseDirectory, "ffmpeg", "ffmpeg");
        if (!File.Exists(path))
            return null;

        const UnixFileMode Executable = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

        // GitHub's artifact upload drops the "executable" permission, so put it back
        try
        {
            if ((File.GetUnixFileMode(path) & UnixFileMode.UserExecute) == 0)
                File.SetUnixFileMode(path, Executable);
            return path;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            // Read-only app folder: run a copy from the temp folder instead
            logger.LogInformation(exception, "Copying bundled FFmpeg to the temp folder to make it runnable");
            var copy = Path.Combine(Path.GetTempPath(), "mp3editor-ffmpeg");
            if (!File.Exists(copy) || new FileInfo(copy).Length != new FileInfo(path).Length)
                File.Copy(path, copy, overwrite: true);
            File.SetUnixFileMode(copy, Executable);
            return copy;
        }
    }

    private static string? FromInstalled()
    {
        var name = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
        var folders = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            // Apps started from an IDE on a Mac often miss Homebrew's folder in PATH
            .Concat(["/opt/homebrew/bin", "/usr/local/bin", "/usr/bin"]);

        return folders
            .Select(folder => Path.Combine(folder, name))
            .FirstOrDefault(File.Exists);
    }
}
