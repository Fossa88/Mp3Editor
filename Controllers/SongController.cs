// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Mp3Editor.Models;
using Mp3Editor.Services;
using Mp3Editor.ViewModels;

namespace Mp3Editor.Controllers;

// Model (SongFile) -> controller -> ViewModel -> view.
// Views never see SongFile directly.
public class SongController : Controller
{
    private const long MaximumUploadSizeBytes = 100L * 1024 * 1024;
    private const long UploadRequestSizeLimitBytes = MaximumUploadSizeBytes + 1024 * 1024;

    // Messages shown on the page after a redirect
    private const string NoticeKey = "DetailsNotice";
    private const string ErrorKey = "DetailsError";
    private const string CompressNoticeKey = "CompressNotice";

    // Compress waits this long before showing the progress bar, so quick jobs (most images) show the result straight away
    private static readonly TimeSpan QuickJobWait = TimeSpan.FromSeconds(1.5);

    // File types we accept, and the content type sent back on Download
    private static readonly Dictionary<string, string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mp3"] = "audio/mpeg",
        [".mp4"] = "video/mp4",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".heif"] = "image/heif",
        [".heic"] = "image/heic"
    };

    private readonly SongStore _store;
    private readonly Mp3MetadataService _metadataService;
    private readonly PngMetadataService _pngMetadataService;
    private readonly ImageCompressionService _imageCompressionService;
    private readonly VideoCompressionService _videoCompressionService;
    private readonly Mp3CompressionService _mp3CompressionService;
    private readonly GeminiService _gemini;
    private readonly CompressionJobs _jobs;

    public SongController(
        SongStore store,
        Mp3MetadataService metadataService,
        PngMetadataService pngMetadataService,
        ImageCompressionService imageCompressionService,
        VideoCompressionService videoCompressionService,
        Mp3CompressionService mp3CompressionService,
        GeminiService gemini,
        CompressionJobs jobs)
    {
        _store = store;
        _metadataService = metadataService;
        _pngMetadataService = pngMetadataService;
        _imageCompressionService = imageCompressionService;
        _videoCompressionService = videoCompressionService;
        _mp3CompressionService = mp3CompressionService;
        _gemini = gemini;
        _jobs = jobs;
    }

    private string? Username => HttpContext.Session.GetString("Username");
    private SongFile? CurrentSong => Username == null ? null : _store.Get(Username);

    // "Fill in details with AI" in Settings (saved in a cookie, on unless turned off)
    private bool IsAiFillOn => Request.Cookies["aiFill"] != "off";

    // UPLOAD

    [HttpGet]
    public IActionResult Upload()
    {
        // validation
        if (Username == null) return RedirectToAction("Login", "Account");
        return View(new UploadViewModel());
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(UploadRequestSizeLimitBytes)]
    public async Task<IActionResult> Upload(UploadViewModel model, CancellationToken cancellationToken)
    {
        // validation ([Required] on File covers "no file picked")
        if (Username == null) return RedirectToAction("Login", "Account");
        if (model.File != null && !AllowedTypes.ContainsKey(Path.GetExtension(model.File.FileName)))
            ModelState.AddModelError(nameof(model.File), UploadViewModel.FileTypesMessage);
        if (model.File?.Length > MaximumUploadSizeBytes)
            ModelState.AddModelError(nameof(model.File), "Files must be 100 MB or smaller.");
        if (!ModelState.IsValid)
            return View(model);

        using var stream = new MemoryStream();
        await model.File!.CopyToAsync(stream, cancellationToken);
        var data = stream.ToArray();
        var fileName = Path.GetFileName(model.File.FileName);

        try
        {
            var metadata = Path.GetExtension(fileName).ToLowerInvariant() switch
            {
                ".mp3" => _metadataService.Read(data, fileName),
                ".png" => _pngMetadataService.Read(data, fileName),
                ".mp4" => TryReadVideoDetails(data, fileName),
                _ => null
            };

            if (IsMp4(fileName))
            {
                try
                {
                    await _videoCompressionService.ValidateAsync(data, cancellationToken);
                }
                catch (FfmpegUnavailableException)
                {
                    // No FFmpeg on this computer: skip this extra check (the compress box explains why it can't run)
                }
            }
            else if (metadata is null)
            {
                _imageCompressionService.Validate(data, Path.GetExtension(fileName));
            }

            _jobs.Stop(Username, forget: true);   // still compressing the last file? Not needed anymore
            _store.Save(Username, new SongFile
            {
                FileName = fileName,
                Data = data,
                OriginalFileName = fileName,
                OriginalData = data,
                Title = metadata?.Title,
                Artist = metadata?.Artist,
                ReleaseDate = metadata?.ReleaseDate,
                Album = metadata?.Album,
                Genre = metadata?.Genre,
                TrackNumber = metadata?.TrackNumber,
                Composer = metadata?.Composer
            });
        }
        catch (TagLib.CorruptFileException)
        {
            ModelState.AddModelError(nameof(model.File), "The selected file is not a readable supported file.");
            return View(model);
        }
        catch (TagLib.UnsupportedFormatException)
        {
            ModelState.AddModelError(nameof(model.File), "The selected file format is not supported.");
            return View(model);
        }
        catch (InvalidDataException)
        {
            ModelState.AddModelError(nameof(model.File), "The selected file is not a valid supported image or MP4 video.");
            return View(model);
        }

        // No details in the file? Let Gemini guess them from the file name (if turned on in Settings)
        if (HasDetailsPage(fileName) && CurrentSong is SongFile uploaded
            && IsAiFillOn && _gemini.IsConfigured && ToMetadata(uploaded).IsEmpty)
            await FillWithAiAsync(uploaded, description: null, isAutomatic: true, cancellationToken);

        return RedirectToAction(PageFor(fileName));
    }

    // PAGES
    // Each file type has its own page; opening the wrong one sends you to the right one.
    // settings only remembers what the compress form had (see CompressSettings).

    // /Song/Metadata?edit=Title turns that card into a text box
    public IActionResult Metadata(string? edit, CompressSettings settings)
    {
        // validation
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (PageFor(song.FileName) != nameof(Metadata)) return RedirectToAction(PageFor(song.FileName));

        return View(new MetadataViewModel
        {
            FileName = song.FileName,
            Details = BuildDetails(song, edit, nameof(Metadata)),
            Compress = BuildCompress(song, settings)
        });
    }

    public IActionResult ImageEditor(CompressSettings settings)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (PageFor(song.FileName) != nameof(ImageEditor)) return RedirectToAction(PageFor(song.FileName));

        return View(new ImageEditorViewModel
        {
            FileName = song.FileName,
            Compress = BuildCompress(song, settings),
            IsPng = IsPng(song.OriginalFileName),
            IsHeif = ImageCompressionService.IsHeifExtension(Path.GetExtension(song.OriginalFileName))
        });
    }

    // /Song/VideoEditor?edit=Album turns that card into a text box
    public IActionResult VideoEditor(string? edit, CompressSettings settings)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (PageFor(song.FileName) != nameof(VideoEditor)) return RedirectToAction(PageFor(song.FileName));

        return View(new VideoEditorViewModel
        {
            FileName = song.FileName,
            Details = BuildDetails(song, edit, nameof(VideoEditor)),
            Compress = BuildCompress(song, settings)
        });
    }

    public IActionResult PreviewImage()
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        var extension = Path.GetExtension(song.FileName);
        if (!ImageCompressionService.IsSupportedExtension(extension))
            return BadRequest();

        Response.Headers.CacheControl = "no-store";
        var preview = _imageCompressionService.CreatePreview(song.Data, extension);
        return File(preview.Data, preview.ContentType);
    }

    public IActionResult PreviewVideo()
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (!IsMp4(song.FileName))
            return BadRequest();

        Response.Headers.CacheControl = "no-store";
        return File(song.Data, "video/mp4", enableRangeProcessing: true);
    }

    // DETAILS (MP3 and MP4)

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Update(string field, string? value)
    {
        // validation
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (!HasDetailsPage(song.FileName) || SongDetails.Find(field) is null)
            return BadRequest();

        value = value?.Trim();
        if (value?.Length > 200)
            value = value[..200];
        if (field == "TrackNumber" && !string.IsNullOrEmpty(value) && !IsWholeNumber(value))
        {
            TempData[ErrorKey] = "Track number must be a whole number, like 3.";
            return RedirectToAction(PageFor(song.FileName), new { edit = field });
        }

        song.SetDetail(field, value);
        song.AiFilledDetails.Remove(field);   // you checked it, so it's not an AI guess anymore

        // MP4s have no Recompile step, so save the change into the video straight away
        if (IsMp4(song.FileName) && !TrySaveVideoDetails(song))
            TempData[ErrorKey] = "That change couldn't be saved into this video.";

        return RedirectToAction(PageFor(song.FileName));
    }

    // "Fill in with AI" button: Gemini fills in details from the description (or the file name)
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AiFill(string? description, CancellationToken cancellationToken)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (!HasDetailsPage(song.FileName))
            return BadRequest();

        if (description?.Length > 500)
            description = description[..500];

        await FillWithAiAsync(song, description, isAutomatic: false, cancellationToken);
        return RedirectToAction(PageFor(song.FileName));
    }

    // Saves the details into the MP3
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Recompile()
    {
        // validation
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (!IsMp3(song.FileName)) return RedirectToAction(PageFor(song.FileName));

        lock (song)   // a compress running in the background might be swapping in its result
        {
            song.Data = _metadataService.Write(song.Data, song.FileName, ToMetadata(song));
        }
        return View(new RecompileViewModel { FileName = song.FileName });
    }

    // COMPRESSION (MP3, images, MP4)
    // Always compresses the original upload, so compressing again doesn't stack up and Reset can undo it.
    // The compressing runs in the background (CompressionJobs), so there's no time limit: the page shows
    // a progress bar, checks CompressStatus every second and reloads when it's done.

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CompressMp3(CompressSettings settings)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (!IsMp3(song.FileName) || !settings.IsValid) return BadRequest();

        return await StartCompressing(song, settings, async (progress, cancellationToken) =>
        {
            var compressed = GetTargetBytes(song, settings) is long targetBytes
                ? await _mp3CompressionService.CompressToSizeAsync(
                    song.OriginalData, song.OriginalFileName, targetBytes, progress, cancellationToken)
                : await _mp3CompressionService.CompressAsync(
                    song.OriginalData, song.OriginalFileName, settings.CompressionStrength, progress, cancellationToken);

            lock (song)
            {
                cancellationToken.ThrowIfCancellationRequested();   // Stop, Reset or a new upload got there first
                song.Data = _metadataService.Write(compressed, song.FileName, ToMetadata(song));
                song.IsCompressed = true;
            }
            return CompressedNotice(song);
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CompressImage(CompressSettings settings)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        var extension = Path.GetExtension(song.OriginalFileName);
        if (!ImageCompressionService.IsSupportedExtension(extension) || !settings.IsValid) return BadRequest();

        // PNGs keep their Title / Artist / Release Date in the compressed file
        byte[] CompressAt(int strength)
        {
            var compressed = _imageCompressionService.Compress(song.OriginalData, extension, strength);
            return IsPng(extension)
                ? _pngMetadataService.Write(compressed, song.OriginalFileName, song.Title, song.Artist, song.ReleaseDate)
                : compressed;
        }

        return await StartCompressing(song, settings, (progress, cancellationToken) =>
        {
            byte[] compressed;
            if (GetTargetBytes(song, settings) is long targetBytes)
            {
                // Try strengths until we find the gentlest one that fits
                var fit = FileSize.FindStrength(CompressAt, targetBytes, progress, cancellationToken);
                compressed = fit.Data ?? throw new TargetSizeException(
                    $"The smallest this image can get is about {FileSize.Format(fit.SmallestBytes)}. Try a bigger size.");
            }
            else
            {
                compressed = CompressAt(settings.CompressionStrength);
            }

            lock (song)
            {
                cancellationToken.ThrowIfCancellationRequested();
                song.Data = compressed;
                song.FileName = ImageCompressionService.GetCompressedFileName(song.OriginalFileName);
                song.IsCompressed = true;
            }
            return Task.FromResult(CompressedNotice(song));
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CompressVideo(CompressSettings settings)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (!IsMp4(song.FileName) || !settings.IsValid) return BadRequest();

        return await StartCompressing(song, settings, async (progress, cancellationToken) =>
        {
            var targetBytes = GetTargetBytes(song, settings);
            var duration = ReadDuration(song);   // for the progress bar, and the bitrate in Target size mode
            var compressed = targetBytes is long bytes
                ? await _videoCompressionService.CompressToSizeAsync(
                    song.OriginalData, bytes, duration, progress, cancellationToken)
                : await _videoCompressionService.CompressAsync(
                    song.OriginalData, settings.CompressionStrength, duration, progress, cancellationToken);

            lock (song)
            {
                cancellationToken.ThrowIfCancellationRequested();
                song.Data = compressed;
                song.IsCompressed = true;

                // Put the details back in case compressing dropped them (or they were edited while it ran)
                if (!ToMetadata(song).IsEmpty)
                    TrySaveVideoDetails(song);
            }
            return CompressedNotice(song);
        });
    }

    // The progress bar asks this every second while compressing
    [HttpGet]
    public IActionResult CompressStatus()
    {
        Response.Headers.CacheControl = "no-store";
        var job = CurrentSong is SongFile song ? _jobs.Get(Username!, song) : null;
        var running = job?.IsRunning == true;
        return Json(new { running, progress = running ? (int)Math.Floor(job!.Progress * 100) : 100 });
    }

    // Stop button while compressing. The file stays as it was before.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelCompression(CompressSettings settings)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));

        if (_jobs.Get(Username!, song) is CompressionJob job)
        {
            _jobs.Stop(Username!);
            await CompressionJobs.WaitAsync(job, TimeSpan.FromSeconds(5));   // FFmpeg usually stops in well under a second
        }
        return RedirectToAction(PageFor(song.FileName), settings.RouteValues);
    }

    // "Reset to original": puts back the file as it was uploaded. Your edited details are kept.
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult ResetCompression(CompressSettings settings)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));

        _jobs.Stop(Username!, forget: true);   // a compress that's still running would undo the reset when it finished
        lock (song)
        {
            song.Data = song.OriginalData;
            song.FileName = song.OriginalFileName;
            song.IsCompressed = false;

            if (IsMp4(song.FileName) && !ToMetadata(song).IsEmpty)
                TrySaveVideoDetails(song);
        }

        TempData[CompressNoticeKey] = $"Back to the original file ({FileSize.Format(song.Data.Length)}).";
        return RedirectToAction(PageFor(song.FileName), settings.RouteValues);
    }

    public IActionResult Download()
    {
        // validation
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));

        var contentType = AllowedTypes.GetValueOrDefault(Path.GetExtension(song.FileName), "application/octet-stream");
        return File(song.Data, contentType, song.FileName);
    }

    // HELPERS

    // The page for this kind of file
    private static string PageFor(string fileName)
    {
        if (IsMp4(fileName))
            return nameof(VideoEditor);
        return ImageCompressionService.IsSupportedExtension(Path.GetExtension(fileName)) ? nameof(ImageEditor) : nameof(Metadata);
    }

    // The compress box: the form as you left it, plus the progress bar or result of a background compress
    private CompressControlsViewModel BuildCompress(SongFile song, CompressSettings settings)
    {
        var (suggestedSize, suggestedUnit) = FileSize.SuggestTarget(song.OriginalData.Length);
        var hasTarget = settings.TargetSize is > 0 && settings.TargetUnit is "KB" or "MB" or "GB";
        var compress = new CompressControlsViewModel
        {
            Strength = Math.Clamp(settings.CompressionStrength, 0, 100),
            IsSizeMode = settings.IsSizeMode,
            TargetSize = hasTarget ? settings.TargetSize!.Value : suggestedSize,
            TargetUnit = hasTarget ? settings.TargetUnit! : suggestedUnit,
            CurrentSize = FileSize.Format(song.Data.Length),
            OriginalSize = FileSize.Format(song.OriginalData.Length),
            IsCompressed = song.IsCompressed,
            Notice = TempData[CompressNoticeKey] as string
        };

        if (Username is string username && _jobs.Get(username, song) is CompressionJob job)
        {
            if (job.IsRunning)
            {
                compress.IsWorking = true;
                compress.ProgressPercent = (int)Math.Floor(job.Progress * 100);
            }
            else
            {
                // Show how it went once, then forget it
                compress.Notice ??= job.Notice;
                compress.Error = job.Error;
                _jobs.Forget(username, job);
            }
        }
        return compress;
    }

    // Starts compressing in the background, then goes back to the page (which shows the progress bar).
    // work runs after this request is over, so it must not use HttpContext, TempData or Session.
    private async Task<IActionResult> StartCompressing(SongFile song, CompressSettings settings,
        Func<IProgress<double>, CancellationToken, Task<string>> work)
    {
        var job = _jobs.Start(Username!, song, work);
        await CompressionJobs.WaitAsync(job, QuickJobWait);
        return RedirectToAction(PageFor(song.FileName), settings.RouteValues);
    }

    // Target size mode: the size to aim for in bytes (null when using the Strength slider)
    private static long? GetTargetBytes(SongFile song, CompressSettings settings)
    {
        if (!settings.IsSizeMode)
            return null;

        var target = FileSize.ToBytes(settings.TargetSize, settings.TargetUnit)
            ?? throw new TargetSizeException("Enter a target size bigger than 0.");
        if (target >= song.OriginalData.Length)
            throw new TargetSizeException(
                $"The original is already {FileSize.Format(song.OriginalData.Length)}, which is under {FileSize.Format(target)}. Pick a smaller size.");
        return target;
    }

    // The message shown in the compress box when it's done
    private static string CompressedNotice(SongFile song)
    {
        var original = song.OriginalData.Length;
        var now = song.Data.Length;
        return now < original
            ? $"Compressed from {FileSize.Format(original)} to {FileSize.Format(now)}. Use Reset to original to undo."
            : $"That setting couldn't make it smaller than the original ({FileSize.Format(original)}).";
    }

    // TimeSpan.Zero if the length can't be read (then there's no percentage, and Target size explains it needs it)
    private TimeSpan ReadDuration(SongFile song)
    {
        try
        {
            return _metadataService.ReadDuration(song.OriginalData, song.OriginalFileName);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return TimeSpan.Zero;
        }
    }

    // Cards for the details the file has, plus the "Add a detail" dropdown for the rest
    private MediaDetailsViewModel BuildDetails(SongFile song, string? edit, string pageAction)
    {
        var editing = SongDetails.Find(edit)?.Key;
        var shown = SongDetails.All
            .Where(detail => !string.IsNullOrWhiteSpace(song.GetDetail(detail.Key)) || detail.Key == editing)
            .ToList();

        return new MediaDetailsViewModel
        {
            PageAction = pageAction,
            Fields = shown.Select(detail => new FieldViewModel
            {
                Key = detail.Key,
                Label = detail.Label,
                Value = song.GetDetail(detail.Key),
                IsEditing = detail.Key == editing,
                IsAiFilled = song.AiFilledDetails.Contains(detail.Key)
            }).ToList(),
            AddableFields = SongDetails.All.Except(shown)
                .Select(detail => new AddableFieldViewModel(detail.Key, detail.Label))
                .ToList(),
            IsAiConfigured = _gemini.IsConfigured,
            Notice = TempData[NoticeKey] as string,
            Error = TempData[ErrorKey] as string
        };
    }

    // Asks Gemini for details and fills in the ones it found. Leaves a message for the page.
    private async Task FillWithAiAsync(SongFile song, string? description, bool isAutomatic, CancellationToken cancellationToken)
    {
        var result = await _gemini.SuggestDetailsAsync(song.FileName, ToMetadata(song), description, cancellationToken);
        if (result.Details is null)
        {
            TempData[ErrorKey] = isAutomatic ? $"This file has no details yet. {result.Error}" : result.Error;
            return;
        }

        var filled = 0;
        foreach (var detail in SongDetails.All)
        {
            var value = result.Details.Get(detail.Key);
            if (string.IsNullOrWhiteSpace(value) || value == song.GetDetail(detail.Key))
                continue;
            song.SetDetail(detail.Key, value);
            song.AiFilledDetails.Add(detail.Key);
            filled++;
        }

        var isVideo = IsMp4(song.FileName);
        if (filled > 0 && isVideo && !TrySaveVideoDetails(song))
        {
            TempData[ErrorKey] = "Gemini filled in some details, but they couldn't be saved into this video.";
            return;
        }

        var checkThem = isVideo ? "Check them before you download." : "Check them, then recompile to save them.";
        var details = filled == 1 ? "1 detail" : $"{filled} details";
        TempData[NoticeKey] = (filled, isAutomatic) switch
        {
            ( > 0, true) => $"This file had no details, so Gemini guessed {details} from the file name. {checkThem}",
            ( > 0, false) => $"Gemini filled in {details}. {checkThem}",
            (_, true) => "Gemini couldn't guess any details from the file name.",
            _ => "Gemini didn't find anything new to fill in. Try adding more to the description, like the title, artist or year."
        };
    }

    private static MediaMetadata ToMetadata(SongFile song) => new(
        song.Title, song.Artist, song.ReleaseDate, song.Album, song.Genre, song.TrackNumber, song.Composer);

    // Some MP4s have tags TagLib can't read. That shouldn't stop the upload, so treat them as "no details".
    private MediaMetadata TryReadVideoDetails(byte[] data, string fileName)
    {
        try
        {
            return _metadataService.Read(data, fileName);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return new MediaMetadata(null, null, null);
        }
    }

    // lock: a compress running in the background might be swapping in its result at the same time
    private bool TrySaveVideoDetails(SongFile song)
    {
        lock (song)
        {
            try
            {
                song.Data = _metadataService.Write(song.Data, song.FileName, ToMetadata(song));
                return true;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                return false;
            }
        }
    }

    // MP3s and MP4s have a details section; images don't
    private static bool HasDetailsPage(string fileName) => IsMp3(fileName) || IsMp4(fileName);

    private static bool IsWholeNumber(string value) =>
        uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    private static bool IsMp3(string fileName) => HasExtension(fileName, ".mp3");
    private static bool IsMp4(string fileName) => HasExtension(fileName, ".mp4");
    private static bool IsPng(string fileName) => HasExtension(fileName, ".png");

    private static bool HasExtension(string fileName, string extension) =>
        Path.GetExtension(fileName).Equals(extension, StringComparison.OrdinalIgnoreCase);
}
