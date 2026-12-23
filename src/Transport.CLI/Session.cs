using System.Text.Json;
using System.Text.Json.Serialization;
using Transport.Simulation;

// Version 1 stores only successful gameplay edits and their simulation times.
// Replaying never invokes the shell, opens files or executes presentation commands.
internal sealed class Session(uint seed)
{
    internal uint Seed => seed;
    internal TrackBuilder Tracks { get; } = new();
    internal long Tick { get; private set; }
    private sealed record Edit(long At, string[] Args);
    private sealed record Save(int Version, uint Seed, long Tick, List<Edit> Edits);
    private readonly List<Edit> edits = [];
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal void Advance(long ms)
    {
        if (ms < 0 || ms > long.MaxValue - Tick) throw new InvalidDataException("Invalid time increment.");
        Tick += ms;
    }

    internal void Apply(string[] args)
    {
        static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException(message);
        }
        switch (args)
        {
            case ["track", "build" or "turnout", var x, var y, var u, var v]:
                var start = new BuildPoint(int.Parse(x), int.Parse(y));
                var end = new BuildPoint(int.Parse(u), int.Parse(v));
                bool branch = args[1] == "turnout";
                if (!Tracks.Place(start, end, branch))
                    throw new InvalidDataException(Tracks.Preview(start, end, branch).Error);
                break;
            case ["track", "loop", var a, var b]:
                var point = new BuildPoint(int.Parse(a), int.Parse(b));
                if (!Tracks.PlaceLoop(point)) throw new InvalidDataException(Tracks.PreviewLoop(point).Error);
                break;
            case ["track", "undo"]:
                Require(Tracks.Undo(), Tracks.UndoBlocked ? "Recall trains before removing track." : "Nothing to undo.");
                break;
            case ["route", "next"]:
                Require(Tracks.CycleRoute(), "Need another route and recalled trains.");
                break;
            case ["route", "select", var id]:
                Require(Tracks.ChooseRoute(int.Parse(id)), "Unknown route or train in service.");
                break;
            case ["train", "dispatch"]:
                Require(Tracks.Dispatch(Tick), $"Recall trains and select at least {TrackBuilder.MinimumRouteMetres} m of track.");
                break;
            case ["train", "dispatch", "--pair"]:
            case ["train", "dispatch", "--pair", "--delay-ms", _]:
                Require(Tracks.DispatchPair(Tick, args.Length == 5 ? int.Parse(args[4]) : 0),
                    "Select a standalone loop, recall trains and use a nonnegative delay.");
                break;
            case ["train", "recall"]:
                Require(Tracks.Active != null, "No player trains to recall.");
                Tracks.Recall();
                break;
            default:
                throw new InvalidDataException("Unknown command or invalid arguments. Type help for usage.");
        }
        edits.Add(new(Tick, args));
    }

    internal void Write(string file)
    {
        string path = Path.GetFullPath(file);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(stream, new Save(1, Seed, Tick, edits), Options);
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    internal static Session Read(string path)
    {
        using var stream = File.OpenRead(path);
        var save = JsonSerializer.Deserialize<Save>(stream, Options);
        if (save is not { Version: 1, Tick: >= 0, Edits: not null })
            throw new InvalidDataException("Invalid or unsupported save.");
        var game = new Session(save.Seed);
        foreach (var edit in save.Edits)
        {
            if (edit?.Args == null || edit.Args.Any(a => a == null) || edit.At < game.Tick || edit.At > save.Tick)
                throw new InvalidDataException("Invalid replay entry.");
            game.Tick = edit.At;
            game.Apply(edit.Args);
        }
        game.Tick = save.Tick;
        return game;
    }
}
