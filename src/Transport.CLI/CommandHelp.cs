using Transport.Simulation;
using Transport.World;

internal static class CommandHelp
{
    internal const string Welcome = "Type help for all commands, help track for a group, or help train dispatch for details.";
    private const string Time = "MS is the elapsed time in whole milliseconds, starting at zero.";
    private const string Seed = "SEED ranges from 0 to 4294967295. Default 12345.";
    private const string Points = "X Y is the start and X2 Y2 is the destination, in whole metres.";

    private static readonly RailScenario Defaults = new();
    private record Entry(string Name, string Usage, string Details, string? Example = null);
    private static (string Group, Entry[] Commands)[] Catalog(TrackBuilder builder) =>
    [
        ("Starting the CLI", [
            new("shell", "", "Open an interactive session. Time advances only on command.", "--session demo.rail.json shell"),
            new("--session", "FILE [COMMAND]", "Open a JSON session or create one. Put this option first.\nOmit COMMAND for the shell. Changes save on successful exit.", "--session demo.rail.json train list"),
            new("--script", "FILE", "Read one command per line. Use - for standard input and # for comments.\nOn error, stop and report the line number.", "--script examples/signals.rail"),
            new("help", "[TOPIC]", "List commands or describe a group or command. Aliases are --help and -h.", "help track preview loop"),
            new("exit", "", "End the shell or script. Alias quit. Save first unless using --session.")
        ]),
        ("World and saves", [
            new("world create", "[--seed SEED] [OPTIONS]", "Reset the world and clock. " + Seed +
                "\n--width M, --height M set centered extents independently. Omit for open axes." +
                "\n--pine-crossing adds the timber railway and its forest. Default is an empty network." +
                $"\n--min-track M ({Defaults.MinTrack}), --min-radius M ({Defaults.MinRadius}), --snap M ({Defaults.Snap}), --clearance M ({Defaults.Clearance})." +
                $"\n--junction-lead M ({Defaults.JunctionLead}), --loop-straight M ({Defaults.LoopStraight}, extended for train clearance)." +
                $"\n--cars N ({Defaults.Cars}), --speed-mps N ({Defaults.SpeedMps}), --dwell-ms N ({Defaults.DwellMs}). Positive integers, snap and dwell may be zero.", "world create --seed 12345"),
            new("world status", "", "Show seed, elapsed milliseconds, track and route counts, selected route, length in mm and active scenario rules."),
            new("world save", "FILE", "Write the session to a JSON path, replacing an existing file.", "world save \"my railway.json\""),
            new("world load", "FILE", "Replace the session with the saved world and clock from FILE.", "world load \"my railway.json\"")
        ]),
        ("Construction", [
            new("track build", "X Y X2 Y2", Points + $"\nSnap within {builder.Rules.Snap} m of an open end. Minimum length {builder.Rules.MinTrack} m, radius {builder.Rules.MinRadius} m.", "track build -180 200 180 200"),
            new("track turnout", "X Y X2 Y2", Points + $"\nStart on a main straight at least {builder.Rules.MinTrack} m from a segment end.\nDiverge by {builder.Rules.TrackSpacing} m or more within {builder.Rules.JunctionLead} m. Recall trains first.", "track turnout 0 200 40 220"),
            new("track loop", "X Y", $"Pick a point on a main straight at least {builder.MinimumLoopMm / 1000d:g} m long.\nThe loop is centered on that segment. Offset the point slightly to pick a side.", "track loop 0 202"),
            new("track preview build", "X Y X2 Y2", "Check a build from X Y to X2 Y2 without placing track.", "track preview build -180 200 180 200"),
            new("track preview turnout", "X Y X2 Y2", "Check a branch from X Y to X2 Y2 without changing the route.", "track preview turnout 0 200 40 220"),
            new("track preview loop", "X Y", "Check loop placement near X Y without committing it.", "track preview loop 0 202"),
            new("track list", "", "List player-built segments with endpoints, length in mm and span count."),
            new("track undo", "", "Remove the latest construction edit. Recall trains if the track is protected.")
        ]),
        ("Routes", [
            new("route list", "", "Show numbered routes, type, selection and length in mm."),
            new("route select", "N", "Select route N from route list. Numbers start at 1. Recall trains first.", "route select 1"),
            new("route next", "", "Cycle to the next route. Requires at least two routes and no player trains running.")
        ]),
        ("Trains, signals and time", [
            new("train dispatch", "[--pair [--delay-ms N]]", $"Run one train on the selected route (at least {builder.Rules.MinimumRouteMm / 1000d:g} m).\n--pair runs opposing trains on a selected loop on a standalone straight.\n--delay-ms adds N milliseconds to each blue departure (0 to 2147483647, default 0).", "train dispatch --pair --delay-ms 8000"),
            new("train add", "[--at start|end] [--delay-ms N]", "Add a numbered train to the selected line, entering at its start (default) or end." +
                "\nTrains run back and forth, reserve track up to their next stop and wait when another train holds it." +
                "\nWith K passing loops a line takes 2K + 1 trains, or one without a loop. A queued train enters when its terminal is free." +
                $"\nLeave a train length ({2 * builder.Rules.HalfTrainMm / 1000d:g} m) between each end and its nearest loop. Branches are not supported." +
                "\n--delay-ms adds N milliseconds before each departure (0 to 2147483647, default 0)." +
                "\nA line cannot be edited while its trains run. Cannot be combined with train dispatch.", "train add --at end"),
            new("train remove", "N", "Remove train N from train list and free its track. Numbers are not reused.", "train remove 2"),
            new("block list", "", "Show each track section on lines used by numbered trains, its length in mm and the train holding it."),
            new("train recall", "", "Recall all player trains. The timber shuttle keeps running if present."),
            new("train list", "", "Show positions in metres, speed in mm/s, terminal, waiting state and time to next change.\nNumbered trains also show trips and the reason for a wait. next_ms=unknown means it depends on another train."),
            new("signal list", "", "Show STOP or CLEAR for each loop exit during paired service or for numbered trains."),
            new("simulation advance", "MS", "Advance by MS nonnegative whole milliseconds. Use 1000 for one second.\nThe resulting tick must fit a signed 64-bit integer.\nNumbered trains are simulated every millisecond, so long intervals and loading long sessions take time.", "simulation advance 18000")
        ]),
        ("Map", [
            new("map render", "[CENTER_X CENTER_Y WIDTH]", "Draw the default view or supply all three values in metres.\nCENTER_X and CENTER_Y select the center. WIDTH must be positive. Above 4000 m trees are omitted.\nDefault view is 0 0 1280.", "map render 0 210 420")
        ]),
        ("Standalone snapshots (outside the shell)", [
            new("SEED", "", "Print terrain before, during and after railway clearance. " + Seed, "12345"),
            new("--train", "MS", "Inspect the original timber shuttle. " + Time, "--train 9000"),
            new("--built-train", "MS", "Inspect the predefined curved route. " + Time, "--built-train 1500"),
            new("--branch", "MS", "Inspect the turnout demo on its branch. " + Time, "--branch 4700"),
            new("--through", "MS", "Inspect the turnout demo on its main line. " + Time, "--through 4700"),
            new("--loop", "MS", "Inspect both trains on the passing loop. " + Time, "--loop 15000"),
            new("--signals", "MS", "Inspect the loop with blue delayed eight seconds. " + Time, "--signals 18000")
        ])
    ];

    internal static void Print(string[] words, TrackBuilder builder)
    {
        string topic = string.Join(' ', words) switch
        {
            "quit" => "exit",
            "-h" or "--help" => "help",
            "--seed" => "world create",
            "--pair" or "--delay-ms" => "train dispatch",
            var name => name
        };
        bool all = topic.Length == 0;
        if (all)
        {
            Console.WriteLine("Transport.CLI [--session FILE] shell | --script FILE | COMMAND");
            Console.WriteLine(Welcome);
            Console.WriteLine("Uppercase words are parameters. Brackets mean optional. Double-quote paths with spaces.");
        }
        bool found = false;
        foreach (var (group, commands) in Catalog(builder))
        {
            bool heading = true;
            foreach (var entry in commands)
            {
                if (!all && !entry.Name.Equals(topic, StringComparison.OrdinalIgnoreCase) &&
                    !entry.Name.StartsWith(topic + " ", StringComparison.OrdinalIgnoreCase)) continue;
                if (heading)
                {
                    if (all) Console.WriteLine($"\n{group}");
                    if (group is "Construction" or "Map")
                        Console.WriteLine("  Whole metres. Use world status for active construction bounds. Map views are independent.");
                    heading = false;
                }
                found = true;
                Console.WriteLine("  " + (entry.Name + " " + entry.Usage).TrimEnd());
                foreach (var line in entry.Details.Split('\n')) Console.WriteLine("    " + line);
                if (entry.Example != null) Console.WriteLine("    Example  " + entry.Example);
            }
        }
        if (!found) throw new InvalidDataException($"Unknown help topic '{topic}'. Type help to see all commands.");
    }
}
