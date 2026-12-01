# Mp3Editor — medium-fidelity prototype (ASP.NET Core MVC, .NET 8)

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

## Flow
Home (Log in / Register) → Log in or Register form (invalid credentials and validation errors are shown)
→ Insert file (Select File pop-up → Upload File → Submit) → MP3 metadata editor, PNG/JPG/HEIF/HEIC image compressor, or MP4 video compressor → Download the result

## Prototype shortcuts
- Uploaded file is kept in memory, so it's gone when the app restarts.
- MP3 metadata can be edited, recompiled, or compressed with a bitrate-strength slider; PNG, JPG, HEIF/HEIC, and MP4 uploads open format-specific compression editors. Uploads are limited to 100 MB. MP3 and MP4 compression use the bundled Windows FFmpeg executable. HEIF/HEIC files are decoded with Heic.NET and compressed downloads are converted to JPG.
- The bundled FFmpeg build is GPL-3.0-or-later (including its GPL-enabled H.264 encoder). Review its [license](https://ffmpeg.org/legal.html) and corresponding-source obligations before redistributing the app. The Windows executable is about 232 MB unpacked and is provided by [Soenneker.Libraries.FFmpeg](https://www.nuget.org/packages/Soenneker.Libraries.FFmpeg); its build source is available from [Gyan's FFmpeg builds](https://github.com/GyanD/codexffmpeg).

## Structure
Data flows Model → Controller → ViewModel → View. Views only ever get a ViewModel.
- Models/SongFile.cs — the stored data (includes the file bytes)
- Services/SongStore.cs — in-memory storage
- Controllers/ — HomeController, AccountController, SongController (map SongFile into ViewModels)
- ViewModels/ — LoginViewModel, UploadViewModel, MetadataViewModel (+ FieldViewModel), RecompileViewModel
- Views/ — Home, Account/Auth, Song/Upload, Song/Metadata, Song/ImageEditor, Song/VideoEditor, Song/Recompile, Shared/_Layout
- wwwroot/css/site.css — styling
# Mp3Editor
