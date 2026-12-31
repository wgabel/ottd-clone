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
    public const int SaveVersion = 40;
    public uint Seed { get; }
    public Railway Railway { get; }
    // Roads of the old world. They are laid once and are no part of the railway.
    public ImmutableArray<Road> Roads { get; }
    public long Tick { get; private set; }
    // The land that the city takes as it grows and its main roads, or null without a city. Never saved, because it follows from the
    // seed, the natural land, the places and the old roads. It takes a moment, so clients ask for it before they show a world.
    public CityFields? CityFields => fields ??= FindFields();
    private CityFields? fields;
    private sealed record Save(int Version, uint Seed, long Tick, RailState Railway, ImmutableArray<Road> Roads);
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

    public Session(uint seed, RailScenario? scenario = null, Action<WorldStep>? began = null) : this(seed, new Railway(scenario, seed, began), null, 0, began) { }

    private Session(uint seed, Railway railway, ImmutableArray<Road>? roads, long tick, Action<WorldStep>? began = null)
    {
        if (roads == null && !railway.Industry.Actors.IsEmpty) began?.Invoke(WorldStep.Roads);
        (Seed, Railway, Roads, Tick) = (seed, railway, roads ?? Simulation.Roads.Lay(seed, railway.Land, railway.Rules, railway.Industry.Actors), tick);
    }

    private CityFields? FindFields()
    {
        var industry = Railway.Industry;
        if (industry.CityPlace is not { } at) return null;
        ImmutableArray<PlaceGround> others = [.. industry.Actors.Where(a => a.Id != at.Id).Select(industry.GroundOf)];
        return new(Seed, Railway.Natural, new(Seed, Railway.Natural, at.Id, at.X, at.Y, others, Roads), at.X, at.Y, others, City.MostPeople / City.InField);
    }

    // Began hears about each part of the work when it starts, on the thread that calls this.
    public static Session Create(string[] options, Action<WorldStep>? began = null)
    {
        uint worldSeed = 12345;
        var rules = new RailScenario();
        Mountains? mountains = null;
        Lakes? lakes = null;
        CraterAmount? craters = null;
        HillAmount? hills = null;
        RavineAmount? ravines = null;
        // Applied before the other options, which can change what the player starts with.
        bool full = options.Contains("--game");
        if (full) rules = RailScenario.Complete;
        var seen = new HashSet<string>();
        for (int i = 0; i < options.Length; i++)
        {
            string key = options[i];
            if (!seen.Add(key)) throw new InvalidDataException($"Duplicate option {key}.");
            if (key == "--game") continue;
            if (key == "--pine-crossing") { rules = rules with { PineForest = true }; continue; }
            if (++i == options.Length) throw new InvalidDataException($"Missing value for {key}.");
            if (key == "--seed") { worldSeed = uint.Parse(options[i]); continue; }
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
                "--headroom" => rules with { Headroom = value },
                "--rock-height" => rules with { RockHeight = value },
                "--rock-slope" => rules with { RockSlope = value },
                "--land-height" => rules with { LandHeight = value },
                "--slope-weight" => rules with { SlopeWeight = value },
                "--start-energy" when full => rules with { StartEnergy = value },
                "--stop-time" when full => rules with { StopTime = value },
                "--start-energy" or "--stop-time" =>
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
            Ravines = mountains == Mountains.Flat || rules.PineForest ? RavineAmount.None : ravines ?? RavineAmount.Medium };
        return rules.PineForest ? PineCrossing(worldSeed, rules, began) : new Session(worldSeed, rules, began);
    }

    // The starting world of the desktop client. Its railway is ordinary track that players can change.
    public static Session PineCrossing(uint seed = 12345, RailScenario? rules = null, Action<WorldStep>? began = null)
    {
        var session = new Session(seed, (rules ?? new()) with { PineForest = true }, began);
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

    private static Resource ResourceFrom(string text) => Industry.Resources.Cast<Resource?>().FirstOrDefault(r => r!.Value.Word() == text) ?? throw new InvalidDataException($"Unknown goods '{text}'. Choose {string.Join(", ", Industry.Resources.Select(r => r.Word()))}.");
    public static CardKind CardFrom(string text) => Railway.CardKinds.Cast<CardKind?>().FirstOrDefault(c => c!.Value.Word() == text) ?? throw new InvalidDataException($"Unknown card {text}. Choose {string.Join(", ", Railway.CardKinds.Select(c => c.Word()))}.");
    private static EngineKind EngineFrom(string text) => Railway.EngineKinds.Cast<EngineKind?>().FirstOrDefault(e => e!.Value.Word() == text) ?? throw new InvalidDataException($"Unknown engine {text}. Choose {string.Join(", ", Railway.EngineKinds.Select(e => e.Word()))} or none.");

    // Takes --grid from the end of a command that lays or checks track on the grid. Other commands do not know it.
    private static bool TakeGrid(ref string[] args)
    {
        if (args is not ["track", .., "--grid"]) return false;
        string[] way = args[1] == "preview" ? args[2..^1] : args[1..^1];
        // A preview without a word before the points is one of track build.
        bool known = way is ["build" or "straight" or "curve" or "circle" or "double", ..] || args[1] == "preview" && way is [var first, ..] && int.TryParse(first, out _);
        if (known) args = args[..^1];
        return known;
    }

    // Takes --follow from the end of a command that lays or checks track of its own shape. Other commands do not know it.
    private static bool TakeFollow(ref string[] args)
    {
        if (args is not ["track", .., "--follow"]) return false;
        string[] way = args[1] == "preview" ? args[2..^1] : args[1..^1];
        bool known = way is ["build" or "straight" or "curve" or "double", ..] || args[1] == "preview" && way is [var first, ..] && int.TryParse(first, out _);
        if (known) args = args[..^1];
        return known;
    }

    // Takes --grid and --follow in either order.
    public static (bool Grid, bool Follow) TakeSwitches(ref string[] args)
    {
        bool follow = TakeFollow(ref args), grid = TakeGrid(ref args);
        return (grid, follow || TakeFollow(ref args));
    }

    // Takes --start-height M and --height M from a command that lays or checks track of its own shape. They tell how far above the land its ends
    // lie. Other commands do not know them.
    public static (int Start, int End) TakeHeights(ref string[] args)
    {
        if (args is not ["track", ..] || (args[1..] is ["preview", .. var rest] ? rest : args[1..]) is not ["build" or "straight" or "curve" or "double", ..] and not [['-' or (>= '0' and <= '9'), ..], ..]) return (0, 0);
        var (start, end) = (0, 0);
        var left = new List<string>();
        var seen = new HashSet<string>();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] is not ("--start-height" or "--height")) { left.Add(args[i]); continue; }
            string name = args[i];
            if (!seen.Add(name)) throw new InvalidDataException($"Duplicate option {name}.");
            if (++i == args.Length) throw new InvalidDataException($"Missing value for {name}.");
            if (name == "--height") end = int.Parse(args[i]); else start = int.Parse(args[i]);
        }
        args = [.. left];
        return (start, end);
    }

    private void Carry(string[] args)
    {
        static BuildPoint Point(string x, string y) => new(int.Parse(x), int.Parse(y));
        static int Count(string text) => int.Parse(text) is > 0 and var count ? count : throw new InvalidDataException("Give a positive number of wagons.");
        var (low, high) = TakeHeights(ref args);
        BuildPoint First(string x, string y) => Point(x, y) with { Up = low };
        BuildPoint Last(string x, string y) => Point(x, y) with { Up = high };
        var (grid, follow) = TakeSwitches(ref args);
        string? error = args switch
        {
            ["track", "build", var x, var y, var u, var v] => Railway.Place(First(x, y), Last(u, v), grid, follow),
            ["track", "straight", var x, var y, var u, var v] => Railway.PlaceStraight(First(x, y), Last(u, v), grid, follow),
            ["track", "curve", var x, var y, var u, var v, var s, var t] => Railway.PlaceCurve(First(x, y), Point(u, v), Last(s, t), grid, follow),
            ["track", "beside", var x, var y, var u, var v] => Railway.PlaceBeside(Point(x, y), Point(u, v)),
            ["track", "double", "straight", var x, var y, var u, var v] => Railway.PlaceDoubleStraight(First(x, y), Last(u, v), grid, follow),
            ["track", "double", "curve", var x, var y, var u, var v, var s, var t] => Railway.PlaceDoubleCurve(First(x, y), Point(u, v), Last(s, t), grid, follow),
            ["track", "loop", var x, var y, var u, var v] => Railway.PlaceLoop(Point(x, y), Point(u, v)),
            ["track", "loop", var x, var y, var u, var v, var width] => Railway.PlaceLoop(Point(x, y), Point(u, v), int.Parse(width)),
            ["track", "circle", var x, var y, var u, var v] => Railway.PlaceCircle(Point(x, y), Point(u, v), grid),
            ["track", "undo"] => Railway.Undo(),
            ["land", "higher" or "lower" or "smooth", var x, var y] => Railway.Brush(BrushFrom(args[1]), Point(x, y)),
            ["land", "higher" or "lower" or "smooth", var x, var y, var size] => Railway.Brush(BrushFrom(args[1]), Point(x, y), int.Parse(size)),
            ["signal", "add", var x, var y] => Railway.AddSignal(Point(x, y)),
            ["signal", "add", var x, var y, "--towards", var u, var v] => Railway.AddSignal(Point(x, y), Point(u, v)),
            ["signal", "add", var x, var y, "--path", "--towards", var u, var v] => Railway.AddSignal(Point(x, y), Point(u, v), SignalKind.Path),
            ["signal", "add", var x, var y, "--path", "--towards", var u, var v, "--one-way"] => Railway.AddSignal(Point(x, y), Point(u, v), SignalKind.OneWayPath),
            ["signal", "turn", var x, var y] => Railway.TurnSignal(Point(x, y)),
            ["signal", "remove", var x, var y] => Railway.RemoveSignal(Point(x, y)),
            ["track", "remove", var x, var y] => Railway.RemoveTrack(Point(x, y)),
            ["track", "remove", var x, var y, var u, var v] => Railway.RemoveTrack(Point(x, y), Point(u, v)),
            ["yard", "add", var x, var y] => Railway.AddYard(Point(x, y)),
            ["yard", "remove", var id] => Railway.RemoveYard(int.Parse(id)),
            ["route", "create", .. var yards] => Railway.CreateRoute([.. yards.Select(StopFrom)]),
            ["route", "stops", var id, .. var yards] => Railway.ChangeRoute(int.Parse(id), [.. yards.Select(StopFrom)]),
            ["route", "name", var id] => Railway.RenameRoute(int.Parse(id), null),
            ["route", "name", var id, var name] => Railway.RenameRoute(int.Parse(id), name),
            ["route", "remove", var id] => Railway.RemoveRoute(int.Parse(id)),
            ["train", "route", var id, "none"] => Railway.RouteTrain(int.Parse(id), null),
            ["train", "route", var id, var route] => Railway.RouteTrain(int.Parse(id), int.Parse(route)),
            ["card", "choose", var card] => Railway.ChooseCard(CardFrom(card)),
            ["card", "use", var card] => Railway.UseCard(CardFrom(card), null),
            ["card", "use", var card, var target] => Railway.UseCard(CardFrom(card), int.Parse(target)),
            ["debug", "goods"] => Railway.AddTestGoods(),
            ["depot", "add", var x, var y] => Railway.AddDepot(Point(x, y)),
            ["depot", "remove", var id] => Railway.RemoveDepot(int.Parse(id)),
            ["train", "create", var depot] => Railway.CreateTrain(int.Parse(depot)),
            ["train", "engine", var id, "none"] => Railway.ChangeEngine(int.Parse(id), null),
            ["train", "engine", var id, var kind] => Railway.ChangeEngine(int.Parse(id), EngineFrom(kind)),
            ["train", "attach", var id, var goods] => Railway.ChangeWagons(int.Parse(id), ResourceFrom(goods), 1),
            ["train", "attach", var id, var goods, var count] => Railway.ChangeWagons(int.Parse(id), ResourceFrom(goods), Count(count)),
            ["train", "detach", var id, var goods] => Railway.ChangeWagons(int.Parse(id), ResourceFrom(goods), -1),
            ["train", "detach", var id, var goods, var count] => Railway.ChangeWagons(int.Parse(id), ResourceFrom(goods), -Count(count)),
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
            var resource = ResourceFrom(name);
            var list = text[end] == '-' ? unload : load;
            if (list.Contains(resource)) throw new InvalidDataException($"The stop {text} names {name} twice.");
            list.Add(resource);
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
        return JsonSerializer.Serialize(new Save(SaveVersion, Seed, Tick, Railway.Capture(), Roads), Options);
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
            return new(save.Seed, Railway.Restore(save.Railway, save.Tick, save.Seed), save.Roads, save.Tick);
        }
        catch (Exception e) when (e is JsonException or ArgumentException or OverflowException)
        {
            throw new InvalidDataException($"The save is damaged. {e.Message}", e);
        }
    }
}
