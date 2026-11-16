# Mp3Editor — medium-fidelity prototype (ASP.NET Core MVC, .NET 8)

Authors: Jay, Josh

## Run
```
dotnet watch
```
Opens http://localhost:5170 (use `dotnet run` if you don't need live reload).

## Flow
Home (Log in / Register) → Log in or Register form (empty fields show "Please enter your information")
→ Insert file (Select File pop-up → Upload File → Submit) → Metadata page (Song Title / Artist / Release Date, N/A until edited)
→ Edit a field → Recompile → File Recompiled (Download / Back)

## Prototype shortcuts
- Any email + password logs in (no real accounts yet).
- Uploaded file is kept in memory, so it's gone when the app restarts.
- Metadata always starts as N/A; Recompile does not write tags into the mp3 yet,
  so Download returns the file as uploaded.

## Structure
Data flows Model → Controller → ViewModel → View. Views only ever get a ViewModel.
- Models/SongFile.cs — the stored data (includes the file bytes)
- Services/SongStore.cs — in-memory storage
- Controllers/ — HomeController, AccountController, SongController (map SongFile into ViewModels)
- ViewModels/ — LoginViewModel, UploadViewModel, MetadataViewModel (+ FieldViewModel), RecompileViewModel
- Views/ — Home, Account/Auth, Song/Upload, Song/Metadata, Song/Recompile, Shared/_Layout
- wwwroot/css/site.css — styling
# Mp3Editor
