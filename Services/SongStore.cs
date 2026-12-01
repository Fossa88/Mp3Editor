// Author: Jay, Josh
// I acknowledge that this file was made with the help of claude.

using System.Collections.Concurrent;
using Mp3Editor.Models;

namespace Mp3Editor.Services;

// Keeps one uploaded song per user (keyed by username) in memory.
public class SongStore
{
    private readonly ConcurrentDictionary<string, SongFile> _songs = new();

    public SongFile? Get(string username) => _songs.TryGetValue(username, out var song) ? song : null;

    public void Save(string username, SongFile song) => _songs[username] = song;
}
