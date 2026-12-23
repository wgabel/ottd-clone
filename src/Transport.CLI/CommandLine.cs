using System.Text;
using System.Text.Json;

internal sealed class CommandLine
{
    private Session game = new(12345);
    private bool changed;
    private const string Usage = """
        Transport.CLI [--session FILE] shell | --script FILE | COMMAND
        Use --script - for stdin. Quote paths containing spaces. Distances are metres.
        world create [--seed N] | world status | world save FILE | world load FILE
        track build X Y X2 Y2 | track turnout X Y X2 Y2 | track loop X Y | track undo | track list
        track preview build|turnout X Y X2 Y2 | track preview loop X Y
        route list | route select N | route next
        train dispatch [--pair [--delay-ms N]] | train recall | train list | signal list
        simulation advance MS | map render [CENTER_X CENTER_Y WIDTH] | help | exit
        Legacy snapshots: SEED or --train|--built-train|--branch|--through|--loop|--signals MS
        """;

    private static bool Expected(Exception e) => e is InvalidDataException or IOException or
        UnauthorizedAccessException or FormatException or OverflowException or JsonException or ArgumentException;

    internal static int Run(string[] args)
    {
        try
        {
            var cli = new CommandLine();
            string? file = null;
            if (args is ["--session", var path, ..])
            {
                file = path;
                args = args[2..];
                if (File.Exists(file)) cli.game = Session.Read(file);
            }
            if (args is ["shell"] or [])
                cli.ReadCommands(Console.In, !Console.IsInputRedirected);
            else if (args is ["--script", var script])
            {
                if (script == "-") cli.ReadCommands(Console.In, false);
                else
                {
                    using var reader = File.OpenText(script);
                    cli.ReadCommands(reader, false);
                }
            }
            else cli.Execute(args);
            if (file != null && cli.changed) cli.game.Write(file);
            return 0;
        }
        catch (Exception e) when (Expected(e))
        {
            Console.Error.WriteLine(e.Message);
            return 2;
        }
    }

    private void ReadCommands(TextReader input, bool prompt)
    {
        if (prompt) Console.WriteLine(Usage);
        for (int line = 1; ; line++)
        {
            if (prompt) Console.Write($"rail[{game.Tick}]> ");
            var text = input.ReadLine();
            if (text == null) return;
            try
            {
                var args = Split(text);
                if (args is ["exit"] or ["quit"]) return;
                if (args.Length != 0) Execute(args);
            }
            catch (Exception e) when (Expected(e))
            {
                if (!prompt) throw new InvalidDataException($"line {line}: {e.Message}", e);
                Console.Error.WriteLine(e.Message);
            }
        }
    }

    private static string[] Split(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        bool quoted = false;
        foreach (char c in text)
        {
            if (c == '"') quoted = !quoted;
            else if (!quoted && c == '#' && word.Length == 0) break;
            else if (!quoted && char.IsWhiteSpace(c))
            {
                if (word.Length > 0) words.Add(word.ToString());
                word.Clear();
            }
            else word.Append(c);
        }
        if (quoted) throw new InvalidDataException("Unclosed double quote.");
        if (word.Length > 0) words.Add(word.ToString());
        return words.ToArray();
    }

    private void Execute(string[] args)
    {
        switch (args)
        {
            case ["help" or "--help" or "-h"]: Console.WriteLine(Usage); return;
            case ["world", "create"]:
            case ["world", "create", "--seed", _]:
                game = new Session(args.Length == 4 ? uint.Parse(args[3]) : 12345);
                break;
            case ["world", "save", var file]:
                game.Write(file);
                Console.WriteLine($"saved={file}");
                return;
            case ["world", "load", var path]: game = Session.Read(path); break;
            case ["world", "status"]: Views.Status(game); return;
            case ["simulation", "advance", var ms]: game.Advance(long.Parse(ms)); break;
            case ["track", "preview", "build" or "turnout", var ax, var ay, var bx, var by]:
                Views.Proposal(game.Tracks.Preview(new(int.Parse(ax), int.Parse(ay)),
                    new(int.Parse(bx), int.Parse(by)), args[2] == "turnout"));
                return;
            case ["track", "preview", "loop", var lx, var ly]:
                Views.Proposal(game.Tracks.PreviewLoop(new(int.Parse(lx), int.Parse(ly))));
                return;
            case ["track", "list"]: Views.Tracks(game); return;
            case ["route", "list"]: Views.Routes(game); return;
            case ["train", "list"]: Views.Trains(game); return;
            case ["signal", "list"]: Views.Signals(game); return;
            case ["map", "render"]: Views.Map(game, 0, 0, 1280); return;
            case ["map", "render", var x, var y, var width]:
                Views.Map(game, int.Parse(x), int.Parse(y), int.Parse(width)); return;
            default: game.Apply(args); break;
        }
        changed = true;
        Views.Status(game);
    }
}
