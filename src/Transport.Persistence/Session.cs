using System.Text.Json;
using System.Text.Json.Serialization;
using Transport.Simulation;

namespace Transport.Persistence;

// Shared by every client. Accepts gameplay commands, owns the clock and saves the current state of the game.
// A save holds the world as it is now, so loading never repeats past commands or simulates elapsed time.
public sealed class Session
{
    // Raise this whenever the saved records change. Other formats are rejected while the game is in early development.
    public const int SaveVersion = 6;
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
            if (key == "--pine-crossing") { rules = rules with { PineForest = true }; continue; }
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
                "--dwell-ticks" => rules with { DwellTicks = value },
                _ => throw new InvalidDataException($"Unknown world option {key}. Type help world create.")
            };
        }
        return rules.PineForest ? PineCrossing(worldSeed, rules) : new Session(worldSeed, rules);
    }

    // The starting world of the desktop client. Its railway and train are ordinary ones that players can change.
    public static Session PineCrossing(uint seed = 12345, RailScenario? rules = null)
    {
        var session = new Session(seed, (rules ?? new()) with { PineForest = true });
        session.Tracks.LayPineCrossing();
        if (session.Tracks.AddTrain(false) is { } error) throw new InvalidDataException(error);
        return session;
    }

    public void Run(long ticks)
    {
        if (ticks < 0 || ticks > long.MaxValue - Tick) throw new InvalidDataException("Invalid number of ticks.");
        Tracks.Traffic.Run(ticks);
        Tick += ticks;
    }

    public void Apply(string[] args)
    {
        static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException(message);
        }
        static void Explain(string? error)
        {
            if (error != null) throw new InvalidDataException(error);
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
                Explain(Tracks.Undo());
                break;
            case ["track", "remove", var track]:
                Explain(Tracks.Remove(int.Parse(track)));
                break;
            case ["route", "next"]:
                Require(Tracks.CycleRoute(), "No other route.");
                break;
            case ["route", "select", var id]:
                Require(Tracks.ChooseRoute(int.Parse(id)), "Unknown route.");
                break;
            case ["train", "recall"]:
                Require(!Tracks.Traffic.IsEmpty, "No trains to recall.");
                Tracks.Traffic.Clear();
                break;
            case ["train", "recall", "--selected"]:
                Require(Tracks.ClearSelected() > 0, "No trains on track connected to the selected route.");
                break;
            case ["train", "add", ..]:
                AddTrain(args[2..]);
                break;
            case ["train", "stop", "all"]:
                Require(Tracks.Traffic.StopAll() > 0, "No running trains.");
                break;
            case ["train", "start", "all"]:
                Require(Tracks.Traffic.StartAll() > 0, "No stopped trains.");
                break;
            case ["train", "stop", var stop]:
                Require(Tracks.Traffic.Stop(int.Parse(stop)), "Unknown train, or it is already stopped.");
                break;
            case ["train", "start", var go]:
                Require(Tracks.Traffic.Start(int.Parse(go)), "Unknown train, or it is not stopped.");
                break;
            case ["train", "assign", var assigned]:
                Explain(Tracks.AssignTrain(int.Parse(assigned)));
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
            if (key == "--delay-ticks") delay = int.Parse(value);
            else if (key == "--at")
                atEnd = value switch
                {
                    "start" => false,
                    "end" => true,
                    _ => throw new InvalidDataException("Choose --at start or --at end.")
                };
            else throw new InvalidDataException($"Unknown train option {key}. Type help train add.");
        }
        if (Tracks.AddTrain(atEnd, delay) is { } error) throw new InvalidDataException(error);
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
