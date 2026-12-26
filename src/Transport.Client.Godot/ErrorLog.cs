using Godot;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

// Remembers the errors of this run for reports. Godot calls it from any thread.
internal partial class ErrorLog : Logger
{
    private const int Kept = 20, Longest = 2000;
    private readonly List<string> errors = [];

    public string[] Errors { get { lock (errors) return [.. errors]; } }

    public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType,
        Godot.Collections.Array<ScriptBacktrace> scriptBacktraces)
    {
        if (errorType == (int)ErrorType.Warning) return;
        string trace = string.Concat(scriptBacktraces.Where(b => !b.IsEmpty()).Select(b => "\n" + b.Format()));
        string text = WithoutFolders($"{(rationale == "" ? code : rationale)}\nin {function} ({file}:{line}){trace}");
        if (text.Length > Longest) text = text[..Longest];
        lock (errors) if (errors.Count < Kept && !errors.Contains(text)) errors.Add(text);
    }

    // Folders can contain the name of the player. The name of the file is enough.
    internal static string WithoutFolders(string text) => Folders().Replace(text, "");

    [GeneratedRegex(@"(?<![\w.])(?:[A-Za-z]:[\\/]|[\\/]{1,2}(?=[^\\/\s]))(?:[^\\/\r\n:""<>|]*[\\/])*")]
    private static partial Regex Folders();
}
