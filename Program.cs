// Author: Jay, Josh
// I acknowledge that this file was made with the help of claude.

using Mp3Editor.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddSession();                 // remembers who is "logged in"
builder.Services.AddSingleton<SongStore>();    // in-memory song storage (resets on restart)

var app = builder.Build();

app.UseStaticFiles();
app.UseRouting();
app.UseSession();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
