using Transport.Simulation;
using Transport.Presentation;
using System.Text.Json;
using Transport.World;

static void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine($"PASS {name}");
}

var world = new ScenerySnapshot(12345, 1, [new Forest(0, 0, 180, 58291, 80, 1)], []);
var bounds = new Window(-701, -507, 700, 609);
Tree[] Sample(ScenerySnapshot d) => ForestGenerator.Sample(d, bounds).ToArray();
var baseline = Sample(world);
Check(baseline.Length > 0 && baseline.DistinctBy(t => (t.X,t.Y)).Count() == baseline.Length,
    "unique positions");
Check(Sample(world with { Planted = [] }).Length > 0, "seed-only forests");
Check(!baseline.SequenceEqual(Sample(world with { Seed = 44 })), "different seeds");

foreach (int size in new[] { 73, 256, 511 })
{
    var chunks = new List<Window>();
    for (int y = bounds.Bottom; y < bounds.Top; y += size)
    for (int x = bounds.Left; x < bounds.Right; x += size)
        chunks.Add(new Window(x, y, Math.Min(bounds.Right, x + size), Math.Min(bounds.Top, y + size)));
    chunks.Reverse();
    var parts = chunks.AsParallel().SelectMany(w => ForestGenerator.Sample(world, w)).ToArray();
    Check(parts.Length == baseline.Length && parts.ToHashSet().SetEquals(baseline), $"parallel chunks {size}");
}

var line = new Corridor(-300, -300, 300, 300, 8, Structure.Surface);
var built = world with { Tracks = [line] };
var filtered = Sample(built);
Check(filtered.Length < baseline.Length && filtered.SequenceEqual(baseline.Where(t => !line.Excludes(t))),
    "surface clears only corridor");
var copy = JsonSerializer.Deserialize<ScenerySnapshot>(JsonSerializer.Serialize(built))!;
Check(filtered.SequenceEqual(Sample(copy)), "save/load");
Check(baseline.SequenceEqual(Sample(copy with { Tracks = [] })), "demolition restores forest");
var tunnel = line with { Kind = Structure.Tunnel };
var bridge = line with { Kind = Structure.Bridge, Clearance = 14 };
Check(baseline.SequenceEqual(Sample(world with { Tracks = [tunnel] })), "tunnel");
var elevated = Sample(world with { Tracks = [bridge] });
Check(elevated.Length > filtered.Length && elevated.Length < baseline.Length, "bridge clearance");
Check(filtered.SequenceEqual(Sample(world with { Tracks = [bridge, tunnel, line] })), "overlap");
try
{
    Sample(world with { Version = 2 });
    throw new Exception("Unknown version accepted");
}
catch (NotSupportedException) { Console.WriteLine("PASS version guard"); }
Check(baseline.Length == 6387 && baseline[0] == new Tree(-638, -507, 7, 153, 0, 161), "v1 reference");

var diagonal = new Corridor(0, 0, 69, 92, 5, Structure.Surface);
var boundary = new Tree(67, 81, 10, 0, 0, 0);
Check(diagonal.Excludes(boundary) && new Corridor(69, 92, 0, 0, 5, Structure.Surface).Excludes(boundary),
    "inclusive diagonal boundary in either direction");

var extreme = new Corridor(int.MinValue, int.MinValue, int.MaxValue, int.MaxValue, int.MaxValue, Structure.Surface);
Check(!extreme.Excludes(boundary with { X = int.MinValue, Y = int.MaxValue }) &&
      extreme.Excludes(boundary with { X = 0, Y = 0 }), "full coordinate range");

// Integer 3-4-5 triangles provide a known normal distance without reusing the sampler.
for (int length = 2; length <= 80; length++)
for (int step = 1; step < length; step++)
{
    var edge = new Corridor(0, 0, 3 * length, 4 * length, 5, Structure.Surface);
    var reverse = new Corridor(edge.X2, edge.Y2, 0, 0, 5, Structure.Surface);
    for (int offset = -2; offset <= 2; offset++)
    {
        var p = boundary with { X = 3 * step + 4 * offset, Y = 4 * step - 3 * offset };
        bool expected = Math.Abs(offset) <= 1;
        if (edge.Excludes(p) != expected || reverse.Excludes(p) != expected)
            throw new Exception($"Clearance length={length}, step={step}, offset={offset}");
    }
}
Console.WriteLine("PASS 15,800 diagonal cases in both directions");

for (int seed = 0; seed < 256; seed++)
{
    var rng = new Random(seed);
    int x = rng.Next(-4096, 4096), y = rng.Next(-4096, 4096);
    int cut = x + rng.Next(-89, 90);
    var box = new Window(x - 90, y - 90, x + 90, y + 90);
    var island = new Forest(x, y, rng.Next(45, 170), (uint)rng.Next(), rng.Next(40, 101), 1);
    var original = new ScenerySnapshot((uint)seed, 1, [island], []);
    var track = new Corridor(x - 90, y, x + 90, y, rng.Next(1, 25), Structure.Surface);
    var edited = original with { Tracks = [track] };
    var loaded = JsonSerializer.Deserialize<ScenerySnapshot>(JsonSerializer.Serialize(edited))!;
    var before = ForestGenerator.Sample(original, box).ToArray();
    var expected = before.Where(t => Math.Abs(t.Y - y) > track.HalfWidth).ToHashSet();
    var halves = ForestGenerator.Sample(loaded, box with { Left = cut })
        .Concat(ForestGenerator.Sample(loaded, box with { Right = cut })).ToArray();
    if (halves.Length != expected.Count || !expected.SetEquals(halves) ||
        !before.SequenceEqual(ForestGenerator.Sample(loaded with { Tracks = [] }, box)))
        throw new Exception($"Edit, split or restoration failed for seed {seed}");
}
Console.WriteLine("PASS 256 seeded edit, split, save/load and demolition scenarios");

Check(typeof(Corridor).Assembly != typeof(ForestGenerator).Assembly &&
    !typeof(Corridor).Assembly.GetReferencedAssemblies().Any(a => a.Name!.StartsWith("Godot") ||
        a.Name.StartsWith("Transport.Presentation")), "world independent of scenery and Godot");
Check(typeof(ForestGenerator).Assembly.GetReferencedAssemblies().All(a => !a.Name!.StartsWith("Godot")),
    "presentation independent of Godot");

var route = FreightShuttle.PineCrossing;
Check(route.At(0).CentreMm == 54000 && route.At(9000).CentreMm == 144000, "constant speed outbound");
Check(route.At(18000).Stopped && route.At(20999).CentreMm == 234000 &&
      route.At(21000).SpeedMmPerSecond == -10000, "east dwell and reverse");
Check(route.At(39000).Stopped && route.At(41999).CentreMm == 54000 &&
      route.At(42000) == route.At(0), "west dwell and restart");
Check(route.At(42000L * 100000000 + 9000) == route.At(9000), "direct fast-forward");
Check(new RailLine(0, 0, 60000, 80000).LengthMm == 100000000 &&
      new RailLine(0, 0, 60000, 80000).PointAt(50000000) == (30000d, 40000d) &&
      System.Runtime.InteropServices.Marshal.SizeOf<RailLine>() == 16, "100 km line, 16 bytes");
for (long t = 0; t < 42000; t++)
{
    var pose = route.At(t);
    if (pose.CentreMm + FreightShuttle.HalfLengthMm > route.Line.LengthMm ||
        pose.CentreMm < FreightShuttle.HalfLengthMm ||
        route.At(t + 1).CentreMm - pose.CentreMm != pose.SpeedMmPerSecond / 1000)
        throw new Exception($"Invalid shuttle pose at {t}");
}
Check(route.At(17999).UntilChangeMs == 1 && route.At(18000).UntilChangeMs == 3000,
    "42,000 tick continuity and countdown");

var path = route.Line;
Check(path.LengthMm == 288000 && path.Spans.Length == 4, "four compact spans");
foreach (long join in new long[] { 90000, 144000, 198000 })
{
    var a = path.PointAt(join - 1);
    var b = path.PointAt(join + 1);
    Check(Math.Abs(double.Hypot(b.X - a.X, b.Y - a.Y) - 0.002) < 1e-8 &&
          Math.Abs(a.Angle - b.Angle) < 0.00004, $"tangent continuity {join}");
}
Check(Math.Abs(path.PointAt(144000).Angle) > 0.6 && Math.Abs(path.PointAt(144000).X) < 1e-9,
    "centre of S bend");
for (long s = 0; s <= path.LengthMm; s += 125)
{
    var p = path.PointAt(s);
    foreach (double offset in new[] { -8.01, -7.99, 0, 7.99, 8.01 })
    {
        bool hit = path.Within(p.X - Math.Sin(p.Angle) * offset, p.Y + Math.Cos(p.Angle) * offset, 8);
        if (hit != (Math.Abs(offset) <= 8)) throw new Exception($"clearance at {s} / {offset}");
    }
}
Check(!path.Within(path.PointAt(0).X - 9, path.PointAt(0).Y, 8), "bounded arc and line clearance");
var curvedScene = Preview.Scene(12345, true);
var clearTrees = ForestGenerator.Sample(Preview.Scene(12345, false), Preview.Bounds);
Check(ForestGenerator.Sample(curvedScene, Preview.Bounds).SequenceEqual(
    clearTrees.Where(t => !path.Within(t.X, t.Y, 8))), "forest follows curved path");
var roundTrip = JsonSerializer.Deserialize<ScenerySnapshot>(JsonSerializer.Serialize(curvedScene))!;
Check(roundTrip.Alignment!.Spans.SequenceEqual(path.Spans) &&
    ForestGenerator.Sample(roundTrip, Preview.Bounds).SequenceEqual(ForestGenerator.Sample(curvedScene, Preview.Bounds)),
    "curved scenery round trip");
for (long t = 0; t <= 18000; t += 10)
{
    var outbound = route.At(t);
    var inbound = route.At(39000 - t);
    if (outbound.CentreMm != inbound.CentreMm) throw new Exception($"Asymmetric journey at {t}");
    for (int car = 0; car < FreightShuttle.Cars; car++)
    {
        long offset = FreightShuttle.CarCentre(outbound.CentreMm, car);
        var body = VehiclePlacement.At(path, offset);
        foreach (int side in new[] { -1, 1 })
        {
            var pivot = path.PointAt(offset + side * 4000);
            if (double.Hypot(pivot.X - body.X - side * 4 * Math.Cos(body.Angle),
                             pivot.Y - body.Y - side * 4 * Math.Sin(body.Angle)) > 0.003)
                throw new Exception($"Axle mismatch at {t} for car {car}");
        }
    }
}
Console.WriteLine("PASS 9,005 vehicle poses and symmetric return");

var plan = new TrackBuilder(RailScenario.Legacy);
var start = new BuildPoint(-50, 55);
var end = new BuildPoint(-10, 55);
Check(!plan.Preview(start, start).Valid && !plan.Preview(start, new(0, -55)).Valid &&
      !plan.Preview(start, new(999, 55)).Valid, "reject short, crossing and off-map builds");
var first = plan.Preview(start, end);
Check(first.Valid && plan.Paths.IsEmpty && plan.Place(start, end) && plan.Paths.Length == 1,
    "preview is read-only and placement commits once");
var kept = plan.Paths;
var next = new BuildPoint(-9, 56);
var target = new BuildPoint(30, 75);
var bend = plan.Preview(next, target);
Check(bend.Valid && bend.Snapped && plan.Place(next, target), "extend from snapped endpoint");
var arc = plan.Paths[1];
Check(arc.PointAt(0) == kept[0].PointAt(40000) &&
    Math.Abs(arc.PointAt(arc.LengthMm).Y - 75) < 0.001 && arc.Spans[0].Curvature > 0,
    "tangent join and arc endpoint");
Check(!plan.Place(start, end) && !plan.Place(new(0, 40), new(0, 80)) &&
      plan.Paths.Length == 2, "reject overlap and crossing without altering tracks");
var planted = Preview.Scene(12345, true);
var beforeBuild = ForestGenerator.Sample(planted, Preview.Bounds).ToArray();
Check(ForestGenerator.Sample(planted with { Built = plan.Paths }, Preview.Bounds).Count() < beforeBuild.Length,
    "built track clears scenery");
Check(plan.Undo() && plan.Undo() && !plan.Undo() && kept.Length == 1 &&
    beforeBuild.SequenceEqual(ForestGenerator.Sample(planted with { Built = plan.Paths }, Preview.Bounds)),
    "undo restores scenery and keeps old snapshots stable");

var network = new TrackBuilder(RailScenario.Legacy);
Check(!network.Dispatch() && network.Place(start, end) && !network.Dispatch(),
    "no dispatch on empty or short track");
Check(network.Place(new(-60, -65), new(50, -65)) && network.Place(end, target) &&
    network.Place(start, new(-90, 75)) && network.Dispatch(), "dispatch latest connected chain");
var working = network.Active!;
var builtRoute = working.Line;
Check(builtRoute.Spans.Length == 3 && builtRoute.Spans[0].Curvature == -network.Paths[^1].Spans[0].Curvature &&
    builtRoute.Within(-90, 75, 0.001) && builtRoute.Within(30, 75, 0.001) &&
    !builtRoute.Within(0, -65, 1), "reverse start-side arc and exclude isolated track");
Check(!network.Dispatch() && !network.Undo(), "protect dispatched track");
long travel = (builtRoute.LengthMm - 65000) / 10;
Check(working.At(0).CentreMm == 32500 && working.At(travel).Stopped &&
    working.At(travel).UntilChangeMs == 3000 && working.At(travel + 3000).SpeedMmPerSecond == -10000 &&
    working.At(2 * (travel + 3000)) == working.At(0), "custom shuttle dwell, reversal and repeat");
for (long t = 0; t < 2 * (travel + 3000); t++)
{
    var location = working.At(t);
    if (location.CentreMm < 32500 || location.CentreMm > builtRoute.LengthMm - 32500 ||
        location != working.At(t + 2 * (travel + 3000) * 1000000))
        throw new Exception($"Custom route failure at {t}");
}
Console.WriteLine("PASS custom train bounds and fast-forward");
network.Recall();
Check(network.Active == null && network.Undo() && network.Dispatch() &&
    network.Active!.Line.Spans.Length == 2, "recall, edit and dispatch updated route");
var thresholdPlan = new TrackBuilder(RailScenario.Legacy);
Check(thresholdPlan.Place(new(-100, 70), new(-26, 70)) && !thresholdPlan.Dispatch() && thresholdPlan.Undo() &&
    thresholdPlan.Place(new(-100, 70), new(-25, 70)) && thresholdPlan.LatestLengthMm == 75000 &&
    thresholdPlan.Dispatch(9000) && thresholdPlan.Active!.At(9000).CentreMm == 32500 &&
    thresholdPlan.Active.At(10000).Stopped, "75 m threshold and dispatch at nonzero tick");
Check(thresholdPlan.Place(new(-25, 70), new(20, 70)) && thresholdPlan.Active!.Line.LengthMm == 75000 &&
    thresholdPlan.LatestLengthMm == 120000 && thresholdPlan.Undo() && !thresholdPlan.Undo() &&
    thresholdPlan.LatestLengthMm == 75000, "frozen timetable and safe undo of later edits");

var switches = new TrackBuilder(RailScenario.Legacy);
var fork = new BuildPoint(0, 60);
Check(switches.Place(new(-100, 60), new(100, 60)) &&
    !switches.Place(fork, new(40, 80)) &&
    !switches.Place(fork, new(40, 60), true) &&
    !switches.Place(new(0, 80), new(40, 100), true),
    "turnouts require an explicit straight-track anchor and divergence");
Check(switches.Preview(new(0, 62), new(40, 80), true).Valid &&
    switches.Paths.Length == 1 && switches.Place(new(0, 62), new(40, 80), true) &&
    switches.RouteCount == 2, "snap turnout to interior without mutating preview");
Check(switches.Dispatch(500) && switches.Active!.Line.Spans.Length == 2 &&
    switches.Active.Line.PointAt(100000) == new RailPose(0, 60, 0) &&
    switches.Active.Line.Within(40, 80, 0.001) && !switches.Active.Line.Within(90, 60, 1) &&
    !switches.CycleRoute() && !switches.Undo(), "lock branch route during dispatch");
switches.Recall();
Check(switches.CycleRoute() && switches.LatestLengthMm == 200000 && switches.Dispatch() &&
    switches.Active!.Line.Within(100, 60, 0.001), "select through route after recall");
switches.Recall();
Check(switches.Place(new(40, 80), new(55, 100)) && switches.SelectedRoute!.Spans.Length == 3 &&
    switches.Undo() && switches.Undo() && switches.RouteCount == 1 &&
    switches.Paths.Length == 1 && !switches.CycleRoute(), "extend branch and undo back to unsplit main");
Check(switches.Place(fork, new(-40, 80), true) &&
    switches.SelectedRoute!.Within(100, 60, 0.001) && switches.SelectedRoute.Within(-40, 80, 0.001) &&
    !switches.SelectedRoute.Within(-100, 60, 1), "reverse turnout uses opposite approach");
foreach (int dir in new[] { -1, 1 })
{
    var reversedHost = new TrackBuilder(RailScenario.Legacy);
    Check(reversedHost.Place(new(10, 60), new(90, 60)) &&
        reversedHost.Place(new(10, 60), new(-100, 60)) &&
        reversedHost.Place(new(-40, 60), new(-40 + dir * 40, 80), true) &&
        reversedHost.SelectedRoute!.Within(dir > 0 ? -100 : 90, 60, 0.001) &&
        reversedHost.SelectedRoute.Within(-40 + dir * 40, 80, 0.001) &&
        reversedHost.SelectedRoute.Spans.Length == (dir > 0 ? 2 : 3),
        $"turnout on prepended span, travel direction {dir}");
}
Check(!switches.Place(new(0, 60), new(40, 80), true) &&
    switches.RouteCount == 2, "reject a second turnout at the same point");

var sandbox = new TrackBuilder(RailScenario.Legacy);
Check(sandbox.Place(new(-600, 300), new(600, 300)) &&
    sandbox.LatestLengthMm == 1200000 && sandbox.Paths.Length == 1 &&
    sandbox.Place(new(400, 300), new(440, 320), true) && sandbox.Dispatch() &&
    sandbox.Active!.Line.Within(440, 320, 0.001), "1.2 km straight and turnout outside original field");
var perimeter = new TrackBuilder(RailScenario.Legacy);
Check(perimeter.Place(new(500, -480), new(500, 480)) &&
    !perimeter.Place(new(550, -481), new(550, 0)) &&
    !perimeter.Place(new(-601, 240), new(-300, 240)) &&
    !perimeter.Place(new(350, 240), new(601, 240)) &&
    !perimeter.Place(new(-300, 450), new(-300, 481)), "expanded field accepts edges and rejects overflow");
var centreWindow = new Window(-144, -120, 144, 120);
var centreTrees = ForestGenerator.Sample(curvedScene, centreWindow).ToArray();
Check(centreTrees.Length == 584 && ForestGenerator.Sample(curvedScene, Preview.Bounds)
    .Where(t => t.X >= -144 && t.X < 144 && t.Y >= -120 && t.Y < 120).SequenceEqual(centreTrees),
    "wider map preserves the original seeded forest");

var loops = new TrackBuilder(RailScenario.Legacy);
var pick = new BuildPoint(0, 202);
Check(!loops.PlaceLoop(pick) && loops.Place(new(-180, 200), new(180, 200)) &&
    loops.PreviewLoop(pick).Valid && loops.Paths.Length == 1 && loops.PlaceLoop(pick),
    "preview and place passing loop on a straight");
var bypass = loops.SelectedRoute!;
Check(loops.IsLoop && loops.RouteCount == 2 && bypass.Spans.Length == 7 &&
    bypass.Within(0, 220, 0.01) && bypass.Within(180, 200, 0.001) &&
    Math.Abs(bypass.PointAt(bypass.LengthMm).Angle) < 1e-10 &&
    !loops.PlaceLoop(pick), "loop rejoins original track tangentially and rejects duplicate");
Check(loops.DispatchPair(700) && !loops.Undo() && !loops.CycleRoute(), "dispatch two opposing trains and lock route");
var passing = loops.Active!;
var direct = loops.Opposing!;
Check(passing.At(700).SpeedMmPerSecond > 0 && direct.At(700).SpeedMmPerSecond < 0,
    "paired trains depart from opposite ends");
for (long t = 700; t < 67440; t += 10)
{
    var a = passing.At(t);
    var b = direct.At(t);
    // Dispatch is a one-off event. The repeating cycle starts with the first block exchange.
    long steady = t + 15185;
    if (passing.At(steady + 66740L * 100000) != passing.At(steady) ||
        direct.At(steady + 66740L * 100000) != direct.At(steady))
        throw new Exception($"Passing cycle drift at {t}");
    for (int i = 0; i < 5; i++)
    {
        var car = bypass.PointAt(FreightShuttle.CarCentre(a.CentreMm, i));
        var dx = Math.Abs(car.X - (b.CentreMm / 1000d - 180));
        if (dx < 39 && Math.Abs(car.Y - 200) < 7)
            throw new Exception($"Passing conflict at {t}");
    }
}
Console.WriteLine("PASS passing clearance and 100000-cycle fast-forward");
Check(direct.At(15450).WaitingForSignal && direct.At(15450).UntilChangeMs == 435 &&
    direct.At(15885).ClearedExit == Terminal.Start && passing.At(15885).ClearedExit == Terminal.End,
    "early blue arrival waits for red at first meet");
loops.Recall();
Check(loops.Opposing == null && loops.CycleRoute() && loops.LatestLengthMm == 360000 &&
    loops.Undo() && loops.RouteCount == 1 && !loops.DispatchPair(), "recall and remove loop in one undo");
var edgeLoop = new TrackBuilder(RailScenario.Legacy);
Check(edgeLoop.Place(new(-120, 470), new(120, 470)) &&
    !edgeLoop.PlaceLoop(new(0, 472)) && edgeLoop.PlaceLoop(new(0, 468)) &&
    edgeLoop.SelectedRoute!.Within(0, 450, 0.01), "flip loop away from map edge");
var shortLoop = new TrackBuilder(RailScenario.Legacy);
Check(shortLoop.Place(new(-120, 300), new(119, 300)) &&
    !shortLoop.PlaceLoop(new(0, 301)), "reject 239 m host");
var blockedLoop = new TrackBuilder(RailScenario.Legacy);
Check(blockedLoop.Place(new(-180, 300), new(180, 300)) &&
    blockedLoop.Place(new(-50, 320), new(50, 320)) &&
    !blockedLoop.PlaceLoop(new(0, 302)) && blockedLoop.Paths.Length == 2,
    "reject blocked loop without partial edits");
var longLoop = new TrackBuilder(RailScenario.Legacy);
Check(longLoop.Place(new(130, 300), new(200, 300)) &&
    longLoop.Place(new(130, 300), new(-180, 300)) &&
    longLoop.PlaceLoop(new(0, 301)) && !longLoop.DispatchPair() &&
    longLoop.Dispatch() && longLoop.Active!.Line.Within(200, 300, 0.001) &&
    longLoop.Active.Line.Within(-180, 300, 0.001), "prepended loop keeps both terminal approaches and rejects asymmetric pair");

var signals = new TrackBuilder(RailScenario.Legacy);
Check(signals.Place(new(-180, 200), new(180, 200)) && signals.PlaceLoop(pick) &&
    signals.DispatchPair(500, 8000), "delayed departure with loop interlocking");
var delayed = signals.Opposing!;
var express = signals.Active!;
Check(delayed.At(500).Stopped && delayed.At(8499).UntilChangeMs == 1 &&
    delayed.At(8500).SpeedMmPerSecond == -10000, "blue train waits eight seconds before departure");
Check(express.At(15684).SpeedMmPerSecond == 10000 &&
    express.At(15685).WaitingForSignal && express.At(15685).UntilChangeMs == 7565 &&
    express.At(23249).WaitingForSignal && express.At(23249).UntilChangeMs == 1 &&
    express.At(23249).CentreMm == 184350, "red stops at loop until blue clears the shared approach");
Check(express.At(23250).SpeedMmPerSecond == 10000 && delayed.At(23250).SpeedMmPerSecond == -10000 &&
    express.At(23250).CentreMm == 184350 && delayed.At(23250).CentreMm == 180000,
    "simultaneous release at the clearance tick");
Check(express.At(63749).WaitingForSignal && express.At(63750).SpeedMmPerSecond < 0 &&
    delayed.At(63750).SpeedMmPerSecond > 0, "return trip reverses block ownership");
for (long t = 500; t < 81500; t += 10)
{
    var a = express.At(t);
    var b = delayed.At(t);
    long steady = t + 22750;
    if (a.WaitingForSignal && b.WaitingForSignal || express.At(steady) != express.At(steady + 81000L * 100000) ||
        delayed.At(steady) != delayed.At(steady + 81000L * 100000))
        throw new Exception($"Invalid signal state at {t}");
    for (int i = 0; i < 5; i++)
    {
        var car = express.Line.PointAt(FreightShuttle.CarCentre(a.CentreMm, i));
        if (Math.Abs(car.X - (b.CentreMm / 1000d - 180)) < 39 && Math.Abs(car.Y - 200) < 7)
            throw new Exception($"Signal conflict at {t}");
    }
}
Console.WriteLine("PASS delayed pair clearance and fast-forward");
Check(express.At(23249).ClearedExit == null && delayed.At(23249).ClearedExit == null &&
    express.At(23250).ClearedExit == Terminal.End && delayed.At(23250).ClearedExit == Terminal.Start &&
    express.At(30099).ClearedExit == Terminal.End && express.At(30100).ClearedExit == null &&
    express.At(63750).ClearedExit == Terminal.Start && delayed.At(63750).ClearedExit == Terminal.End,
    "signals clear opposing exits only and reset after rear clearance");
signals.Recall();
Check(!signals.DispatchPair(0, -1) && signals.Active == null && signals.Opposing == null,
    "invalid delay leaves dispatch unchanged");
Check(signals.DispatchPair(0, 435) &&
    signals.Active!.At(15184).SpeedMmPerSecond == 10000 &&
    signals.Opposing!.At(15184).SpeedMmPerSecond == -10000 &&
    signals.Active.At(15185).ClearedExit == Terminal.End &&
    signals.Opposing.At(15185).ClearedExit == Terminal.Start,
    "simultaneous arrivals exchange blocks without a stop");
Check(edgeLoop.DispatchPair(0, 8000) &&
    edgeLoop.Active!.At(9185).WaitingForSignal && edgeLoop.Active.At(16750).ClearedExit == Terminal.End &&
    edgeLoop.Opposing!.At(16750).ClearedExit == Terminal.Start,
    "shortest 240 m host clears both exits after late arrival");

var openWorld = new TrackBuilder();
Check(openWorld.Place(new(-50000, 0), new(50000, 0)) && openWorld.LatestLengthMm == 100000000,
    "empty world has no demo line or demo boundaries");
var adaptable = new TrackBuilder();
Check(adaptable.Place(new(-100, 800), new(100, 800)) && adaptable.PlaceLoop(new(0, 802)) &&
    adaptable.SelectedRoute!.Within(100, 800, 0.001) && adaptable.DispatchPair(),
    "shorter host fits a tangent loop with enough refuge for both trains");
var custom = new TrackBuilder(new RailScenario { Cars = 2, SpeedMps = 5, DwellMs = 700, Width = 100, Height = 200 });
Check(!custom.Place(new(-51, 0), new(0, 0)) && custom.Place(new(-50, 0), new(0, 0)) &&
    custom.Dispatch() && custom.Active!.At(0).CentreMm == 13000 && custom.Active.At(4800).UntilChangeMs == 700,
    "bounded world and custom train length, speed and dwell");
Check(!openWorld.Preview(new(1234, -50000), new(1234, 50000)).Valid,
    "long sparse construction still detects a remote crossing");
var exact = new TrackBuilder();
int minimum = checked((int)(exact.MinimumLoopMm / 1000));
Check(exact.Place(new(0, 0), new(minimum - 1, 0)) && !exact.PreviewLoop(new(50, 0)).Valid &&
    exact.Undo() && exact.Place(new(0, 0), new(minimum, 0)) && exact.PlaceLoop(new(50, 0)) &&
    exact.DispatchPair(), "computed loop minimum is attainable and enforced");

TrafficTests.Run();
