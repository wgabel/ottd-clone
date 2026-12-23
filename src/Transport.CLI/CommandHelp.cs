using Transport.Simulation;
using Transport.World;

internal static class CommandHelp
{
    internal const string Welcome = "Type help for all commands, help track for a group, or help train add for details.";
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
                "\n--pine-crossing starts with a timber line, one train and a forest, as in the desktop client. Default is an empty network." +
                $"\n--min-track M ({Defaults.MinTrack}), --min-radius M ({Defaults.MinRadius}), --snap M ({Defaults.Snap}), --clearance M ({Defaults.Clearance})." +
                $"\n--junction-lead M ({Defaults.JunctionLead}), --loop-straight M ({Defaults.LoopStraight}, extended for train clearance)." +
                $"\n--cars N ({Defaults.Cars}), --speed-mps N ({Defaults.SpeedMps}), --dwell-ticks N ({Defaults.DwellTicks}). Positive integers, snap and dwell may be zero.", "world create --seed 12345"),
            new("world status", "", "Show seed, elapsed ticks, track and route counts, selected route, length in mm and active scenario rules."),
            new("world save", "FILE", "Write the session to a JSON path, replacing an existing file.", "world save \"my railway.json\""),
            new("world load", "FILE", "Replace the session with the saved world and clock from FILE.", "world load \"my railway.json\"")
        ]),
        ("Construction", [
            new("track build", "X Y X2 Y2", Points + $"\nSnap within {builder.Rules.Snap} m of an open end. Minimum length {builder.Rules.MinTrack} m, radius {builder.Rules.MinRadius} m.", "track build -180 200 180 200"),
            new("track turnout", "X Y X2 Y2", Points + $"\nStart on a main straight at least {builder.Rules.MinTrack} m from a segment end.\nDiverge by {builder.Rules.TrackSpacing} m or more within {builder.Rules.JunctionLead} m. Recall trains on that line first.", "track turnout 0 200 40 220"),
            new("track loop", "X Y", $"Pick a point on a main straight at least {builder.MinimumLoopMm / 1000d:g} m long.\nThe loop is centered on that segment. Offset the point slightly to pick a side.", "track loop 0 202"),
            new("track preview build", "X Y X2 Y2", "Check a build from X Y to X2 Y2 without placing track.", "track preview build -180 200 180 200"),
            new("track preview turnout", "X Y X2 Y2", "Check a branch from X Y to X2 Y2 without changing the route.", "track preview turnout 0 200 40 220"),
            new("track preview loop", "X Y", "Check loop placement near X Y without committing it.", "track preview loop 0 202"),
            new("track list", "", "List player-built segments with endpoints, length in mm and span count."),
            new("track undo", "", "Remove the latest construction edit. Recall the trains on its line first.")
        ]),
        ("Routes", [
            new("route list", "", "Show numbered routes, type, selection, length in mm and the positions of their start and end."),
            new("route select", "N", "Select route N from route list. Numbers start at 1. Recall trains on that line first.", "route select 1"),
            new("route next", "", "Cycle to the next route. Requires at least two routes.")
        ]),
        ("Trains, signals and time", [
            new("train add", "[--at start|end] [--delay-ticks N]", "Add a numbered train to the selected route, entering at its start (default) or end." +
                $"\nThe route needs at least {builder.Rules.MinimumRouteMm / 1000d:g} m." +
                "\nTrains run back and forth, reserve track up to their next stop and wait when another train holds it." +
                "\nWith K passing loops a line takes 2K + 1 trains, or one without a loop. Branches that leave before the first loop take fewer." +
                "\nA queued train enters when its end of the route is free." +
                $"\nTo share a line, leave a train length ({2 * builder.Rules.HalfTrainMm / 1000d:g} m) between each end and its nearest loop and make branches at least {2 * builder.Rules.HalfTrainMm / 1000d + builder.Rules.JunctionLead:g} m long." +
                "\n--delay-ticks adds N ticks before each departure (0 to 2147483647, default 0)." +
                "\nA line cannot be edited while its trains run.", "train add --at end"),
            new("train remove", "N", "Remove train N from train list and free its track. Numbers are not reused.", "train remove 2"),
            new("train recall", "[--selected]", "Remove all trains, or only those on the selected line and its branches."),
            new("train list", "", "Show positions in metres, state, heading, ticks to the next change, trips and the reason for a wait.\nHeading is an end of the train's route. next_ticks=unknown means it depends on another train."),
            new("block list", "", "Show each track section on lines in use, its length in mm and the train holding it."),
            new("signal list", "", "Show STOP or CLEAR for the exit of each loop track on lines in use."),
            new("simulation run", "TICKS", $"Run the game for a nonnegative number of ticks. {GameTime.TicksPerSecond} ticks make one second.\nThe resulting tick must fit a signed 64-bit integer.", "simulation run 200")
        ]),
        ("Map", [
            new("map render", "[CENTER_X CENTER_Y WIDTH]", "Draw the default view or supply all three values in metres.\nCENTER_X and CENTER_Y select the center. WIDTH must be positive. Above 4000 m trees are omitted.\nDefault view is 0 0 1280.", "map render 0 210 420")
        ]),
        ("Standalone snapshots (outside the shell)", [
            new("SEED", "", "Print terrain before, during and after railway clearance. " + Seed, "12345")
        ])
    ];

    internal static void Print(string[] words, TrackBuilder builder)
    {
        string topic = string.Join(' ', words) switch
        {
            "quit" => "exit",
            "-h" or "--help" => "help",
            "--seed" => "world create",
            "--delay-ticks" => "train add",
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
