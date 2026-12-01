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

    public SongController(SongStore store) => _store = store;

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
        [".wav"] = "audio/wav",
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
            ModelState.AddModelError(nameof(model.File), "Please select an .mp3, .png, .jpg or .wav file");

        if (!ModelState.IsValid)
            return View(model);

        using var stream = new MemoryStream();
        await model.File!.CopyToAsync(stream);

        // New uploads start with no metadata,
        // so every field shows "N/A"
        _store.Save(Username, new SongFile
        {
            FileName = Path.GetFileName(model.File.FileName),
            Data = stream.ToArray()
        });

        return RedirectToAction(nameof(Metadata));
    }

    // THE METADATA

    // /Song/Metadata?edit=Title turns that card into a text box
    public IActionResult Metadata(string? edit)
    {
        // validation
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));

        // Model -> ViewModel: build one card per field
        FieldViewModel Field(string key, string label, string? value) =>
            new() { Key = key, Label = label, Value = value, IsEditing = key == edit };

        var model = new MetadataViewModel
        {
            FileName = song.FileName,
            Fields =
            [
                Field("Title", "Song Title", song.Title),
                Field("Artist", "Artist", song.Artist),
                Field("ReleaseDate", "Release Date", song.ReleaseDate),
            ]
        };

        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Update(string field, string? value)
    {
        // validation
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));

        switch (field)
        {
            case "Title": song.Title = value; break;
            case "Artist": song.Artist = value; break;
            case "ReleaseDate": song.ReleaseDate = value; break;
        }

        return RedirectToAction(nameof(Metadata));
    }

    //  Recompile & Download

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Recompile()
    {
        // validation
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));

        // Prototype: no real tags yet, just shows "File Recompiled"
        return View(new RecompileViewModel { FileName = song.FileName });
    }

    public IActionResult Download()
    {
        // validation
        if (CurrentSong is not SongFile song) return RedirectToAction(nameof(Upload));

        var contentType = AllowedTypes.GetValueOrDefault(Path.GetExtension(song.FileName), "application/octet-stream");
        return File(song.Data, contentType, song.FileName);
    }
}
