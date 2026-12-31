using System;
using System.IO;

// Keeps designs in files.
internal sealed class DesignStore(Draft draft, Action<string> tell)
{
    // Writes the design of the player, also while the picture shows the one it is compared with.
    public void Save(string file)
    {
        try
        {
            File.WriteAllText(file, draft.Kind.Write(draft.Design));
            tell($"Saved {Path.GetFileName(file)}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { tell($"Could not save. {e.Message}"); }
    }

    public void Open(string file)
    {
        try
        {
            draft.Use(draft.Kind.Read(File.ReadAllText(file)));
            tell($"Opened {Path.GetFileName(file)}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            tell($"Could not open {Path.GetFileName(file)}. {e.Message}");
        }
    }
}
