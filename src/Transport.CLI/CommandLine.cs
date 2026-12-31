using System.Text;
using System.Text.Json;
using Transport.Persistence;
using Transport.Simulation;

internal sealed class CommandLine
{
    private Session game = Session.Create([]);
    private bool changed;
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
        if (prompt) Console.WriteLine(CommandHelp.Welcome);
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

    private static BuildPoint Point(string x, string y) => new(int.Parse(x), int.Parse(y));

    private void Execute(string[] args)
    {
        // Commands that change the game go to the session as they are.
        string[] whole = args;
        var (low, high) = Session.TakeHeights(ref args);
        BuildPoint First(string x, string y) => Point(x, y) with { Up = low };
        BuildPoint Last(string x, string y) => Point(x, y) with { Up = high };
        var (grid, follow) = Session.TakeSwitches(ref args);
        switch (args)
        {
            case ["help" or "--help" or "-h", ..]: CommandHelp.Print(args[1..], game.Railway); return;
            case [.., "--help" or "-h"]: CommandHelp.Print(args[..^1], game.Railway); return;
            case ["world", "create", ..]:
                game = Session.Create(args[2..]);
                break;
            case ["world", "save", var file]:
                game.Write(file);
                Console.WriteLine($"saved={file}");
                return;
            case ["report", "write", var file]:
                Report.Write(game, file);
                Console.WriteLine($"report={file}");
                return;
            case ["report", "show", var file]:
                foreach (string line in Report.Read(file)) Console.WriteLine(line);
                return;
            case ["world", "load", var path]: game = Session.Read(path); break;
            case ["world", "status"]: Views.Status(game); Views.Rules(game); return;
            case ["simulation", "run", var ticks]: game.Run(long.Parse(ticks)); break;
            case ["track", "preview", var ax, var ay, var bx, var by]:
                Views.Proposal(game.Railway, game.Railway.Preview(First(ax, ay), Last(bx, by), grid, follow));
                Views.Mirrored(game.Railway, Point(ax, ay), follow);
                return;
            case ["track", "preview", "straight", var ax, var ay, var bx, var by]:
                Views.Proposal(game.Railway, game.Railway.PreviewStraight(First(ax, ay), Last(bx, by), grid, follow));
                return;
            case ["track", "preview", "curve", var ax, var ay, var bx, var by, var cx, var cy]:
                Views.Proposal(game.Railway, game.Railway.PreviewCurve(First(ax, ay), Point(bx, by), Last(cx, cy), grid, follow));
                return;
            case ["track", "preview", "beside", var ax, var ay, var bx, var by]:
                Views.Plan(game.Railway, game.Railway.PlanBeside(Point(ax, ay), Point(bx, by)));
                return;
            case ["track", "preview", "double", "straight", var ax, var ay, var bx, var by]:
                Views.Plan(game.Railway, game.Railway.PlanDoubleStraight(First(ax, ay), Last(bx, by), grid, follow));
                return;
            case ["track", "preview", "double", "curve", var ax, var ay, var bx, var by, var cx, var cy]:
                Views.Plan(game.Railway, game.Railway.PlanDoubleCurve(First(ax, ay), Point(bx, by), Last(cx, cy), grid, follow));
                return;
            case ["land", "check", var brush, var x, var y]: Views.LandPlan(game.Railway, game.Railway.PreviewBrush(Session.BrushFrom(brush), Point(x, y))); return;
            case ["land", "check", var brush, var x, var y, var size]: Views.LandPlan(game.Railway, game.Railway.PreviewBrush(Session.BrushFrom(brush), Point(x, y), int.Parse(size))); return;
            case ["land", "show", var x, var y]: Views.Land(game.Railway, Point(x, y)); return;
            case ["track", "preview", "loop", var ax, var ay, var bx, var by]:
                Views.Proposal(game.Railway, game.Railway.PreviewLoop(Point(ax, ay), Point(bx, by)));
                return;
            case ["track", "preview", "loop", var ax, var ay, var bx, var by, var width]:
                Views.Proposal(game.Railway, game.Railway.PreviewLoop(Point(ax, ay), Point(bx, by), int.Parse(width)));
                return;
            case ["track", "preview", "circle", var ax, var ay, var bx, var by]:
                Views.Plan(game.Railway, game.Railway.PlanCircle(Point(ax, ay), Point(bx, by), grid));
                return;
            case ["track", "mirrors", var x, var y]: Views.MirrorsNear(game.Railway, Point(x, y)); return;
            case ["track", "crossings"]: Views.Crossings(game.Railway); return;
            case ["track", "bridges"]: Views.Bridges(game.Railway); return;
            case ["track", "list"]: Views.Tracks(game); return;
            case ["signal", "list"]: Views.Signals(game); return;
            case ["depot", "list"]: Views.Depots(game); return;
            case ["depot", "ends"]: Views.FreeEnds(game.Railway); return;
            case ["train", "list"]: Views.Trains(game); return;
            case ["train", "show", var id]: Views.Train(game, int.Parse(id)); return;
            case ["yard", "list"]: Views.Yards(game); return;
            case ["yard", "check", var x, var y]: Views.YardPlan(game.Railway, game.Railway.PreviewYard(Point(x, y))); return;
            case ["road", "list"]: Views.Roads(game); return;
            case ["place", "list"]: Views.Places(game); return;
            case ["city", "show"]: Views.City(game); return;
            case ["city", "fields"]: Views.CityFields(game); return;
            case ["city", "roads"]: Views.CityRoads(game); return;
            case ["card", "list"]: Views.Cards(game); return;
            case ["card", "check", var card]: Views.CardCheck(game, Session.CardFrom(card), null); return;
            case ["card", "check", var card, var target]: Views.CardCheck(game, Session.CardFrom(card), int.Parse(target)); return;
            case ["cell", "list"]: Views.Cells(game); return;
            case ["engine", "list"]: Views.Engines(game); return;
            case ["track", "check", var x, var y]: Views.Removal(game, game.Railway.PreviewRemoval(Point(x, y))); return;
            case ["track", "check", var ax, var ay, var bx, var by]: Views.Removal(game, game.Railway.PreviewRemoval(Point(ax, ay), Point(bx, by))); return;
            case ["block", "list"]: Views.Blocks(game); return;
            case ["route", "list"]: Views.Routes(game); return;
            case ["route", "show", var id]: Views.RouteData(game, int.Parse(id)); return;
            case ["route", "find", var ax, var ay, var bx, var by]:
                Views.Route(game.Railway.FindRoute(Point(ax, ay), Point(bx, by))); return;
            case ["route", "find", var ax, var ay, var bx, var by, "--towards", var tx, var ty]:
                Views.Route(game.Railway.FindRoute(Point(ax, ay), Point(bx, by), Point(tx, ty))); return;
            case ["map", "buildable"]: Views.Buildable(game, 0, 0, 1280); return;
            case ["map", "buildable", var x, var y, var width]:
                Views.Buildable(game, int.Parse(x), int.Parse(y), int.Parse(width)); return;
            case ["map", "render"]: Views.Map(game, 0, 0, 1280); return;
            case ["map", "render", var x, var y, var width]:
                Views.Map(game, int.Parse(x), int.Parse(y), int.Parse(width)); return;
            default: game.Apply(whole); break;
        }
        changed = true;
        Views.Status(game);
    }
}
