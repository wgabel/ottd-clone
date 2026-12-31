using System;
using System.IO;
using System.Threading.Tasks;
using Transport.Persistence;

// Keeps games in files. Work runs the slow part of reading beside the game.
internal sealed class GameStore(Func<Session> current, Func<Func<Session>, Task<Session>> work, Action<string> tell)
{
    public void Save(string file)
    {
        try
        {
            current().Write(file);
            tell($"Saved {Path.GetFileName(file)}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { tell($"Could not save. {e.Message}"); }
    }

    // Null if the file cannot be read. The current game stays untouched.
    public async Task<Session?> Read(string file)
    {
        try { return await work(() => Session.Read(file)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            tell($"Could not open {Path.GetFileName(file)}. {e.Message}");
            return null;
        }
    }
}
