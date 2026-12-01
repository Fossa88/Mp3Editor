// Author: Jay, Josh
// I acknowledge that this file was made with the help of claude.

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

    private readonly SongStore _store;
    private readonly Mp3MetadataService _metadataService;
    private readonly PngMetadataService _pngMetadataService;
    private readonly ImageCompressionService _imageCompressionService;
    private readonly VideoCompressionService _videoCompressionService;
    private readonly Mp3CompressionService _mp3CompressionService;
    private readonly GeminiService _gemini;

    // Messages shown above the details after a redirect
    private const string NoticeKey = "DetailsNotice";
    private const string ErrorKey = "DetailsError";

    public SongController(
        SongStore store,
        Mp3MetadataService metadataService,
        PngMetadataService pngMetadataService,
        ImageCompressionService imageCompressionService,
        VideoCompressionService videoCompressionService,
        Mp3CompressionService mp3CompressionService,
        GeminiService gemini)
    {
        _store = store;
        _metadataService = metadataService;
        _pngMetadataService = pngMetadataService;
        _imageCompressionService = imageCompressionService;
        _videoCompressionService = videoCompressionService;
        _mp3CompressionService = mp3CompressionService;
        _gemini = gemini;
    }

    private string? Username => HttpContext.Session.GetString("Username");
    private SongFile? CurrentSong => Username == null ? null : _store.Get(Username);

    // "Fill in details with AI" in Settings (saved in a cookie, on unless turned off)
    private bool IsAiFillOn => Request.Cookies["aiFill"] != "off";


    // File types to accept.
    // Also the content type to send back on Download.
    private static readonly Dictionary<string, string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mp3"] = "audio/mpeg",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".heif"] = "image/heif",
        [".heic"] = "image/heic",
        [".mp4"] = "video/mp4"
    };


    // INSERTING FILE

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
        // validation
        if (Username == null) return RedirectToAction("Login", "Account");

        // validation ([Required] on File covers "no file picked")
        if (model.File != null && !AllowedTypes.ContainsKey(Path.GetExtension(model.File.FileName)))
            ModelState.AddModelError(nameof(model.File), "Please select an MP3, MP4, PNG, JPG, or HEIF image.");
        if (model.File?.Length > MaximumUploadSizeBytes)
            ModelState.AddModelError(nameof(model.File), "Files must be 100 MB or smaller.");

        if (!ModelState.IsValid)
            return View(model);

        using var stream = new MemoryStream();
        await model.File!.CopyToAsync(stream, cancellationToken);

        var fileName = Path.GetFileName(model.File!.FileName);
        var data = stream.ToArray();
        var extension = Path.GetExtension(fileName);

        try
        {
            var metadata = extension.ToLowerInvariant() switch
            {
                ".mp3" => _metadataService.Read(data, fileName),
                ".png" => _pngMetadataService.Read(data, fileName),
                ".mp4" => TryReadVideoDetails(data, fileName),
                _ => null
            };

            if (IsMp4Extension(extension))
                await _videoCompressionService.ValidateAsync(data, cancellationToken);
            else if (metadata is null)
                _imageCompressionService.Validate(data, extension);

            _store.Save(Username, new SongFile
            {
                FileName = fileName,
                Data = data,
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
        if (HasDetailsPage(extension) && CurrentSong is SongFile uploaded
            && IsAiFillOn && _gemini.IsConfigured && ToMetadata(uploaded).IsEmpty)
            await FillWithAiAsync(uploaded, description: null, isAutomatic: true, cancellationToken);

        if (IsMp4Extension(extension))
            return RedirectToAction(nameof(VideoEditor));

        return ImageCompressionService.IsSupportedExtension(extension)
            ? RedirectToAction(nameof(ImageEditor))
            : RedirectToAction(nameof(Metadata));
    }

    // THE METADATA

    // /Song/Metadata?edit=Title turns that card into a text box
    public IActionResult Metadata(string? edit, int compressionStrength = 50)
    {
        // validation
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));

        if (IsMp4Extension(Path.GetExtension(song.FileName)))
            return RedirectToAction(nameof(VideoEditor));
        if (ImageCompressionService.IsSupportedExtension(Path.GetExtension(song.FileName)))
            return RedirectToAction(nameof(ImageEditor));

        var model = new MetadataViewModel
        {
            FileName = song.FileName,
            Details = BuildDetails(song, edit, nameof(Metadata)),
            CompressionStrength = Math.Clamp(compressionStrength, 0, 100)
        };

        return View(model);
    }

    public IActionResult ImageEditor(int compressionStrength = 50)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (IsMp4Extension(Path.GetExtension(song.FileName)))
            return RedirectToAction(nameof(VideoEditor));
        if (!ImageCompressionService.IsSupportedExtension(Path.GetExtension(song.FileName)))
            return RedirectToAction(nameof(Metadata));

        return View(new ImageEditorViewModel
        {
            FileName = song.FileName,
            CompressionStrength = Math.Clamp(compressionStrength, 0, 100),
            IsPng = Path.GetExtension(song.FileName).Equals(".png", StringComparison.OrdinalIgnoreCase),
            IsHeif = ImageCompressionService.IsHeifExtension(Path.GetExtension(song.FileName))
        });
    }

    // /Song/VideoEditor?edit=Album turns that card into a text box
    public IActionResult VideoEditor(string? edit, int compressionStrength = 50)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (!IsMp4Extension(Path.GetExtension(song.FileName)))
            return RedirectToAction(nameof(Metadata));

        return View(new VideoEditorViewModel
        {
            FileName = song.FileName,
            Details = BuildDetails(song, edit, nameof(VideoEditor)),
            CompressionStrength = Math.Clamp(compressionStrength, 0, 100)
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
        if (!IsMp4Extension(Path.GetExtension(song.FileName)))
            return BadRequest();

        Response.Headers.CacheControl = "no-store";
        return File(song.Data, "video/mp4", enableRangeProcessing: true);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Update(string field, string? value)
    {
        // validation
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));

        var extension = Path.GetExtension(song.FileName);
        var isPng = extension.Equals(".png", StringComparison.OrdinalIgnoreCase);

        // PNGs only have Title / Artist / Release Date
        if (SongDetails.Find(field) is null || (isPng && field is not ("Title" or "Artist" or "ReleaseDate")))
            return BadRequest();

        value = value?.Trim();
        if (value?.Length > 200)
            value = value[..200];
        if (field == "TrackNumber" && !string.IsNullOrEmpty(value) && !IsWholeNumber(value))
        {
            TempData[ErrorKey] = "Track number must be a whole number, like 3.";
            return RedirectToAction(DetailsPage(extension), new { edit = field });
        }

        song.SetDetail(field, value);
        song.AiFilledDetails.Remove(field);   // you checked it, so it's not an AI guess anymore

        if (IsMp4Extension(extension))
        {
            // MP4s have no Recompile step, so save the change into the video straight away
            if (!TrySaveVideoDetails(song))
                TempData[ErrorKey] = "That change couldn't be saved into this video.";
            return RedirectToAction(nameof(VideoEditor));
        }

        if (isPng)
        {
            song.Data = _pngMetadataService.Write(
                song.Data,
                song.FileName,
                song.Title,
                song.Artist,
                song.ReleaseDate);
            return RedirectToAction(nameof(ImageEditor));
        }

        return RedirectToAction(nameof(Metadata));
    }

    // "Fill in with AI" button: Gemini fills in details from the description (or the file name)
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AiFill(string? description, CancellationToken cancellationToken)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        var extension = Path.GetExtension(song.FileName);
        if (!HasDetailsPage(extension))
            return BadRequest();

        if (description?.Length > 500)
            description = description[..500];

        await FillWithAiAsync(song, description, isAutomatic: false, cancellationToken);
        return RedirectToAction(DetailsPage(extension));
    }

    //  Recompile & Download

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Recompile()
    {
        // validation
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (IsMp4Extension(Path.GetExtension(song.FileName)))
            return RedirectToAction(nameof(VideoEditor));
        if (!Path.GetExtension(song.FileName).Equals(".mp3", StringComparison.OrdinalIgnoreCase))
            return RedirectToAction(nameof(ImageEditor));

        song.Data = Path.GetExtension(song.FileName).ToLowerInvariant() switch
        {
            ".mp3" => _metadataService.Write(song.Data, song.FileName, ToMetadata(song)),
            ".png" => _pngMetadataService.Write(
                song.Data,
                song.FileName,
                song.Title,
                song.Artist,
                song.ReleaseDate),
            _ => throw new InvalidOperationException("The uploaded file type is not supported.")
        };

        return View(new RecompileViewModel { FileName = song.FileName });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CompressMp3(int compressionStrength, CancellationToken cancellationToken)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (!Path.GetExtension(song.FileName).Equals(".mp3", StringComparison.OrdinalIgnoreCase))
            return BadRequest();
        if (compressionStrength is < 0 or > 100)
            return BadRequest();

        try
        {
            var compressedData = await _mp3CompressionService.CompressAsync(
                song.Data,
                song.FileName,
                compressionStrength,
                cancellationToken);
            song.Data = _metadataService.Write(compressedData, song.FileName, ToMetadata(song));
        }
        catch (InvalidDataException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(nameof(Metadata), new MetadataViewModel
            {
                FileName = song.FileName,
                Details = BuildDetails(song, null, nameof(Metadata)),
                CompressionStrength = compressionStrength
            });
        }
        catch (TimeoutException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(nameof(Metadata), new MetadataViewModel
            {
                FileName = song.FileName,
                Details = BuildDetails(song, null, nameof(Metadata)),
                CompressionStrength = compressionStrength
            });
        }

        return RedirectToAction(nameof(Metadata), new { compressionStrength });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult CompressImage(int compressionStrength)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        var extension = Path.GetExtension(song.FileName);
        if (!ImageCompressionService.IsSupportedExtension(extension))
            return BadRequest();
        if (compressionStrength is < 0 or > 100)
            return BadRequest();

        try
        {
            var compressedData = _imageCompressionService.Compress(song.Data, extension, compressionStrength);
            var updatedData = extension.Equals(".png", StringComparison.OrdinalIgnoreCase)
                ? _pngMetadataService.Write(
                    compressedData,
                    song.FileName,
                    song.Title,
                    song.Artist,
                    song.ReleaseDate)
                : compressedData;
            song.Data = updatedData;
            song.FileName = ImageCompressionService.GetCompressedFileName(song.FileName);
        }
        catch (InvalidDataException)
        {
            ModelState.AddModelError(string.Empty, "This image could not be compressed.");
            return View(nameof(ImageEditor), new ImageEditorViewModel
            {
                FileName = song.FileName,
                CompressionStrength = compressionStrength,
                IsPng = extension.Equals(".png", StringComparison.OrdinalIgnoreCase),
                IsHeif = ImageCompressionService.IsHeifExtension(extension)
            });
        }

        return RedirectToAction(nameof(ImageEditor), new { compressionStrength });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CompressVideo(int compressionStrength, CancellationToken cancellationToken)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (!IsMp4Extension(Path.GetExtension(song.FileName)))
            return BadRequest();
        if (compressionStrength is < 0 or > 100)
            return BadRequest();

        try
        {
            song.Data = await _videoCompressionService.CompressAsync(
                song.Data,
                compressionStrength,
                cancellationToken);

            // Put the details back in case compressing dropped them
            if (!ToMetadata(song).IsEmpty)
                TrySaveVideoDetails(song);
        }
        catch (InvalidDataException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(nameof(VideoEditor), new VideoEditorViewModel
            {
                FileName = song.FileName,
                Details = BuildDetails(song, null, nameof(VideoEditor)),
                CompressionStrength = compressionStrength
            });
        }
        catch (TimeoutException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(nameof(VideoEditor), new VideoEditorViewModel
            {
                FileName = song.FileName,
                Details = BuildDetails(song, null, nameof(VideoEditor)),
                CompressionStrength = compressionStrength
            });
        }

        return RedirectToAction(nameof(VideoEditor), new { compressionStrength });
    }

    public IActionResult Download()
    {
        // validation
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));

        var contentType = AllowedTypes.GetValueOrDefault(Path.GetExtension(song.FileName), "application/octet-stream");
        return File(song.Data, contentType, song.FileName);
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
            var value = GetDetail(result.Details, detail.Key);
            if (string.IsNullOrWhiteSpace(value) || value == song.GetDetail(detail.Key))
                continue;
            song.SetDetail(detail.Key, value);
            song.AiFilledDetails.Add(detail.Key);
            filled++;
        }

        var isVideo = IsMp4Extension(Path.GetExtension(song.FileName));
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

    private static string? GetDetail(MediaMetadata details, string key) => key switch
    {
        "Title" => details.Title,
        "Artist" => details.Artist,
        "ReleaseDate" => details.ReleaseDate,
        "Album" => details.Album,
        "Genre" => details.Genre,
        "TrackNumber" => details.TrackNumber,
        "Composer" => details.Composer,
        _ => null
    };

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

    private bool TrySaveVideoDetails(SongFile song)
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

    // MP3s and MP4s have a details section; images don't
    private static bool HasDetailsPage(string extension) =>
        extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase) || IsMp4Extension(extension);

    private static string DetailsPage(string extension) =>
        IsMp4Extension(extension) ? nameof(VideoEditor) : nameof(Metadata);

    private static bool IsWholeNumber(string value) =>
        uint.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _);

    private static bool IsMp4Extension(string extension) =>
        extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase);
}
