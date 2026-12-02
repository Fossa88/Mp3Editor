// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

using System.Globalization;

namespace Mp3Editor.Services;

// A problem with the Target size (too small to reach, already under it, not a number). The message is shown to the user.
public sealed class TargetSizeException(string message) : Exception(message);

// Result of searching for the gentlest image strength that fits a target size.
// Data is null when even 100% strength is too big (SmallestBytes says how small it can get).
public sealed record StrengthFit(byte[]? Data, long SmallestBytes);

public static class FileSize
{
    // 1 MB = 1,000,000 bytes (like Finder on a Mac), so "at most 5 MB" also fits sites that use 1 MB = 1,048,576
    private const decimal Kilobyte = 1_000m;
    private const decimal Megabyte = 1_000_000m;
    private const decimal Gigabyte = 1_000_000_000m;

    public static long? ToBytes(decimal? amount, string? unit)
    {
        if (amount is null or <= 0)
            return null;

        var multiplier = unit?.ToUpperInvariant() switch
        {
            "KB" => Kilobyte,
            "GB" => Gigabyte,
            _ => Megabyte
        };
        var bytes = amount.Value * multiplier;
        return bytes >= long.MaxValue ? long.MaxValue : Math.Max(1, (long)Math.Floor(bytes));
    }

    public static string Format(long bytes) => bytes switch
    {
        >= 1_000_000_000 => (bytes / 1e9).ToString("0.##", CultureInfo.InvariantCulture) + " GB",
        >= 1_000_000 => (bytes / 1e6).ToString("0.#", CultureInfo.InvariantCulture) + " MB",
        >= 1_000 => (bytes / 1e3).ToString("0", CultureInfo.InvariantCulture) + " KB",
        _ => bytes.ToString(CultureInfo.InvariantCulture) + " bytes"
    };

    // Starting value for the "Target size" box: about half the current size, in a sensible unit
    public static (decimal Amount, string Unit) SuggestTarget(long currentBytes)
    {
        var half = currentBytes / 2m;
        if (half >= Gigabyte)
            return (Math.Round(half / Gigabyte, 1), "GB");
        if (half >= Megabyte)
            return (Math.Round(half / Megabyte, 1), "MB");
        return (Math.Max(1, Math.Round(half / Kilobyte)), "KB");
    }

    // Images: tries strengths (binary search, about 8 tries) to find the gentlest one that fits
    public static StrengthFit FindStrength(
        Func<int, byte[]> compress,
        long targetBytes,
        IProgress<double> progress,
        CancellationToken cancellationToken)
    {
        const double Tries = 8;
        var tried = 0;
        var strongest = compress(100);
        progress.Report(++tried / Tries);
        if (strongest.Length > targetBytes)
            return new StrengthFit(null, strongest.Length);

        byte[] best = strongest;
        int low = 0, high = 100;
        while (low < high)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress.Report(Math.Min(++tried / Tries, 0.95));
            var middle = (low + high) / 2;
            var result = compress(middle);
            if (result.Length <= targetBytes)
            {
                best = result;
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }
        return new StrengthFit(best, strongest.Length);
    }
}
