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

## Flow
Home (Log in / Register) → Log in or Register form (invalid credentials and validation errors are shown)
→ Insert file (Select File pop-up → Upload File → Submit) → Metadata page (Song Title / Artist / Release Date, N/A until edited)
→ Edit a field → Recompile → File Recompiled (Download / Back)

## Prototype shortcuts
- Uploaded file is kept in memory, so it's gone when the app restarts.
- MP3 metadata is edited and recompiled; PNG, JPG, and HEIF/HEIC uploads open a separate image editor with a lossy compression slider and download. PNG compression reduces its color palette; JPG and HEIF/HEIC use lower encoding quality at stronger settings. HEIF/HEIC files are decoded with Heic.NET and compressed downloads are converted to JPG.

## Structure
Data flows Model → Controller → ViewModel → View. Views only ever get a ViewModel.
- Models/SongFile.cs — the stored data (includes the file bytes)
- Services/SongStore.cs — in-memory storage
- Controllers/ — HomeController, AccountController, SongController (map SongFile into ViewModels)
- ViewModels/ — LoginViewModel, UploadViewModel, MetadataViewModel (+ FieldViewModel), RecompileViewModel
- Views/ — Home, Account/Auth, Song/Upload, Song/Metadata, Song/ImageEditor, Song/Recompile, Shared/_Layout
- wwwroot/css/site.css — styling
# Mp3Editor
