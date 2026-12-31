using Godot;
using System;
using System.IO;
using Transport.Persistence;

// Writes reports, which hold everything needed to look into a problem.
internal sealed class ReportWriter(Func<Session> current, Action<string> tell)
{
    // Returns the path of the file, or null if it could not be written.
    public string? Write(Screen seen)
    {
        string folder = Path.Combine(OS.GetUserDataDir(), "reports"), file = Path.Combine(folder, $"report-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        try
        {
            Directory.CreateDirectory(folder);
            Report.Write(current(), file, seen);
            tell($"Wrote {Path.GetFileName(file)}. Send this file from the folder that opens");
            return file;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { tell($"Could not write the report. {e.Message}"); return null; }
    }
}
