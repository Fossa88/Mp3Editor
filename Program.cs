// Author: Jay, Josh
// I acknowledge that this file was made with the help of claude.

using DotNetEnv;
using Microsoft.AspNetCore.Identity;
using Mp3Editor.Services;

// Keys and database settings live in .env (never pushed to GitHub)
var envFile = Path.Combine(Directory.GetCurrentDirectory(), ".env");
if (File.Exists(envFile))
    Env.Load(envFile);

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddSession();                              // remembers who is logged in
builder.Services.AddSingleton<SongStore>();                 // in-memory song storage (resets on restart)
builder.Services.AddSingleton<Mp3MetadataService>();
builder.Services.AddSingleton<PngMetadataService>();
builder.Services.AddSingleton<ImageCompressionService>();
builder.Services.AddSingleton<FfmpegProcessRunner>();
builder.Services.AddSingleton<Mp3CompressionService>();
builder.Services.AddSingleton<VideoCompressionService>();
builder.Services.AddSingleton<CompressionJobs>();           // compressing runs in the background (no time limit)
builder.Services.AddHttpClient<GeminiService>(client => client.Timeout = TimeSpan.FromSeconds(30));  // AI details
builder.Services.AddScoped<IAccountStore, MySqlAccountStore>();
builder.Services.AddScoped<IPasswordHasher<string>, PasswordHasher<string>>();

var app = builder.Build();

app.UseStaticFiles();
app.UseRouting();
app.UseSession();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
