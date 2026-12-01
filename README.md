# Mp3Editor — medium-fidelity prototype (ASP.NET Core MVC, .NET 10)

Authors: Jay, Josh

## Run
```
dotnet watch
```
Opens http://localhost:5170 (use `dotnet run` if you don't need live reload).

## Accounts
The app loads an optional `.env` file from its working directory before reading
configuration. You can also provide these variables through the process
environment. They must point to the MySQL database containing the `users` table:

- `MYSQL_HOST`
- `MYSQL_PORT`
- `MYSQL_USER`
- `MYSQL_PASSWORD`
- `MYSQL_DATABASE`

The table must have `id`, `username`, and `password_hash` columns. Registration
stores an ASP.NET Core password hash; login verifies the hash. Keep database
credentials in environment configuration and out of source control.

## AI details (Gemini)
MP3 and MP4 pages can fill in song details with Gemini. Add these to `.env`:

- `GEMINI_API_KEY` — your Gemini API key (never commit it)
- `GEMINI_MODEL` — optional, defaults to `gemini-3.5-flash-lite`

Without a key the app still works; the "Fill in with AI" box just says AI isn't set up.
Users can turn AI off in Settings ("Fill in details with AI", on by default).

## FFmpeg (MP3 / MP4 compression)
The app looks for FFmpeg in this order:

1. `FFMPEG_PATH` in `.env` (optional, full path to an ffmpeg program)
2. Windows: the `ffmpeg.exe` bundled by the Soenneker.Libraries.FFmpeg package
3. Linux / Azure: `ffmpeg/ffmpeg` next to the app — the GitHub deploy workflow downloads a Linux build there
4. FFmpeg installed on the computer — on a Mac run `brew install ffmpeg`

If none is found, uploads still work and the compress box says FFmpeg isn't installed.

## Compression
MP3s, MP4s and images can be compressed by **Strength** (slider) or to a **Target size** (KB / MB / GB).
It always starts from the original upload, and **Reset to original** undoes it.
Compressing runs in the background (`Services/CompressionJobs.cs`), so there's no time limit:
the page shows a progress bar with a **Stop** button and reloads itself when it's done.

## Flow
Home (Log in / Register) → Log in or Register form (invalid credentials and validation errors are shown)
→ Insert file (Select File pop-up → Upload File → Submit) → MP3 metadata editor, PNG/JPG/HEIF/HEIC image compressor, or MP4 video compressor → Download the result

## Prototype shortcuts
- Uploaded file is kept in memory, so it's gone when the app restarts.
- Uploads are limited to 100 MB. HEIF/HEIC files are decoded with Heic.NET and compressed downloads are converted to JPG.
- The bundled FFmpeg build is GPL-3.0-or-later (including its GPL-enabled H.264 encoder). Review its [license](https://ffmpeg.org/legal.html) and corresponding-source obligations before redistributing the app. The Windows executable is about 232 MB unpacked and is provided by [Soenneker.Libraries.FFmpeg](https://www.nuget.org/packages/Soenneker.Libraries.FFmpeg); its build source is available from [Gyan's FFmpeg builds](https://github.com/GyanD/codexffmpeg).

## Structure
Data flows Model → Controller → ViewModel → View. Views only ever get a ViewModel.
- Models/ — SongFile (the stored file and its details), SongDetails (the details we support)
- Controllers/ — HomeController, AccountController, SongController (map SongFile into ViewModels)
- Services/ — SongStore (in-memory storage), metadata readers/writers (TagLib), compression (FFmpeg, Magick.NET),
  CompressionJobs (background compressing), GeminiService (AI details), MySqlAccountStore (accounts)
- ViewModels/ — one per page, plus CompressSettings (what the compress form sends)
- Views/ — Home, Account/Auth, Song/Upload, Song/Metadata (MP3), Song/ImageEditor, Song/VideoEditor (MP4), Song/Recompile;
  shared parts: Shared/_Layout, Shared/_SettingsDialog, Song/_MediaDetails, Song/_CompressControls
- wwwroot/css/site.css — styling (light and dark)
