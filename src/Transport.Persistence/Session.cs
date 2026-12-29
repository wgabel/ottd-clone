using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Transport.Simulation;
using Transport.World;

namespace Transport.Persistence;

// Shared by every client. Accepts gameplay commands, owns the clock and saves the current state of the game.
// A save holds the world as it is now, so loading never repeats past commands or simulates elapsed time.
public sealed class Session
{
    // Raise this whenever the saved records change. Other formats are rejected while the game is in early development.
    public const int SaveVersion = 30;
    public uint Seed { get; }
    public MapStyle Style { get; }
    public Railway Railway { get; }
    // Roads of the old world. They are laid once and are no part of the railway.
    public ImmutableArray<Road> Roads { get; }
    public long Tick { get; private set; }
    // Looks stand apart from the state of the game. Without them the seed decides again.
    private sealed record Save(int Version, uint Seed, long Tick, RailState Railway, ImmutableArray<Road> Roads, Looks? Looks = null);
    private sealed record Looks(MapStyle Style);
    internal static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    // The latest orders since the game was started or opened. Only for reports and never saved.
    public const int ActionsKept = 200;
    private readonly Queue<PastAction> actions = [];
    public IReadOnlyCollection<PastAction> Actions => actions;

    public Session(uint seed, RailScenario? scenario = null, MapStyle? style = null, Action<WorldStep>? began = null) : this(seed, new Railway(scenario, seed, began), null, 0, style, began) { }

    private Session(uint seed, Railway railway, ImmutableArray<Road>? roads, long tick, MapStyle? style, Action<WorldStep>? began = null)
    {
        if (roads == null && !railway.Industry.Actors.IsEmpty) began?.Invoke(WorldStep.Roads);
        (Seed, Railway, Roads, Tick, Style) = (seed, railway, roads ?? Simulation.Roads.Lay(seed, railway.Land, railway.Rules, railway.Industry.Actors), tick, style ?? MapStyles.Of(seed));
    }

    // Began hears about each part of the work when it starts, on the thread that calls this.
    public static Session Create(string[] options, Action<WorldStep>? began = null)
    {
        uint worldSeed = 12345;
        MapStyle? style = null;
        var rules = new RailScenario();
        Mountains? mountains = null;
        Lakes? lakes = null;
        CraterAmount? craters = null;
        HillAmount? hills = null;
        RavineAmount? ravines = null;
        RiftAmount? rifts = null;
        // Applied before the other options, which can change what the player starts with.
        bool full = options.Contains("--game");
        if (full) rules = RailScenario.Reconstruction;
        var seen = new HashSet<string>();
        for (int i = 0; i < options.Length; i++)
        {
            string key = options[i];
            if (!seen.Add(key)) throw new InvalidDataException($"Duplicate option {key}.");
            if (key == "--game") continue;
            if (key == "--pine-crossing") { rules = rules with { PineForest = true }; continue; }
            if (++i == options.Length) throw new InvalidDataException($"Missing value for {key}.");
            if (key == "--seed") { worldSeed = uint.Parse(options[i]); continue; }
            if (key == "--style") { style = MapStyles.Parse(options[i]); continue; }
            if (key == "--mountains")
            {
                mountains = options[i] switch
                {
                    "flat" => Mountains.Flat, "low" => Mountains.Low, "medium" => Mountains.Medium, "tall" => Mountains.Tall,
                    var name => throw new InvalidDataException($"Unknown mountains {name}. Choose flat, low, medium, tall.")
                };
                continue;
            }
            if (key == "--lakes")
            {
                lakes = options[i] switch
                {
                    "none" => Lakes.None, "few" => Lakes.Few, "medium" => Lakes.Medium, "many" => Lakes.Many,
                    var name => throw new InvalidDataException($"Unknown lakes {name}. Choose none, few, medium, many.")
                };
                continue;
            }
            if (key == "--hills")
            {
                hills = options[i] switch
                {
                    "none" => HillAmount.None, "few" => HillAmount.Few, "medium" => HillAmount.Medium, "many" => HillAmount.Many,
                    var name => throw new InvalidDataException($"Unknown hills {name}. Choose none, few, medium, many.")
                };
                continue;
            }
            if (key == "--craters")
            {
                craters = options[i] switch
                {
                    "none" => CraterAmount.None, "few" => CraterAmount.Few, "medium" => CraterAmount.Medium, "many" => CraterAmount.Many,
                    var name => throw new InvalidDataException($"Unknown craters {name}. Choose none, few, medium, many.")
                };
                continue;
            }
            if (key == "--ravines")
            {
                ravines = options[i] switch
                {
                    "none" => RavineAmount.None, "few" => RavineAmount.Few, "medium" => RavineAmount.Medium, "many" => RavineAmount.Many,
                    var name => throw new InvalidDataException($"Unknown ravines {name}. Choose none, few, medium, many.")
                };
                continue;
            }
            if (key == "--rifts")
            {
                if (!full) throw new InvalidDataException("--rifts needs --game.");
                rifts = options[i] switch
                {
                    "none" => RiftAmount.None, "few" => RiftAmount.Few, "medium" => RiftAmount.Medium, "many" => RiftAmount.Many,
                    var name => throw new InvalidDataException($"Unknown Rifts {name}. Choose none, few, medium, many.")
                };
                continue;
            }
            int value = int.Parse(options[i]);
            rules = key switch
            {
                "--width" => rules with { Width = value },
                "--height" => rules with { Height = value },
                "--min-track" => rules with { MinTrack = value },
                "--min-radius" => rules with { MinRadius = value },
                "--snap" => rules with { Snap = value },
                "--clearance" => rules with { Clearance = value },
                "--vehicle-length" => rules with { VehicleLength = value },
                "--speed" => rules with { Speed = value },
                "--acceleration" => rules with { Acceleration = value },
                "--braking" => rules with { Braking = value },
                "--max-slope" => rules with { MaxSlope = value },
                "--max-digging" => rules with { MaxDigging = value },
                "--rock-height" => rules with { RockHeight = value },
                "--rock-slope" => rules with { RockSlope = value },
                "--people-goal" when full => rules with { PeopleGoal = value },
                "--start-food" when full => rules with { StartFood = value },
                "--start-coal" when full => rules with { StartCoal = value },
                "--start-steel" when full => rules with { StartSteel = value },
                "--start-scrap" when full => rules with { StartScrap = value },
                "--start-track" when full => rules with { StartTrack = value },
                "--start-locomotives" when full => rules with { StartLocomotives = value },
                "--start-wagons" when full => rules with { StartWagons = value },
                "--wagon-limit" when full => rules with { WagonLimit = value },
                "--stop-time" when full => rules with { StopTime = value },
                "--people-goal" or "--start-food" or "--start-coal" or "--start-steel" or "--start-scrap" or "--start-track" or "--start-locomotives" or "--start-wagons" or "--wagon-limit" or "--stop-time" =>
                    throw new InvalidDataException($"{key} needs --game."),
                "--step" => rules with { Step = value },
                "--beside" => rules with { Beside = value },
                "--step-angle" => rules with { StepAngle = value },
                _ => throw new InvalidDataException($"Unknown world option {key}. Type help world create.")
            };
        }
        // New worlds have mountains, hills, ravines, lakes and craters. Pine Crossing has only craters.
        rules = rules with { Mountains = mountains ?? (rules.PineForest ? Mountains.Flat : Mountains.Medium), Lakes = lakes ?? (rules.PineForest ? Lakes.None : Lakes.Medium),
            Craters = craters ?? CraterAmount.Medium, Hills = hills ?? (rules.PineForest ? HillAmount.None : HillAmount.Medium),
            // They begin at the foot of mountains, so flat worlds have none.
            Ravines = mountains == Mountains.Flat || rules.PineForest ? RavineAmount.None : ravines ?? RavineAmount.Medium,
            Rifts = rifts ?? (rules.Industry ? RiftAmount.Medium : RiftAmount.None) };
        return rules.PineForest ? PineCrossing(worldSeed, rules, style, began) : new Session(worldSeed, rules, style, began);
    }

    // The starting world of the desktop client. Its railway is ordinary track that players can change.
    public static Session PineCrossing(uint seed = 12345, RailScenario? rules = null, MapStyle? style = null, Action<WorldStep>? began = null)
    {
        var session = new Session(seed, (rules ?? new()) with { PineForest = true }, style, began);
        session.Railway.LayPineCrossing();
        return session;
    }

    public void Run(long ticks)
    {
        if (ticks < 0 || ticks > long.MaxValue - Tick) throw new InvalidDataException("Invalid number of ticks.");
        Railway.Run(Tick, ticks);
        Tick += ticks;
    }

    public void Apply(string[] args)
    {
        string? refused = null;
        try { Carry(args); }
        catch (Exception e) { refused = e.Message; throw; }
        finally
        {
            if (actions.Count == ActionsKept) actions.Dequeue();
            actions.Enqueue(new(Tick, string.Join(' ', args), refused));
        }
    }

    public static LandBrush BrushFrom(string text) => text switch
    {
        "higher" => LandBrush.Higher, "lower" => LandBrush.Lower, "smooth" => LandBrush.Smooth, _ => throw new InvalidDataException($"Unknown brush {text}. Choose higher, lower or smooth.")
    };

    private void Carry(string[] args)
    {
        static BuildPoint Point(string x, string y) => new(int.Parse(x), int.Parse(y));
        static int Count(string text) => int.Parse(text) is > 0 and var count ? count : throw new InvalidDataException("Give a positive number of wagons.");
        static WagonKind Kind(string text) => text switch
        {
            "open" => WagonKind.Open, "covered" => WagonKind.Covered, "flat" => WagonKind.Flat, "tank" => WagonKind.Tank, _ => throw new InvalidDataException($"Unknown vehicle {text}. Choose locomotive, skyiron, ichor, open, covered, flat or tank.")
        };
        static ActorKind Place(string text) => Industry.Plans.Select(p => p.Kind).FirstOrDefault(k => k.ToString().Equals(text, StringComparison.OrdinalIgnoreCase), ActorKind.City);
        static EngineKind Engine(string text) => text switch
        {
            "skyiron" => EngineKind.Skyiron, "ichor" => EngineKind.Ichor, _ => throw new InvalidDataException($"Unknown engine {text}. Choose skyiron or ichor.")
        };
        string? error = args switch
        {
            ["track", "build", var x, var y, var u, var v] => Railway.Place(Point(x, y), Point(u, v)),
            ["track", "straight", var x, var y, var u, var v] => Railway.PlaceStraight(Point(x, y), Point(u, v)),
            ["track", "curve", var x, var y, var u, var v, var s, var t] => Railway.PlaceCurve(Point(x, y), Point(u, v), Point(s, t)),
            ["track", "beside", var x, var y, var u, var v] => Railway.PlaceBeside(Point(x, y), Point(u, v)),
            ["track", "double", "straight", var x, var y, var u, var v] => Railway.PlaceDoubleStraight(Point(x, y), Point(u, v)),
            ["track", "double", "curve", var x, var y, var u, var v, var s, var t] => Railway.PlaceDoubleCurve(Point(x, y), Point(u, v), Point(s, t)),
            ["track", "undo"] => Railway.Undo(),
            ["land", "higher" or "lower" or "smooth", var x, var y] => Railway.Brush(BrushFrom(args[1]), Point(x, y)),
            ["land", "higher" or "lower" or "smooth", var x, var y, var size] => Railway.Brush(BrushFrom(args[1]), Point(x, y), int.Parse(size)),
            ["signal", "add", var x, var y] => Railway.AddSignal(Point(x, y)),
            ["signal", "add", var x, var y, "--towards", var u, var v] => Railway.AddSignal(Point(x, y), Point(u, v)),
            ["signal", "turn", var x, var y] => Railway.TurnSignal(Point(x, y)),
            ["signal", "remove", var x, var y] => Railway.RemoveSignal(Point(x, y)),
            ["track", "remove", var x, var y] => Railway.RemoveTrack(Point(x, y)),
            ["track", "remove", var x, var y, var u, var v] => Railway.RemoveTrack(Point(x, y), Point(u, v)),
            ["yard", "add", var x, var y] => Railway.AddYard(Point(x, y)),
            ["yard", "remove", var id] => Railway.RemoveYard(int.Parse(id)),
            ["train", "route", var id, .. var yards] => Railway.RouteTrain(int.Parse(id), [.. yards.Select(StopFrom)]),
            ["debug", "goods"] => Railway.AddTestGoods(),
            ["contract", "accept", var id] => Railway.AcceptContract(int.Parse(id)),
            ["card", "play", var card, "depot", var depot, var kind] => Railway.PlayCardOnDepot(int.Parse(card), int.Parse(depot), Kind(kind)),
            ["card", "take", var card] => Railway.TakeCard(int.Parse(card)),
            ["card", "play", var card, "depot", var depot] => Railway.PlayCardOnDepot(int.Parse(card), int.Parse(depot)),
            ["card", "play", var card, "actor", var actor] => Railway.PlayCardOnActor(int.Parse(card), int.Parse(actor)),
            ["card", "play", var card, "rift", var rift] => Railway.PlayCardOnRift(int.Parse(card), int.Parse(rift)),
            ["place", "build", var kind, var cell] => Railway.BuildPlace(Place(kind), int.Parse(cell) - 1),
            ["engine", "build", var kind] => Railway.BuildEngine(Engine(kind)),
            ["depot", "add", var x, var y] => Railway.AddDepot(Point(x, y)),
            ["depot", "remove", var id] => Railway.RemoveDepot(int.Parse(id)),
            ["train", "create", var depot] => Railway.CreateTrain(int.Parse(depot)),
            ["train", "attach", var id, "locomotive"] => Railway.ChangeTrain(int.Parse(id), 1),
            ["train", "attach", var id, "skyiron" or "ichor"] => Railway.ChangeTrain(int.Parse(id), 1, engine: Engine(args[3])),
            ["train", "attach", var id, var kind] => Railway.ChangeTrain(int.Parse(id), 0, Kind(kind), 1),
            ["train", "attach", var id, var kind, var count] => Railway.ChangeTrain(int.Parse(id), 0, Kind(kind), Count(count)),
            ["train", "detach", var id, "locomotive"] => Railway.ChangeTrain(int.Parse(id), -1),
            ["train", "detach", var id, var kind] => Railway.ChangeTrain(int.Parse(id), 0, Kind(kind), -1),
            ["train", "detach", var id, var kind, var count] => Railway.ChangeTrain(int.Parse(id), 0, Kind(kind), -Count(count)),
            ["train", "send", var id, var depot] => Railway.SendTrain(int.Parse(id), int.Parse(depot)),
            ["train", "stop", var id] => Railway.StopTrain(int.Parse(id)),
            ["train", "start", var id] => Railway.StartTrain(int.Parse(id)),
            ["train", "remove", var id] => Railway.RemoveTrain(int.Parse(id)),
            _ => "Unknown command or invalid arguments. Type help for usage."
        };
        if (error != null) throw new InvalidDataException(error);
    }

    // A stop is the number of a yard, then a minus and a name for what to unload there and a plus and a name for what to
    // load. A number alone means what a train usually does there, and a number with a plus nothing. An @ at the end says how
    // long the train waits, either full or a number of seconds.
    private Stop StopFrom(string text)
    {
        if (text.IndexOf('@') is > 0 and var at)
        {
            var stop = OrdersFrom(text[..at]);
            string wait = text[(at + 1)..];
            if (wait == "full") return stop with { Leave = Departure.Full };
            return int.TryParse(wait, out int seconds) ? stop with { Leave = Departure.Timed, Seconds = seconds }
                : throw new InvalidDataException($"Unknown wait '{wait}'. Use @full or a number of seconds, for example @30.");
        }
        return OrdersFrom(text);
    }

    private Stop OrdersFrom(string text)
    {
        int end = text.IndexOfAny(['+', '-'], 1 < text.Length ? 1 : 0);
        int yard = int.Parse(end < 0 ? text : text[..end]);
        if (end < 0) return Railway.UsualStop(yard);
        var (unload, load) = (new List<Resource>(), new List<Resource>());
        if (text[end..] == "+") return new(yard, [], []);
        for (int next; end < text.Length; end = next)
        {
            next = text.IndexOfAny(['+', '-'], end + 1) is > 0 and var found ? found : text.Length;
            string name = text[(end + 1)..next];
            int at = Industry.Resources.Select(r => r.Word()).ToList().IndexOf(name);
            var list = text[end] == '-' ? unload : load;
            if (at < 0) throw new InvalidDataException($"Unknown goods '{name}'. Choose {string.Join(", ", Industry.Resources.Select(r => r.Word()))}.");
            if (list.Contains(Industry.Resources[at])) throw new InvalidDataException($"The stop {text} names {name} twice.");
            list.Add(Industry.Resources[at]);
        }
        return new(yard, [.. unload], [.. load]);
    }

    // The same text for a stop, which every client can send back.
    public static string TextOf(Stop stop) => (stop.Unload.IsEmpty && stop.Load.IsEmpty ? $"{stop.Yard}+" :
        stop.Yard + string.Concat(stop.Unload.Select(r => $"-{r.Word()}")) + string.Concat(stop.Load.Select(r => $"+{r.Word()}"))) +
        stop.Leave switch { Departure.Full => "@full", Departure.Timed => $"@{stop.Seconds}", _ => "" };

    public void Write(string file) => WriteFile(file, ToJson());

    internal static void WriteFile(string file, string text)
    {
        string path = Path.GetFullPath(file);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var writer = new StreamWriter(File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)))
                writer.Write(text);
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    public static Session Read(string path) => FromJson(File.ReadAllText(path));

    public string ToJson()
    {
        return JsonSerializer.Serialize(new Save(SaveVersion, Seed, Tick, Railway.Capture(), Roads, new(Style)), Options);
    }

    public static Session FromJson(string text)
    {
        try
        {
            // Read the version alone first, because other formats have different contents.
            using var document = JsonDocument.Parse(text);
            var root = Report.GameIn(document.RootElement);
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Version", out var version) ||
                version.ValueKind != JsonValueKind.Number)
                throw new InvalidDataException("This file is not a railway save.");
            if (!version.TryGetInt32(out int number) || number != SaveVersion)
                throw new InvalidDataException($"This save uses format {version.GetRawText()}. This build only opens format {SaveVersion}. Start a new world.");
            var save = root.Deserialize<Save>(Options)!;
            if (save.Tick < 0) throw new InvalidDataException("The save is damaged. Invalid clock.");
            if (save.Roads.IsDefault) throw new InvalidDataException("The save is damaged. Invalid road list.");
            for (int i = 0; i < save.Roads.Length; i++)
                if (save.Roads[i] is not { Path: { } path, Condition: { IsDefault: false } condition } || condition.Length != Road.SectionsOf(path) || condition.Any(c => c is < 0 or > 100))
                    throw new InvalidDataException($"The save is damaged. Invalid road {i + 1}.");
            return new(save.Seed, Railway.Restore(save.Railway, save.Tick, save.Seed), save.Roads, save.Tick, save.Looks?.Style);
        }
        catch (Exception e) when (e is JsonException or ArgumentException or OverflowException)
        {
            throw new InvalidDataException($"The save is damaged. {e.Message}", e);
        }
    }
}
