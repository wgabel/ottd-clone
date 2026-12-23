using System.Text.Json;
using System.Text.Json.Serialization;
using Transport.Simulation;

namespace Transport.Persistence;

// Shared by every client. Accepts gameplay commands, owns the clock and reads or writes replays.
// Version 2 added scenario rules to the timed gameplay edits. Version 3 added scheduled trains.
// Replaying never invokes the shell, opens files or executes presentation commands.
public sealed class Session(uint seed, RailScenario? scenario = null)
{
    public uint Seed => seed;
    public TrackBuilder Tracks { get; } = new(scenario);
    public long Tick { get; private set; }
    private sealed record Edit(long At, string[] Args);
    private sealed record Save(int Version, uint Seed, long Tick, List<Edit> Edits, RailScenario? Rules = null);
    private readonly List<Edit> edits = [];
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static Session Create(string[] options)
    {
        uint worldSeed = 12345;
        var rules = new RailScenario();
        var seen = new HashSet<string>();
        for (int i = 0; i < options.Length; i++)
        {
            string key = options[i];
            if (!seen.Add(key)) throw new InvalidDataException($"Duplicate option {key}.");
            if (key == "--pine-crossing") { rules = rules with { TimberLine = true }; continue; }
            if (++i == options.Length) throw new InvalidDataException($"Missing value for {key}.");
            if (key == "--seed") { worldSeed = uint.Parse(options[i]); continue; }
            int value = int.Parse(options[i]);
            rules = key switch
            {
                "--width" => rules with { Width = value },
                "--height" => rules with { Height = value },
                "--min-track" => rules with { MinTrack = value },
                "--min-radius" => rules with { MinRadius = value },
                "--snap" => rules with { Snap = value },
                "--clearance" => rules with { Clearance = value },
                "--junction-lead" => rules with { JunctionLead = value },
                "--loop-straight" => rules with { LoopStraight = value },
                "--cars" => rules with { Cars = value },
                "--speed-mps" => rules with { SpeedMps = value },
                "--dwell-ms" => rules with { DwellMs = value },
                _ => throw new InvalidDataException($"Unknown world option {key}. Type help world create.")
            };
        }
        return new Session(worldSeed, rules);
    }

    public void Advance(long ms)
    {
        if (ms < 0 || ms > long.MaxValue - Tick) throw new InvalidDataException("Invalid time increment.");
        AdvanceTo(Tick + ms);
    }

    private void AdvanceTo(long tick)
    {
        Tracks.Traffic.AdvanceTo(tick);
        Tick = tick;
    }

    public void Apply(string[] args)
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
                Require(Tracks.Dispatch(Tick), $"Recall trains and select at least {Tracks.Rules.MinimumRouteMm / 1000d:g} m of track.");
                break;
            case ["train", "dispatch", "--pair"]:
            case ["train", "dispatch", "--pair", "--delay-ms", _]:
                Require(Tracks.DispatchPair(Tick, args.Length == 5 ? int.Parse(args[4]) : 0),
                    "Select a standalone loop, recall trains and use a nonnegative delay.");
                break;
            case ["train", "recall"]:
                Require(Tracks.Active != null || !Tracks.Traffic.IsEmpty, "No player trains to recall.");
                Tracks.Recall();
                Tracks.Traffic.Clear();
                break;
            case ["train", "add", ..]:
                AddTrain(args[2..]);
                break;
            case ["train", "remove", var number]:
                Require(Tracks.Traffic.Remove(int.Parse(number)), "Unknown train. See train list for numbers.");
                break;
            default:
                throw new InvalidDataException("Unknown command or invalid arguments. Type help for usage.");
        }
        edits.Add(new(Tick, args));
    }

    private void AddTrain(string[] options)
    {
        bool atEnd = false;
        int delay = 0;
        var seen = new HashSet<string>();
        for (int i = 0; i < options.Length; i += 2)
        {
            string key = options[i];
            if (!seen.Add(key)) throw new InvalidDataException($"Duplicate option {key}.");
            if (i + 1 == options.Length) throw new InvalidDataException($"Missing value for {key}.");
            string value = options[i + 1];
            if (key == "--delay-ms") delay = int.Parse(value);
            else if (key == "--at")
                atEnd = value switch
                {
                    "start" => false,
                    "end" => true,
                    _ => throw new InvalidDataException("Choose --at start or --at end.")
                };
            else throw new InvalidDataException($"Unknown train option {key}. Type help train add.");
        }
        if (Tracks.Traffic.Add(atEnd, delay) is { } error) throw new InvalidDataException(error);
    }

    public void Write(string file)
    {
        string path = Path.GetFullPath(file);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(stream, new Save(3, Seed, Tick, edits, Tracks.Rules), Options);
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    public static Session Read(string path)
    {
        using var stream = File.OpenRead(path);
        var save = JsonSerializer.Deserialize<Save>(stream, Options);
        if (save is not { Version: 1 or 2 or 3, Tick: >= 0, Edits: not null })
            throw new InvalidDataException("Invalid or unsupported save.");
        var rules = save.Version == 1 ? RailScenario.Legacy : save.Rules ??
            throw new InvalidDataException("Missing scenario rules.");
        var game = new Session(save.Seed, rules);
        foreach (var edit in save.Edits)
        {
            if (edit?.Args == null || edit.Args.Any(a => a == null) || edit.At < game.Tick || edit.At > save.Tick)
                throw new InvalidDataException("Invalid replay entry.");
            game.AdvanceTo(edit.At);
            game.Apply(edit.Args);
        }
        game.AdvanceTo(save.Tick);
        return game;
    }
}
