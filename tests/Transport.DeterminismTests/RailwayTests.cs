using System.Text.Json.Nodes;
using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

// Checks for track, signals, blocks and ways. Small layouts compare against distances worked out by hand.
// Random layouts compare against slower independent calculations that use only the geometry of the track.
internal static class RailwayTests
{
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine($"PASS {name}");
    }

    private static Railway Build(params (int X, int Y, int X2, int Y2)[] tracks) => Build(null, tracks);
    private static Railway Build(RailScenario? rules, params (int X, int Y, int X2, int Y2)[] tracks)
    {
        var railway = new Railway(rules);
        foreach (var (x, y, x2, y2) in tracks)
            if (railway.Place(new(x, y), new(x2, y2)) is { } error) throw new Exception($"{x},{y} to {x2},{y2}: {error}");
        return railway;
    }

    private static void Signal(Railway railway, int x, int y, (int X, int Y)? towards = null)
    {
        if (railway.AddSignal(new(x, y), towards is { } t ? new(t.X, t.Y) : null) is { } error) throw new Exception(error);
    }

    // A straight from 0 to 600 with a second track 28 m beside it, joined at x = 150 and x = 450.
    private static Railway PassingLoop() =>
        Build((0, 0, 600, 0), (150, 0, 190, 14), (190, 14, 230, 28), (230, 28, 370, 28), (370, 28, 450, 0));
    private static readonly (int X, int Y)[] LoopSignals = [(200, 0), (400, 0), (235, 28), (365, 28)];

    // A straight with a turning loop. Trains heading east come back to x = 120 heading west.
    private static Railway TurningLoop() =>
        Build((0, 0, 200, 0), (200, 0, 260, 60), (260, 60, 200, 120), (200, 120, 120, 0));

    private static int BlockAt(Railway r, int x, int y)
    {
        var route = r.Map.Pieces.Where(p => r.Tracks[p.Track].Path.Nearest(x, y) is var (mm, off) && off < 0.5 && mm > p.FromMm && mm < p.ToMm);
        return route.Single().Block;
    }

    internal static void Run()
    {
        Building();
        BlocksAndSignals();
        Ways();
        Saves();
        Styles();
        Curves();
        Guided();
        RandomLayouts();
    }

    private static void Building()
    {
        var empty = new Railway();
        Check(empty.Undo() != null && empty.AddSignal(new(0, 0)) != null && empty.FindRoute(new(0, 0), new(9, 9)).Error != null &&
            empty.Map.BlockCount == 0, "empty world explains missing track");
        Check(empty.Preview(new(0, 0), new(7, 0)).Error!.Contains("Minimum length") && empty.Preview(new(0, 0), new(8, 0)).Valid &&
            empty.Tracks.IsEmpty, "minimum length and read-only preview");

        var line = Build((0, 0, 200, 0));
        Check(line.Tracks[0] is { Start: null, End: null, Path.LengthMm: 200000 }, "open track joins nothing");
        Check(line.Place(new(202, 1), new(260, 20)) == null && line.Tracks[1].Start == new TrackPoint(0, 200000) &&
            line.Tracks[1].Path.PointAt(0) == line.Tracks[0].Path.PointAt(200000) && line.Tracks[1].Path.Spans[0].Curvature > 0,
            "extend smoothly from a snapped end");
        Check(line.Place(new(100, 0), new(140, 20)) == null && line.Tracks[2].Start == new TrackPoint(0, 100000) &&
            line.Place(new(100, 0), new(60, 20)) == null && line.Tracks[3].Start == new TrackPoint(0, 100000) &&
            line.Place(new(100, 0), new(140, -20)) == null, "junction in the middle of track, several from one point and to either side");
        Check(line.Place(new(50, 40), new(50, -40)) == "Track overlap" && line.Place(new(20, 3), new(20, 50))!.Contains("Minimum radius") && line.Tracks.Length == 5,
            "crossing or turning too sharply is refused without changing anything");
        Check(Build((0, 0, 200, 0)).Place(new(100, 0), new(140, 6))!.Contains("Curve away") &&
            Build((0, 0, 200, 0)).Place(new(100, 0), new(140, 0))!.Contains("overlap") &&
            Build((0, 0, 200, 0)).Place(new(100, 0), new(110, 0)) != null, "a branch must leave its track");
        Check(Build((0, 0, 200, 0)).Place(new(200, 0), new(240, 40)) == null &&
            Build((0, 0, 200, 0)).Place(new(200, 0), new(229, 29))!.Contains("Minimum radius"), "both sides of the minimum radius");

        var onCurve = Build((0, 0, 100, 0), (100, 0, 200, 60));
        var middle = onCurve.Tracks[1].Path.PointAt(60000);
        Check(onCurve.Place(new((int)Math.Round(middle.X), (int)Math.Round(middle.Y)), new((int)middle.X + 50, (int)middle.Y - 5)) == null &&
            onCurve.Tracks[2].Start!.Value.Track == 1, "junction in the middle of a curve");

        var toEnd = Build((0, 0, 200, 0), (300, 40, 200, 0));
        Check(toEnd.Tracks[1] is { Start: null, End: { Track: 0, AtMm: 200000 } } && toEnd.Tracks[1].Path.PointAt(0) is var origin &&
            double.Hypot(origin.X - 300, origin.Y - 40) < 0.005, "build towards an existing end");
        var gap = Build((0, 0, 100, 0), (160, 0, 300, 0), (100, 0, 160, 0));
        Check(gap.Tracks[2] is { Start: not null, End: not null, Path.Spans.Length: 1 } && gap.Map.BlockCount == 1, "close a gap");

        // Track from 12 m before an open end that heads the same way and would cover it.
        var stub = Build((0, 0, 200, 0), (240, 14, 300, 60));
        Check(stub.Place(new(188, 0), new(240, 14)) is { } covered && covered.Contains("overlap") &&
            stub.Place(new(200, 0), new(240, 14)) == null, "new track cannot cover an open end beside its junction");

        var loop = PassingLoop();
        Check(loop.Tracks[4] is { Start: { Track: 3 }, End: { Track: 0, AtMm: 450000 }, Path.Spans.Length: 2 }, "track rejoins a straight");
        Check(loop.Undo() == null && loop.Undo() == null && loop.Tracks.Length == 3, "undo track one piece at a time");
        var turning = TurningLoop();
        Check(turning.Tracks[3].End == new TrackPoint(0, 120000) && turning.Map.BlockCount == 1, "turning loop rejoins its own line");

        var bounded = new RailScenario { Width = 200, Height = 100 };
        Check(Build(bounded, (-100, 50, 100, 50)).Tracks.Length == 1 && new Railway(bounded).Place(new(-101, 0), new(0, 0)) == "Outside build area" &&
            Build(bounded, (0, 0, 80, 0)).Place(new(80, 0), new(80, 40)) != null, "map edge applies to ends and curves");
        var tight = new RailScenario { MinRadius = 15, Snap = 2, MinTrack = 4 };
        Check(Build(tight, (0, 0, 200, 0)).Place(new(200, 0), new(220, 20)) == null && Build(tight, (0, 0, 4, 0)).Tracks.Length == 1 &&
            Build(tight, (0, 0, 200, 0), (203, 8, 260, 8)).Tracks[1].Start == null, "custom rules");
        var far = Build((-50000, 0, 50000, 0));
        Check(far.Tracks[0].Path.LengthMm == 100000000 && !far.Preview(new(1234, -50000), new(1234, 50000)).Valid &&
            far.Place(new(40000, 0), new(40040, 14)) == null, "100 km straight is one record and accepts a junction");
        var pine = Session.PineCrossing();
        Check(pine.Railway.Tracks.Length == 4 && pine.Railway.Map.BlockCount == 1 && pine.Railway.Undo() == null, "Pine Crossing is ordinary track");
        var scenery = Preview.World(12345, true, [.. PassingLoop().Tracks.Select(t => t.Path)]);
        Check(ForestGenerator.Sample(scenery, Preview.Bounds).Count() < ForestGenerator.Sample(scenery with { Built = [] }, Preview.Bounds).Count(),
            "built track clears scenery");
    }

    private static void BlocksAndSignals()
    {
        var line = Build((0, 0, 200, 0));
        Check(line.Map.BlockCount == 1, "track without signals is one block");
        Signal(line, 100, 3);
        Check(line.Map.BlockCount == 2 && line.Map.Pieces.Select(p => (p.FromMm, p.ToMm, p.Block)).SequenceEqual([(0, 100000, 0), (100000, 200000, 1)]),
            "a signal in the middle makes two blocks");
        Check(line.AddSignal(new(100, 0)) == "There is already a signal here." && line.AddSignal(new(0, 0))!.Contains("beside") &&
            line.AddSignal(new(50, 5)) != null && line.AddSignal(new(50, 0), new(50, 30)) != null && line.Signals.Length == 1,
            "signals need track, a free place and a direction along it");
        Check(line.AddSignal(new(101, 0)) == null && line.Map.BlockCount == 3, "no minimum distance between signals");
        Check(line.Place(new(100, 0), new(140, 20))!.Contains("signal") && line.RemoveSignal(new(100, 0)) == null &&
            line.Signals.Single().At.AtMm == 101000 && line.Place(new(100, 0), new(140, 20)) == null, "a junction cannot replace a signal");
        Signal(line, 140, 20 - 1);
        Check(line.Undo()!.Contains("signals") && line.RemoveSignal(new(139, 19)) == null && line.Undo() == null &&
            line.RemoveSignal(new(0, 0)) != null, "remove signals before the track under them");

        var loop = PassingLoop();
        Check(loop.Map.BlockCount == 1, "passing loop without signals is one block");
        foreach (var (x, y) in LoopSignals[..2]) Signal(loop, x, y);
        Check(loop.Map.BlockCount == 2 && BlockAt(loop, 50, 0) == BlockAt(loop, 300, 28) && BlockAt(loop, 50, 0) == BlockAt(loop, 550, 0),
            "signals on one track of a loop leave the other joined to the line");
        foreach (var (x, y) in LoopSignals[2..]) Signal(loop, x, y);
        Check(loop.Map.BlockCount == 4 && new[] { BlockAt(loop, 50, 0), BlockAt(loop, 300, 0), BlockAt(loop, 300, 28), BlockAt(loop, 550, 0) }.Distinct().Count() == 4,
            "signals at both ends of both tracks give four blocks");
        Check(loop.Map.Pieces.Sum(p => p.LengthMm) == loop.Tracks.Sum(t => t.Path.LengthMm), "blocks cover all track once");
        Check(Build((0, 0, 100, 0), (0, 50, 100, 50)).Map.BlockCount == 2, "separate lines are separate blocks");
    }

    private static void Ways()
    {
        static long? Length(Railway r, int x, int y, int x2, int y2, (int X, int Y)? towards = null) =>
            r.FindRoute(new(x, y), new(x2, y2), towards is { } t ? new(t.X, t.Y) : null).Route?.LengthMm;

        var line = Build((0, 0, 200, 0));
        Check(Length(line, 20, 0, 150, 0) == 130000 && Length(line, 150, 0, 20, 0) == 130000 && Length(line, 20, 0, 20, 0) == 0 &&
            Length(line, 20, 0, 150, 0, (0, 0)) == null, "straight way in either direction, but no reversing");

        var fork = Build((0, 0, 200, 0), (100, 0, 140, 20));
        long branch = fork.Tracks[1].Path.LengthMm;
        Check(Length(fork, 0, 0, 140, 20) == 100000 + branch && Length(fork, 140, 20, 0, 0) == 100000 + branch &&
            Length(fork, 200, 0, 140, 20) == null && Length(fork, 140, 20, 200, 0) == null, "a branch cannot be entered from behind");
        Check(Length(fork, 0, 0, 100, 0) == 100000 && Length(fork, 140, 20, 100, 0) == branch && Length(fork, 200, 0, 100, 0) == 100000 &&
            Length(fork, 100, 0, 140, 20) == branch, "a junction itself can start or end a way");

        var turning = TurningLoop();
        long round = turning.Tracks[1].Path.LengthMm + turning.Tracks[2].Path.LengthMm + turning.Tracks[3].Path.LengthMm;
        Check(Length(turning, 50, 0, 10, 0, (200, 0)) == 150000 + round + 110000 && Length(turning, 50, 0, 50, 0, (200, 0)) == 0 &&
            Length(turning, 50, 0, 10, 0) == 40000, "a turning loop brings a train back");
        var legs = turning.FindRoute(new(50, 0), new(10, 0), new(200, 0)).Route!.Legs;
        Check(legs.Select(l => l.Track).SequenceEqual([0, 0, 1, 2, 3, 0]) && legs[^1] is { FromMm: 120000, ToMm: 10000 } && legs[0] is { FromMm: 50000, ToMm: 120000 },
            "a way lists every part in travel order");

        var loop = PassingLoop();
        foreach (var (x, y) in LoopSignals) Signal(loop, x, y);
        Check(Length(loop, 0, 0, 600, 0) == 600000 && Length(loop, 600, 0, 0, 0) == 600000, "two-way signals never close a way");
        // One-way signals give each direction its own track.
        foreach (var (x, y) in LoopSignals) Check(loop.RemoveSignal(new(x, y)) == null, $"remove signal {x},{y}");
        foreach (var (x, y) in LoopSignals) Signal(loop, x, y, y == 0 ? (600, 0) : (0, 28));
        long detour = 300000 + loop.Tracks.Skip(1).Sum(t => t.Path.LengthMm);
        Check(Length(loop, 0, 0, 600, 0) == 600000 && Length(loop, 600, 0, 0, 0) == detour && detour > 600000 &&
            Length(loop, 300, 0, 0, 0) == null && Length(loop, 300, 0, 600, 0) == 300000, "one-way signals separate directions");

        // The same signal on track built the other way round.
        var reversed = Build((200, 0, 0, 0));
        Signal(reversed, 100, 0, (200, 0));
        Check(reversed.Signals[0].Way == SignalWay.Backward && Length(reversed, 0, 0, 200, 0) == 200000 && Length(reversed, 200, 0, 0, 0) == null,
            "one-way signals do not depend on how track was built");

        // Turning changes the direction only. The signal keeps its exact place, however the point was chosen.
        var turned = Build((0, 0, 200, 70));
        Signal(turned, 100, 35);
        var place = turned.Signals[0].At;
        string Ways() => $"{Length(turned, 0, 0, 200, 70) != null} {Length(turned, 200, 70, 0, 0) != null}";
        var seen = new List<string>();
        for (int i = 0; i < 4; i++)
        {
            seen.Add(Ways());
            Check(turned.TurnSignal(new(102, 37)) == null && turned.Signals.Single().At == place && turned.Map.BlockCount == 2, $"turn signal {i + 1}");
        }
        Check(seen.SequenceEqual(["True True", "True False", "False True", "True True"]), "two-way, one way, the other way and two-way again");
        Check(turned.TurnSignal(new(50, 0)) != null && turned.SignalNear(new(50, 0)) < 0, "turning needs a signal nearby");
        var before = turned.Map;
        Check(turned.PreviewSignal(new(50, 17)) is { At: not null, Error: null } && turned.PreviewSignal(new(0, 0)) is { At: not null, Error: not null } &&
            turned.PreviewSignal(new(50, 90)) is { At: null, Error: not null } && ReferenceEquals(before, turned.Map), "read-only signal preview");
    }

    private static void Saves()
    {
        var session = new Session(7, new RailScenario { MinRadius = 25 });
        foreach (string command in new[] { "track build 0 0 600 0", "track build 150 0 190 14", "track build 190 14 230 28",
            "signal add 300 0 --towards 600 0", "signal add 100 0" }) session.Apply(command.Split(' '));
        session.Run(123);
        string json = session.ToJson();
        var loaded = Session.FromJson(json);
        Check(loaded.ToJson() == json && loaded.Tick == 123 && loaded.Seed == 7 && loaded.Railway.Rules.MinRadius == 25 &&
            loaded.Railway.Map.Pieces.SequenceEqual(session.Railway.Map.Pieces), "save and load at a nonzero tick");
        foreach (var game in new[] { session, loaded }) game.Apply(["track", "build", "230", "28", "370", "28"]);
        Check(loaded.ToJson() == session.ToJson(), "loaded railway accepts the same construction");

        void Damaged(string name, Action<JsonNode> change)
        {
            var node = JsonNode.Parse(json)!;
            change(node);
            try { Session.FromJson(node.ToJsonString()); }
            catch (InvalidDataException) { return; }
            throw new Exception($"Accepted a save with {name}");
        }
        Damaged("old format", n => n["Version"] = 8);
        Damaged("negative clock", n => n["Tick"] = -1);
        Damaged("no tracks", n => n["Railway"]!["Tracks"] = null);
        Damaged("a missing track", n => n["Railway"]!["Tracks"]![0] = null);
        Damaged("a lost joint", n => n["Railway"]!["Tracks"]![1]!["Start"] = null);
        Damaged("a moved joint", n => n["Railway"]!["Tracks"]![1]!["Start"]!["AtMm"] = 151000);
        Damaged("a joint to later track", n => n["Railway"]!["Tracks"]![1]!["Start"]!["Track"] = 2);
        Damaged("a joint off the track", n => n["Railway"]!["Tracks"]![1]!["Start"]!["AtMm"] = 600001);
        Damaged("bent track", n => n["Railway"]!["Tracks"]![1]!["Path"]!["Spans"]![0]!["Curvature"] = 0.5);
        Damaged("a signal on no track", n => n["Railway"]!["Signals"]![0]!["At"]!["Track"] = 9);
        Damaged("a signal at an end", n => n["Railway"]!["Signals"]![0]!["At"]!["AtMm"] = 600000);
        Damaged("a signal on a junction", n => n["Railway"]!["Signals"]![0]!["At"]!["AtMm"] = 150000);
        Damaged("two signals in one place", n => n["Railway"]!["Signals"]![0]!["At"]!["AtMm"] = 100000);
        Damaged("an unknown direction", n => n["Railway"]!["Signals"]![0]!["Way"] = "Sideways");
        Damaged("a missing signal", n => n["Railway"]!["Signals"]![0] = null);
        Damaged("invalid rules", n => n["Railway"]!["Rules"]!["MinRadius"] = 0);
        Damaged("unknown content", n => n["Trains"] = 1);
        Damaged("an unknown style", n => n["Looks"]!["Style"] = "Swamp");
        Damaged("a numbered style", n => n["Looks"]!["Style"] = 1);
        Console.WriteLine("PASS reject 19 kinds of damaged or outdated saves");
    }

    // The seed chooses the look of a map unless the player does. Two maps that differ only in style play alike.
    private static void Styles()
    {
        var counts = new int[MapStyles.Count];
        for (uint seed = 0; seed < 30000; seed++) counts[(int)new Session(seed).Style]++;
        Check(counts.All(c => c is > 9600 and < 10400), "every style is about equally likely");
        Check(Enum.GetValues<MapStyle>().Length == MapStyles.Count && Enum.GetValues<MapStyle>().All(s => MapStyles.Parse(s.Name()) == s), "every style has a name");
        Check(new Session(4000000000).Style == new Session(4000000000).Style, "a seed always gives the same style");
        foreach (string[] world in new[] { new[] { "--mountains", "flat" }, new[] { "--pine-crossing", "--craters", "none" } })
        {
            var games = Enum.GetValues<MapStyle>().Select(s => Session.Create(["--seed", "5", "--style", s.Name(), .. world])).ToArray();
            for (int i = 0; i < games.Length; i++)
            {
                foreach (string command in new[] { "track build 0 300 600 300", "signal add 300 300", "depot add 0 300", "depot add 600 300",
                    "train create 1", "train attach 1 locomotive", "train attach 1 open 3", "train send 1 2" }) games[i].Apply(command.Split(' '));
                games[i].Run(400);
                games[i] = Session.FromJson(games[i].ToJson());
                games[i].Run(333);
                Check(games[i].Style == (MapStyle)i, "a chosen style survives saving");
            }
            var states = games.Select(g => JsonNode.Parse(g.ToJson())!.AsObject()).ToArray();
            foreach (var state in states) Check(state.Remove("Looks"), "looks stand apart in a save");
            Check(states.Select(s => s.ToJsonString()).Distinct().Count() == 1, "style never changes the game");
            Check(Session.FromJson(states[0].ToJsonString()).Style == MapStyles.Of(5), "without looks the seed decides");
        }
        Console.WriteLine("PASS map styles from the seed, by choice and through saves");
    }

    private static void Curves()
    {
        var rng = new Random(5);
        int found = 0;
        for (int i = 0; i < 20000; i++)
        {
            var a = new RailPose(rng.Next(-300, 300), rng.Next(-300, 300), rng.NextDouble() * Math.Tau);
            var b = new RailPose(rng.Next(-300, 300), rng.Next(-300, 300), rng.NextDouble() * Math.Tau);
            if (RailCurve.Between(a, b) is not { } path) continue;
            found++;
            if (path.PointAt(0) != a || !RailCurve.Meets(path.PointAt(path.LengthMm), b)) throw new Exception($"Curve {i} misses its ends");
            var back = path.Reversed();
            if (back.LengthMm != path.LengthMm || !RailCurve.Meets(back.PointAt(back.LengthMm), a.Reversed)) throw new Exception($"Reversed curve {i}");
            // The nearest point must beat every sampled one.
            double x = rng.Next(-300, 300), y = rng.Next(-300, 300);
            var near = path.Nearest(x, y);
            for (long mm = 0; mm <= path.LengthMm; mm += Math.Max(1, path.LengthMm / 50))
                if (path.PointAt(mm) is var p && double.Hypot(p.X - x, p.Y - y) < near.Distance - 0.002) throw new Exception($"Nearest point {i}");
        }
        Check(found > 19000, $"{found} random curves meet both ends smoothly");
    }

    // Straight track and bends of 90 degrees along guiding lines in whole steps.
    private static void Guided()
    {
        string? Curve(Railway r, int x, int y, int u, int v, int s, int t) => r.PlaceCurve(new(x, y), new(u, v), new(s, t));
        // Clicks need not be exact. These draw a circle of 50 m.
        var circle = new Railway();
        Check(Curve(circle, 3, -4, 48, 6, 52, 53) == null && Curve(circle, 50, 50, 50, 100, 0, 100) == null &&
            Curve(circle, 0, 100, -50, 100, -50, 50) == null && Curve(circle, -50, 50, -50, 0, 0, 0) == null &&
            circle.Tracks.All(t => t.Path.Spans.All(s => Math.Abs(1 / s.Curvature - 50) < 0.01)) && circle.Tracks[3] is { Start.Track: 2, End: { Track: 0, AtMm: 0 } },
            "four equal bends close a perfect circle");

        foreach (var (first, second) in new[] { (50, 80), (80, 50), (30, 30), (100, 330), (60, 120), (120, 60), (400, 200) })
        {
            var plan = new Railway().PreviewCurve(new(0, 0), new(first, 0), new(first, second));
            var spans = plan.Path!.Spans;
            // Every point lies on the ellipse, and the bend only grows or only fades.
            double worst = Enumerable.Range(0, 200).Max(i => plan.Path.PointAt(plan.Path.LengthMm * i / 200) is var p ?
                Math.Abs(double.Hypot(p.X / first, (p.Y - second) / second) - 1) : 0);
            var radii = spans.Select(s => 1 / s.Curvature).ToArray();
            if (!plan.Valid || worst > 0.005 || !radii.Zip(radii.Skip(1)).All(p => first <= second ? p.First <= p.Second + 1e-6 : p.First >= p.Second - 1e-6) ||
                !RailCurve.Meets(plan.Path.PointAt(plan.Path.LengthMm), new(first, second, Math.PI / 2))) throw new Exception($"Bend {first} {second}: {plan.Error} {worst} {string.Join(" ", radii)}");
        }
        Proposal Lines(RailScenario rules, int first, int second) => new Railway(rules).PreviewCurve(new(0, 0), new(first, 0), new(first, second));
        Check(Lines(new(), 50, 90).Error == "Minimum radius 30 m. Here it would be 27 m" && !Lines(new(), 20, 20).Valid && !Lines(new(), 100, 340).Valid &&
            Lines(new() { MinRadius = 27 }, 50, 90).Valid && Lines(new() { MinRadius = 20 }, 20, 20).Valid, "both sides of the tightest bend");

        // Two branches meet in the middle and give a symmetrical junction, at any size.
        foreach (int size in new[] { 30, 50, 100, 300, 1000 })
        {
            var tee = Build((-2000, 0, 2000, 0));
            Check(Curve(tee, -size, 0, 0, 0, 0, size) == null && tee.PlaceStraight(new(0, size), new(0, size + 60)) == null &&
                Curve(tee, size, 0, 0, 0, 0, size) == null && tee.Tracks[1].Path.LengthMm == tee.Tracks[3].Path.LengthMm &&
                tee.Tracks[3].End == new TrackPoint(1, tee.Tracks[1].Path.LengthMm) && tee.Map.BlockCount == 1, $"symmetrical junction of {size} m");
        }
        var stub = Build((-200, 0, 200, 0));
        Check(Curve(stub, -50, 0, 0, 0, 0, 50) == null && Curve(stub, 50, 0, 0, 0, 0, 50)!.StartsWith("Lay the track beyond this point first") &&
            stub.PlaceStraight(new(100, 100), new(100, 0)) == "Other track crosses here in another direction", "a guided end joins only what trains can follow");

        // The step and the angle belong to the scenario.
        var guide = new Railway().Aim(new(14, 16), new(100, 60));
        Check(guide is { At: null, First: 100, Start: { X: 10, Y: 20 } } && Math.Abs(guide.Start.Angle - Math.PI / 6) < 1e-9, "open ground has steps of 10 m and 15 degrees");
        guide = new Railway(new() { Step = 8, StepAngle = 45 }).Aim(new(14, 16), new(104, 40), new(100, -64));
        Check(guide is { First: 88, Side: -1, Start: { X: 16, Y: 16, Angle: 0 } } && guide.Second == 80, "other steps from the scenario");
        var line = Build((0, 0, 203, 0));
        guide = line.Aim(new(57, 3), new(10, 30));
        Check(guide is { At: { Track: 0, AtMm: 60000 }, First: 50 } && Math.Abs(Math.Abs(guide.Start.Angle) - Math.PI) < 1e-9 && line.Aim(new(201, 1), new(300, 50)).Start.X == 203 &&
            line.Aim(new(201, 1), new(0, 50)).Start.Angle == 0, "guides follow existing track and prefer its ends");
        Check(!line.PreviewStraight(new(60, 0), new(100, 0)).Valid && !new Railway().PreviewCurve(new(int.MinValue, 0), new(int.MaxValue, 0), new(0, int.MaxValue)).Valid, "guides on top of track and very far away");

        // Joined track may stay close until it has separated, but it has to separate.
        Check(Build((0, 0, 400, 0)).Place(new(100, 0), new(200, 50)) == null && Build((0, 0, 1000, 0)).Place(new(100, 0), new(300, 20)) == null &&
            Build((0, 0, 1000, 0)).Place(new(100, 0), new(300, 5))!.Contains("Curve away") &&
            Build((0, 0, 400, 0), (100, 0, 200, 50)).Place(new(100, 0), new(200, 56))!.Contains("Curve away"), "wide branches need only separate");
    }

    private static void RandomLayouts()
    {
        int joined = 0, twice = 0, ways = 0, none = 0, signals = 0;
        Parallel.For(0, 150, seed =>
        {
            var rng = new Random(seed);
            var session = new Session((uint)seed);
            var railway = session.Railway;
            BuildPoint Any()
            {
                if (railway.Tracks.IsEmpty || rng.Next(4) == 0) return new(rng.Next(-250, 251), rng.Next(-250, 251));
                var path = railway.Tracks[rng.Next(railway.Tracks.Length)].Path;
                var p = path.PointAt(rng.Next(3) switch { 0 => 0, 1 => path.LengthMm, _ => rng.NextInt64(path.LengthMm + 1) });
                return new((int)Math.Round(p.X), (int)Math.Round(p.Y));
            }
            for (int i = 0; i < 160; i++)
            {
                string before = session.ToJson();
                var (a, b) = (Any(), Any());
                int action = rng.Next(20);
                string? error = action < 9 ? railway.Place(a, b) : action < 12 ? railway.PlaceCurve(a, b, Any()) : action < 15 ? railway.PlaceStraight(a, b) : action < 17 ? railway.AddSignal(a) :
                    action < 19 ? railway.AddSignal(a, b) : rng.Next(3) switch { 0 => railway.RemoveSignal(a), 1 => railway.TurnSignal(a), _ => railway.Undo() };
                if (error != null && session.ToJson() != before) throw new Exception($"Seed {seed} step {i}: refused change altered the railway");
            }
            string json = session.ToJson();
            if (Session.FromJson(json).ToJson() != json) throw new Exception($"Seed {seed}: reload differs");
            Interlocked.Add(ref joined, railway.Tracks.Count(t => t.Start != null || t.End != null));
            Interlocked.Add(ref twice, railway.Tracks.Count(t => t.Start != null && t.End != null));
            Interlocked.Add(ref signals, railway.Signals.Length);
            CheckClearance(railway, seed);
            CheckBlocks(railway, seed);
            for (int i = 0; i < 40 && !railway.Tracks.IsEmpty; i++)
            {
                TrackPoint Pick() => rng.Next(railway.Tracks.Length) is var t ? new(t, rng.NextInt64(railway.Tracks[t].Path.LengthMm + 1)) : default;
                var (from, to) = (Pick(), Pick());
                double? towards = rng.Next(2) == 0 ? rng.NextDouble() * Math.Tau : null;
                var route = railway.Map.FindRoute(from, to, towards);
                long? expected = Slowly(railway, from, to, towards);
                if (route?.LengthMm != expected) throw new Exception($"Seed {seed} way {i}: {route?.LengthMm} instead of {expected}");
                if (route == null) { Interlocked.Increment(ref none); continue; }
                Interlocked.Increment(ref ways);
                CheckRoute(railway, route, from, to, seed);
            }
        });
        Check(joined > 700 && twice > 300 && ways > 1000 && none > 200 && signals > 300,
            $"150 random railways, {joined} joined tracks, {twice} at both ends, {signals} signals, {ways} ways found and {none} impossible");
    }

    // Track may come close only from a joined end until it has separated.
    private static void CheckClearance(Railway r, int seed)
    {
        for (int i = 0; i < r.Tracks.Length; i++)
        {
            var (path, start, end, _, _) = r.Tracks[i];
            bool Beside(long mm) => path.PointAt(mm) is var p && Enumerable.Range(0, i).Any(j => r.Tracks[j].Path.Within(p.X, p.Y, r.Rules.TrackSpacing));
            long first = 0, last = path.LengthMm;
            if (start != null) while (first < path.LengthMm && Beside(first)) first += 100;
            if (end != null) while (last > 0 && Beside(last)) last -= 100;
            for (long mm = first; mm <= last; mm += 700)
            {
                var p = path.PointAt(mm);
                for (int j = 0; j < i; j++)
                    if (r.Tracks[j].Path.Nearest(p.X, p.Y).Distance < r.Rules.TrackSpacing - 0.6)
                        throw new Exception($"Seed {seed}: tracks {j + 1} and {i + 1} overlap");
            }
        }
    }

    // Floods the railway in short steps, using positions on the ground to find what is connected.
    private static void CheckBlocks(Railway r, int seed)
    {
        var parent = new Dictionary<(int, int), (int, int)>();
        (int, int) Find((int, int) x) { while (parent[x] != x) x = parent[x]; return x; }
        // Cell k of a track lies between its sorted signals k - 1 and k.
        var cuts = r.Tracks.Select((_, t) => r.Signals.Where(s => s.At.Track == t).Select(s => s.At.AtMm).Order().ToArray()).ToArray();
        for (int t = 0; t < cuts.Length; t++)
            for (int k = 0; k <= cuts[t].Length; k++) parent[(t, k)] = (t, k);
        for (int t = 0; t < cuts.Length; t++)
            foreach (long mm in new[] { 0, r.Tracks[t].Path.LengthMm })
            {
                var p = r.Tracks[t].Path.PointAt(mm);
                for (int o = 0; o < cuts.Length; o++)
                    if (o != t && r.Tracks[o].Path.Nearest(p.X, p.Y) is var (at, off) && off < 0.02)
                        parent[Find((t, mm == 0 ? 0 : cuts[t].Length))] = Find((o, cuts[o].Count(c => c < at)));
            }
        var names = new Dictionary<(int, int), int>();
        foreach (var piece in r.Map.Pieces)
        {
            var root = Find((piece.Track, cuts[piece.Track].Count(c => c <= piece.FromMm)));
            if (!names.TryAdd(root, piece.Block) && names[root] != piece.Block) throw new Exception($"Seed {seed}: block split");
        }
        if (names.Values.Distinct().Count() != names.Count || names.Count != r.Map.BlockCount) throw new Exception($"Seed {seed}: blocks merged");
    }

    // Shortest way by repeated relaxation over places and headings on the ground, without the map.
    private static long? Slowly(Railway r, TrackPoint from, TrackPoint to, double? towards)
    {
        var stops = r.Tracks.Select((t, i) => new SortedSet<long>(r.Signals.Where(s => s.At.Track == i).Select(s => s.At.AtMm)) { 0, t.Path.LengthMm }).ToArray();
        foreach (var joint in r.Tracks.SelectMany(t => new[] { t.Start, t.End }).OfType<TrackPoint>().Append(from).Append(to)) stops[joint.Track].Add(joint.AtMm);
        var edges = new List<(int Track, long A, long B)>();
        for (int t = 0; t < stops.Length; t++)
            foreach (var (a, b) in stops[t].Zip(stops[t].Skip(1))) { edges.Add((t, a, b)); edges.Add((t, b, a)); }
        RailPose Pose(int t, long mm, bool backward) => r.Tracks[t].Path.PointAt(mm) is var p && backward ? p.Reversed : p;
        var starts = edges.Select(e => Pose(e.Track, e.A, e.A > e.B)).ToArray();
        var ends = edges.Select(e => Pose(e.Track, e.B, e.A > e.B)).ToArray();
        bool SamePlace(TrackPoint a, TrackPoint b) => RailMap.Resolve(r.Tracks, a) == RailMap.Resolve(r.Tracks, b);
        if (SamePlace(from, to)) return 0;
        bool Closed((int Track, long A, long B) e) => r.Signals.Any(s => s.At == new TrackPoint(e.Track, e.B) &&
            s.Way == (e.A < e.B ? SignalWay.Backward : SignalWay.Forward));
        var next = edges.Select((e, i) => Closed(e) ? [] : Enumerable.Range(0, edges.Count).Where(j =>
            SamePlace(new(e.Track, e.B), new(edges[j].Track, edges[j].A)) && Math.Cos(ends[i].Angle - starts[j].Angle) > 0.99).ToArray()).ToArray();
        var cost = new long[edges.Count];
        for (int i = 0; i < cost.Length; i++)
            cost[i] = SamePlace(from, new(edges[i].Track, edges[i].A)) && (towards is not { } h || Math.Cos(starts[i].Angle - h) > 1e-9) ? 0 : long.MaxValue;
        for (bool again = true; again;)
        {
            again = false;
            for (int i = 0; i < cost.Length; i++)
                if (cost[i] != long.MaxValue)
                    foreach (int j in next[i])
                        if (cost[i] + Math.Abs(edges[i].B - edges[i].A) is var c && c < cost[j]) { cost[j] = c; again = true; }
        }
        long best = long.MaxValue;
        for (int i = 0; i < cost.Length; i++)
            if (cost[i] != long.MaxValue && SamePlace(to, new(edges[i].Track, edges[i].B))) best = Math.Min(best, cost[i] + Math.Abs(edges[i].B - edges[i].A));
        return best == long.MaxValue ? null : best;
    }

    private static void CheckRoute(Railway r, RailRoute route, TrackPoint from, TrackPoint to, int seed)
    {
        if (route.Legs.IsEmpty) return;
        RailPose Heading(RouteLeg leg, long mm) => r.PoseAt(new(leg.Track, mm)) is var p && leg.ToMm < leg.FromMm ? p.Reversed : p;
        bool At(RailPose p, TrackPoint q) => r.PoseAt(q) is var o && double.Hypot(p.X - o.X, p.Y - o.Y) < 0.02;
        if (route.Legs.Sum(l => Math.Abs(l.ToMm - l.FromMm)) != route.LengthMm || !At(Heading(route.Legs[0], route.Legs[0].FromMm), from) ||
            !At(Heading(route.Legs[^1], route.Legs[^1].ToMm), to)) throw new Exception($"Seed {seed}: way has wrong ends or length");
        foreach (var (a, b) in route.Legs.Zip(route.Legs.Skip(1)))
            if (!RailCurve.Meets(Heading(a, a.ToMm), Heading(b, b.FromMm))) throw new Exception($"Seed {seed}: way is broken or reverses");
    }
}
