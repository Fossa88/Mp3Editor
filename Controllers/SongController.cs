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

    public SongController(
        SongStore store,
        Mp3MetadataService metadataService,
        PngMetadataService pngMetadataService,
        ImageCompressionService imageCompressionService,
        VideoCompressionService videoCompressionService,
        Mp3CompressionService mp3CompressionService)
    {
        _store = store;
        _metadataService = metadataService;
        _pngMetadataService = pngMetadataService;
        _imageCompressionService = imageCompressionService;
        _videoCompressionService = videoCompressionService;
        _mp3CompressionService = mp3CompressionService;
    }

    private string? Username => HttpContext.Session.GetString("Username");
    private SongFile? CurrentSong => Username == null ? null : _store.Get(Username);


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
            var metadata = extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase)
                ? _metadataService.Read(data, fileName)
                : extension.Equals(".png", StringComparison.OrdinalIgnoreCase)
                    ? _pngMetadataService.Read(data, fileName)
                    : null;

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
                ReleaseDate = metadata?.ReleaseDate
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
            Fields = BuildFields(song, edit),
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

    public IActionResult VideoEditor(int compressionStrength = 50)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (!IsMp4Extension(Path.GetExtension(song.FileName)))
            return RedirectToAction(nameof(Metadata));

        return View(new VideoEditorViewModel
        {
            FileName = song.FileName,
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

        value = value?.Trim();
        switch (field)
        {
            case "Title": song.Title = value; break;
            case "Artist": song.Artist = value; break;
            case "ReleaseDate": song.ReleaseDate = value; break;
            default: return BadRequest();
        }

        if (Path.GetExtension(song.FileName).Equals(".png", StringComparison.OrdinalIgnoreCase))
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
            ".mp3" => _metadataService.Write(
                song.Data,
                song.FileName,
                song.Title,
                song.Artist,
                song.ReleaseDate),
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
            song.Data = _metadataService.Write(
                compressedData,
                song.FileName,
                song.Title,
                song.Artist,
                song.ReleaseDate);
        }
        catch (InvalidDataException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(nameof(Metadata), new MetadataViewModel
            {
                FileName = song.FileName,
                Fields = BuildFields(song, null),
                CompressionStrength = compressionStrength
            });
        }
        catch (TimeoutException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(nameof(Metadata), new MetadataViewModel
            {
                FileName = song.FileName,
                Fields = BuildFields(song, null),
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
        }
        catch (InvalidDataException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(nameof(VideoEditor), new VideoEditorViewModel
            {
                FileName = song.FileName,
                CompressionStrength = compressionStrength
            });
        }
        catch (TimeoutException exception)
        {
            ModelState.AddModelError(string.Empty, exception.Message);
            return View(nameof(VideoEditor), new VideoEditorViewModel
            {
                FileName = song.FileName,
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

    private static List<FieldViewModel> BuildFields(SongFile song, string? edit)
    {
        FieldViewModel Field(string key, string label, string? value) =>
            new() { Key = key, Label = label, Value = value, IsEditing = key == edit };

        return
        [
            Field("Title", "Song Title", song.Title),
            Field("Artist", "Artist", song.Artist),
            Field("ReleaseDate", "Release Date", song.ReleaseDate)
        ];
    }

    private static bool IsMp4Extension(string extension) =>
        extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase);
}
