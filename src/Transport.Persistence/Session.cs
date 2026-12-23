using System.Text.Json;
using System.Text.Json.Serialization;
using Transport.Simulation;

namespace Transport.Persistence;

// Shared by every client. Accepts gameplay commands, owns the clock and saves the current state of the game.
// A save holds the world as it is now, so loading never repeats past commands or simulates elapsed time.
public sealed class Session
{
    // Raise this whenever the saved records change. Other formats are rejected while the game is in early development.
    public const int SaveVersion = 4;
    public uint Seed { get; }
    public TrackBuilder Tracks { get; }
    public long Tick { get; private set; }
    private sealed record Save(int Version, uint Seed, long Tick, RailState Tracks, TrafficState Traffic);
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public Session(uint seed, RailScenario? scenario = null) : this(seed, new TrackBuilder(scenario), 0) { }

    private Session(uint seed, TrackBuilder tracks, long tick) => (Seed, Tracks, Tick) = (seed, tracks, tick);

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
        Tracks.Traffic.AdvanceTo(Tick + ms);
        Tick += ms;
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
            using (var writer = new StreamWriter(File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)))
                writer.Write(ToJson());
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    public static Session Read(string path) => FromJson(File.ReadAllText(path));

    public string ToJson()
    {
        var (tracks, traffic) = Tracks.Capture();
        return JsonSerializer.Serialize(new Save(SaveVersion, Seed, Tick, tracks, traffic), Options);
    }

    public static Session FromJson(string text)
    {
        try
        {
            // Read the version alone first, because other formats have different contents.
            using (var document = JsonDocument.Parse(text))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("Version", out var version) ||
                    version.ValueKind != JsonValueKind.Number)
                    throw new InvalidDataException("This file is not a railway save.");
                if (!version.TryGetInt32(out int number) || number != SaveVersion)
                    throw new InvalidDataException($"This save uses format {version.GetRawText()}. This build only opens format {SaveVersion}. Start a new world.");
            }
            var save = JsonSerializer.Deserialize<Save>(text, Options)!;
            return new(save.Seed, TrackBuilder.Restore((save.Tracks, save.Traffic), save.Tick), save.Tick);
        }
        catch (Exception e) when (e is JsonException or ArgumentException or OverflowException)
        {
            throw new InvalidDataException($"The save is damaged. {e.Message}", e);
        }
    }
}
