using Transport.Simulation;
using Transport.World;

internal static class CommandHelp
{
    internal const string Welcome = "Type help for all commands, help track for a group, or help train add for details.";
    private const string Seed = "SEED ranges from 0 to 4294967295. Default 12345.";
    private const string Points = "X Y is the start and X2 Y2 is the destination, in whole metres.";

    private static readonly RailScenario Defaults = new();
    private record Entry(string Name, string Usage, string Details, string? Example = null);
    private static (string Group, Entry[] Commands)[] Catalog(Railway railway) =>
    [
        ("Starting the CLI", [
            new("shell", "", "Open an interactive session. Time advances only on command.", "--session demo.rail.json shell"),
            new("--session", "FILE [COMMAND]", "Open a JSON session or create one. Put this option first.\nOmit COMMAND for the shell. Changes save on successful exit.", "--session demo.rail.json track list"),
            new("--script", "FILE", "Read one command per line. Use - for standard input and # for comments.\nOn error, stop and report the line number.", "--script examples/passing-loop.rail"),
            new("help", "[TOPIC]", "List commands or describe a group or command. Aliases are --help and -h.", "help track preview"),
            new("exit", "", "End the shell or script. Alias quit. Save first unless using --session.")
        ]),
        ("World and saves", [
            new("world create", "[--seed SEED] [OPTIONS]", "Reset the world and clock. " + Seed +
                "\n--width M, --height M set centered extents independently. Omit for open axes." +
                "\n--pine-crossing starts with a railway through a forest. Default is an empty world." +
                $"\n--min-track M ({Defaults.MinTrack}), --min-radius M ({Defaults.MinRadius}), --snap M ({Defaults.Snap}), --clearance M ({Defaults.Clearance})." +
                $"\n--junction-lead M ({Defaults.JunctionLead}), how far from a junction joined tracks may run close together." +
                "\nPositive integers. Snap may be zero.", "world create --seed 12345"),
            new("world status", "", "Show seed, elapsed ticks, the number of tracks, signals and blocks and the active scenario rules."),
            new("world save", "FILE", "Write the session to a JSON path, replacing an existing file.", "world save \"my railway.json\""),
            new("world load", "FILE", "Replace the session with the saved world and clock from FILE.", "world load \"my railway.json\"")
        ]),
        ("Track", [
            new("track build", "X Y X2 Y2", Points +
                $"\nEither end may be in open ground or within {railway.Rules.Snap} m of existing track, at its end or anywhere along it." +
                "\nJoining track makes a junction. The new track curves to meet it smoothly." +
                $"\nMinimum length {railway.Rules.MinTrack} m, radius {railway.Rules.MinRadius} m. Keep {railway.Rules.TrackSpacing} m from other track." +
                $"\nJoined tracks may run closer within {railway.Rules.JunctionLead} m of their junction.", "track build -180 200 180 200"),
            new("track preview", "X Y X2 Y2", "Check track from X Y to X2 Y2 without placing it.", "track preview -180 200 180 200"),
            new("track list", "", "List tracks with their ends, length and the tracks they join."),
            new("track undo", "", "Remove the latest track. Remove the signals on it first.")
        ]),
        ("Signals, blocks and ways", [
            new("signal add", "X Y [--towards X2 Y2]", $"Place a signal on track within {railway.Rules.Snap} m of X Y. It divides the track into blocks." +
                "\nTrains may pass from both sides. With --towards they may pass only when heading to the side of X2 Y2.", "signal add 0 200 --towards 100 200"),
            new("signal turn", "X Y", $"Change the direction of the signal nearest to X Y, within {railway.Rules.Snap} m. It stays where it is." +
                "\nA two-way signal becomes one-way, then one-way for the other direction, then two-way again.", "signal turn 0 200"),
            new("signal remove", "X Y", $"Remove the signal nearest to X Y, within {railway.Rules.Snap} m.", "signal remove 0 200"),
            new("signal list", "", "List signals with their position, track and permitted direction."),
            new("block list", "", "List blocks. A block is all connected track up to the nearest signals.\nNumbers can change when you build."),
            new("route find", "X Y X2 Y2 [--towards X3 Y3]", "Show the shortest way for a train that only moves forward." +
                "\nThe train may start to either side, or only to the side of X3 Y3 with --towards.", "route find -100 200 100 200")
        ]),
        ("Time", [
            new("simulation run", "TICKS", $"Run the game for a nonnegative number of ticks. {GameTime.TicksPerSecond} ticks make one second.\nThe resulting tick must fit a signed 64-bit integer.", "simulation run 200")
        ]),
        ("Map", [
            new("map render", "[CENTER_X CENTER_Y WIDTH]", "Draw the default view or supply all three values in metres.\nCENTER_X and CENTER_Y select the center. WIDTH must be positive. Above 4000 m trees are omitted.\nDefault view is 0 0 1280.", "map render 0 210 420")
        ]),
        ("Standalone snapshots (outside the shell)", [
            new("SEED", "", "Print terrain before, during and after railway clearance. " + Seed, "12345")
        ])
    ];

    internal static void Print(string[] words, Railway railway)
    {
        string topic = string.Join(' ', words) switch
        {
            "quit" => "exit",
            "-h" or "--help" => "help",
            "--seed" => "world create",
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
        foreach (var (group, commands) in Catalog(railway))
        {
            bool heading = true;
            foreach (var entry in commands)
            {
                if (!all && !entry.Name.Equals(topic, StringComparison.OrdinalIgnoreCase) &&
                    !entry.Name.StartsWith(topic + " ", StringComparison.OrdinalIgnoreCase)) continue;
                if (heading)
                {
                    if (all) Console.WriteLine($"\n{group}");
                    if (group is "Track" or "Map")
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
