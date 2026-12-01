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
    private readonly SongStore _store;
    private readonly Mp3MetadataService _metadataService;
    private readonly PngMetadataService _pngMetadataService;
    private readonly PngCompressionService _pngCompressionService;

    public SongController(
        SongStore store,
        Mp3MetadataService metadataService,
        PngMetadataService pngMetadataService,
        PngCompressionService pngCompressionService)
    {
        _store = store;
        _metadataService = metadataService;
        _pngMetadataService = pngMetadataService;
        _pngCompressionService = pngCompressionService;
    }

    private string? Username => HttpContext.Session.GetString("Username");
    private SongFile? CurrentSong => Username == null ? null : _store.Get(Username);


    // File types to accept.
    // Also the content type to send back on Download.
    private static readonly Dictionary<string, string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".mp3"] = "audio/mpeg",
        [".png"] = "image/png"
    };


    // INSERTING FILE

    [HttpGet]
    public IActionResult Upload()
    {
        // validation
        if (Username == null) return RedirectToAction("Login", "Account");
        return View(new UploadViewModel());
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Upload(UploadViewModel model)
    {
        // validation
        if (Username == null) return RedirectToAction("Login", "Account");

        // validation ([Required] on File covers "no file picked")
        if (model.File != null && !AllowedTypes.ContainsKey(Path.GetExtension(model.File.FileName)))
            ModelState.AddModelError(nameof(model.File), "Please select an .mp3 or .png file");

        if (!ModelState.IsValid)
            return View(model);

        using var stream = new MemoryStream();
        await model.File!.CopyToAsync(stream);

        var fileName = Path.GetFileName(model.File!.FileName);
        var data = stream.ToArray();

        try
        {
            var metadata = Path.GetExtension(fileName).Equals(".png", StringComparison.OrdinalIgnoreCase)
                ? _pngMetadataService.Read(data, fileName)
                : _metadataService.Read(data, fileName);
            _store.Save(Username, new SongFile
            {
                FileName = fileName,
                Data = data,
                Title = metadata.Title,
                Artist = metadata.Artist,
                ReleaseDate = metadata.ReleaseDate
            });
        }
        catch (TagLib.CorruptFileException)
        {
            ModelState.AddModelError(nameof(model.File), "The selected file is not a readable MP3 or PNG.");
            return View(model);
        }
        catch (TagLib.UnsupportedFormatException)
        {
            ModelState.AddModelError(nameof(model.File), "The selected file format is not supported.");
            return View(model);
        }

        return Path.GetExtension(fileName).Equals(".png", StringComparison.OrdinalIgnoreCase)
            ? RedirectToAction(nameof(PngEditor))
            : RedirectToAction(nameof(Metadata));
    }

    // THE METADATA

    // /Song/Metadata?edit=Title turns that card into a text box
    public IActionResult Metadata(string? edit)
    {
        // validation
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));

        if (Path.GetExtension(song.FileName).Equals(".png", StringComparison.OrdinalIgnoreCase))
            return RedirectToAction(nameof(PngEditor));

        var model = new MetadataViewModel
        {
            FileName = song.FileName,
            Fields = BuildFields(song, edit)
        };

        return View(model);
    }

    public IActionResult PngEditor(int compressionEffort = 50)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (!Path.GetExtension(song.FileName).Equals(".png", StringComparison.OrdinalIgnoreCase))
            return RedirectToAction(nameof(Metadata));

        return View(new PngEditorViewModel
        {
            FileName = song.FileName,
            CompressionEffort = Math.Clamp(compressionEffort, 0, 100)
        });
    }

    public IActionResult PreviewPng()
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (!Path.GetExtension(song.FileName).Equals(".png", StringComparison.OrdinalIgnoreCase))
            return BadRequest();

        Response.Headers.CacheControl = "no-store";
        return File(song.Data, "image/png");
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
            return RedirectToAction(nameof(PngEditor));
        }

        return RedirectToAction(nameof(Metadata));
    }

    //  Recompile & Download

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Recompile()
    {
        // validation
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (!Path.GetExtension(song.FileName).Equals(".mp3", StringComparison.OrdinalIgnoreCase))
            return RedirectToAction(nameof(PngEditor));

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
    public IActionResult CompressPng(int compressionEffort)
    {
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));
        if (!Path.GetExtension(song.FileName).Equals(".png", StringComparison.OrdinalIgnoreCase))
            return BadRequest();
        if (compressionEffort is < 0 or > 100)
            return BadRequest();

        try
        {
            var compressedData = _pngCompressionService.Compress(song.Data, compressionEffort);
            song.Data = _pngMetadataService.Write(
                compressedData,
                song.FileName,
                song.Title,
                song.Artist,
                song.ReleaseDate);
        }
        catch (InvalidDataException)
        {
            ModelState.AddModelError(string.Empty, "This PNG could not be compressed.");
            return View(nameof(PngEditor), new PngEditorViewModel
            {
                FileName = song.FileName,
                CompressionEffort = compressionEffort
            });
        }

        return RedirectToAction(nameof(PngEditor), new { compressionEffort });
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
}
