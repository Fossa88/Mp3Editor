// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

using System.Collections.Concurrent;
using Mp3Editor.Models;

namespace Mp3Editor.Services;

// One compression for one user, running in the background
public sealed class CompressionJob
{
    public required SongFile Song { get; init; }
    public CancellationTokenSource Cancellation { get; } = new();
    public Task Completion { get; set; } = Task.CompletedTask;
    public volatile bool IsRunning = true;
    public double Progress;            // 0 to 1
    public string? Notice;             // "Compressed from 70 MB to 9 MB." when it's done
    public string? Error;              // shown in the compress box if it failed
}

// Compressing runs in the background so the page never has to wait for it:
// the page asks for progress every second (Song/CompressStatus) and reloads when it's done.
// That way there's no time limit from the browser or from Azure (which cuts requests off after ~4 minutes).
public sealed class CompressionJobs(ILogger<CompressionJobs> logger, IHostApplicationLifetime lifetime)
{
    private const string StoppedMessage = "Compression stopped. The file wasn't changed.";
    private readonly ConcurrentDictionary<string, CompressionJob> _jobs = new();

    // The user's job for this file (null if there isn't one, or it was for a file they've replaced)
    public CompressionJob? Get(string username, SongFile song) =>
        _jobs.TryGetValue(username, out var job) && ReferenceEquals(job.Song, song) ? job : null;

    // A finished job's message is shown once, then forgotten
    public void Forget(string username, CompressionJob job) =>
        _jobs.TryRemove(new KeyValuePair<string, CompressionJob>(username, job));

    // work does the compressing, saves the result into the song and returns the message to show.
    // It runs after the request is over, so it must not use HttpContext, TempData or Session.
    public CompressionJob Start(string username, SongFile song,
        Func<IProgress<double>, CancellationToken, Task<string>> work)
    {
        Stop(username);
        var job = new CompressionJob { Song = song };
        _jobs[username] = job;

        job.Completion = Task.Run(async () =>
        {
            // Stops on the Stop button, or when the app shuts down
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(
                job.Cancellation.Token, lifetime.ApplicationStopping);
            var token = linked.Token;
            try
            {
                job.Notice = await work(new JobProgress(job), token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                job.Notice = StoppedMessage;
            }
            catch (Exception exception) when (exception is InvalidDataException or TimeoutException
                or TargetSizeException or FfmpegUnavailableException)
            {
                job.Error = exception.Message;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Compression failed for {File}", song.FileName);
                job.Error = "Something went wrong while compressing. Try again.";
            }
            finally
            {
                job.Progress = 1;
                job.IsRunning = false;
            }
        });
        return job;
    }

    // Stop button. Also used when a new file is uploaded, Reset is pressed or another compress starts.
    // forget: also drop the job, so it doesn't show a "stopped" message (or keep the old file in memory)
    public void Stop(string username, bool forget = false)
    {
        if (!_jobs.TryGetValue(username, out var job))
            return;
        if (job.IsRunning)
            job.Cancellation.Cancel();
        if (forget)
            Forget(username, job);
    }

    // Waits for the job to finish, but no longer than maxWait
    public static Task WaitAsync(CompressionJob job, TimeSpan maxWait) =>
        Task.WhenAny(job.Completion, Task.Delay(maxWait));

    private sealed class JobProgress(CompressionJob job) : IProgress<double>
    {
        public void Report(double value) => job.Progress = Math.Clamp(value, 0, 1);
    }
}

public static class CompressionProgress
{
    // Turns FFmpeg's "got this far into the file" into a share of the progress bar.
    // from/to are for jobs with more than one FFmpeg run (two-pass video uses 0–0.5 and 0.5–1).
    public static Action<TimeSpan>? Track(IProgress<double> progress, TimeSpan duration, double from = 0, double to = 1)
    {
        if (duration <= TimeSpan.Zero)   // length unknown: no percentage
            return null;
        return done => progress.Report(from + (to - from) * Math.Clamp(done / duration, 0, 1));
    }
}
