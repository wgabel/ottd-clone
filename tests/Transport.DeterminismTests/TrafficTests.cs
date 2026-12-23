using Transport.Persistence;
using Transport.Simulation;
using Transport.World;

// Checks for the fixed-tick traffic model. The loop timetable is an independent oracle for two trains.
// Larger cases check occupancy, geometry, progress and replay instead of recomputing the scheduler.
internal static class TrafficTests
{
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine($"PASS {name}");
    }

    // A straight line of equal segments with a loop centred on each one. A gap adds plain track at the ends and between.
    private static TrackBuilder Line(int loops, int segment, RailScenario? rules = null, int x = 0, int y = 0, int gap = 0)
    {
        var builder = new TrackBuilder(rules);
        int at = x;
        void Extend(int length)
        {
            if (length > 0 && !builder.Place(new(at, y), new(at + length, y))) throw new Exception("Line setup");
            at += length;
        }
        Extend(gap);
        for (int i = 0; i < Math.Max(1, loops); i++)
        {
            Extend(segment);
            Extend(gap);
        }
        for (int i = 0; i < loops; i++)
            if (!builder.PlaceLoop(new(x + gap + i * (segment + gap) + segment / 2, y + 2))) throw new Exception($"Loop setup {i}");
        return builder;
    }

    internal static void Run()
    {
        Oracle();
        Limits();
        ThreeTrains();
        Meets();
        Random();
        Locks();
        Replay();
    }

    private static void Oracle()
    {
        int compared = 0;
        foreach (var (rules, length, delay) in new (RailScenario, int, int)[]
        {
            (RailScenario.Legacy, 360, 8000), (RailScenario.Legacy, 360, 0), (RailScenario.Legacy, 360, 435),
            (RailScenario.Legacy, 240, 8000), (RailScenario.Legacy, 700, 12345),
            (new RailScenario { Cars = 2, SpeedMps = 5, DwellMs = 700 }, 400, 3100),
            (new RailScenario { Cars = 8, SpeedMps = 1, DwellMs = 0 }, 600, 1)
        })
        {
            var formula = Line(1, length, rules, -length / 2, 300);
            if (!formula.DispatchPair(500, delay)) throw new Exception("Oracle dispatch");
            var model = Line(1, length, rules, -length / 2, 300);
            // Match the timetable's policy: fixed tracks and release only once the other train is parked.
            var traffic = new RailTraffic(model, releaseWhenParked: true);
            traffic.AdvanceTo(500);
            if (traffic.Add(false, 0, TrackChoice.Loop) is { } e1) throw new Exception(e1);
            if (traffic.Add(true, delay, TrackChoice.Straight) is { } e2) throw new Exception(e2);
            for (long t = 500; t < 400000; t++)
            {
                traffic.AdvanceTo(t);
                var trains = traffic.Trains;
                for (int i = 0; i < 2; i++)
                {
                    var expected = (i == 0 ? formula.Active! : formula.Opposing!).At(t);
                    var actual = trains[i];
                    if (actual.CentreMm != expected.CentreMm || actual.SpeedMmPerSecond != expected.SpeedMmPerSecond ||
                        actual.Heading != expected.Terminal || (actual.State == TrainState.Waiting) != expected.WaitingForSignal ||
                        actual.ClearedExit != expected.ClearedExit ||
                        actual.State != TrainState.Waiting && actual.UntilChangeMs != expected.UntilChangeMs)
                        throw new Exception($"Oracle mismatch length={length} delay={delay} train={i + 1} t={t}: {actual} / {expected}");
                    compared++;
                }
            }
        }
        Check(compared == 7 * 2 * 399500, $"fixed-tick model equals the loop timetable at {compared} train-milliseconds");
    }

    private static void Limits()
    {
        var plain = Line(0, 400);
        Check(plain.Traffic.Add(false) == null && plain.Traffic.Add(true) is { } full && full.Contains("at most 1 "),
            "a line without a loop accepts one train and explains the limit");
        var single = Line(1, 600);
        for (int i = 0; i < 3; i++) if (single.Traffic.Add(i == 1) is { } error) throw new Exception(error);
        Check(single.Traffic.Add(false)!.Contains("at most 3 "), "one loop accepts three trains and rejects a fourth");
        var tight = Line(2, 200, new RailScenario { LoopStraight = 100 }, gap: 70);
        Check(tight.Traffic.Add(false) == null && tight.Traffic.Blocks.Length == 7 &&
            tight.Traffic.Blocks.Where(b => b.Name.EndsWith("-straight") || b.Name.EndsWith("-detour")).All(b => b.LengthMm == 100000),
            "only the parallel part of a loop is a refuge");
        var cramped = Line(1, 240);
        Check(cramped.Traffic.Add(false)!.Contains("65 m") && cramped.Traffic.Trains.IsEmpty,
            "reject a terminal shorter than the train");
        var empty = new TrackBuilder();
        var brief = Line(0, 60);
        Check(empty.Traffic.Add(false) != null && brief.Traffic.Add(false) != null && single.Traffic.Add(false, -1) != null,
            "reject missing track, short track and negative delay");
        var branch = Line(0, 400);
        Check(branch.Place(new(200, 0), new(240, 20), true) && branch.Traffic.Add(false)!.Contains("branch") &&
            branch.ChooseRoute(1) && branch.Traffic.Add(false) == null, "accept the main line and explain unsupported branches");
    }

    // Independent of block bookkeeping: compare the drawn bodies of all trains on the same line.
    private static void Bodies(RailTraffic traffic, RailScenario rules)
    {
        var trains = traffic.Trains.Where(t => t.Path != null).ToArray();
        for (int i = 0; i < trains.Length; i++)
        for (int j = i + 1; j < trains.Length; j++)
        {
            // Bodies cannot touch when their centres are more than a train length and the clearance apart.
            var (a, b) = (trains[i].Path!.PointAt(trains[i].CentreMm), trains[j].Path!.PointAt(trains[j].CentreMm));
            if (double.Hypot(a.X - b.X, a.Y - b.Y) > 2 * rules.HalfTrainMm / 1000d + 7) continue;
            var other = Body(trains[j]);
            foreach (var p in Body(trains[i]))
            foreach (var q in other)
                // Sampling every 2 m can hide at most 1 m along the track, so 5.9 m is a safe floor for 6.25 m spacing.
                if (double.Hypot(p.X - q.X, p.Y - q.Y) < 5.9)
                    throw new Exception($"Trains {trains[i].Id} and {trains[j].Id} touch at {traffic.Tick}");
        }
        List<RailPose> Body(TrainView train)
        {
            var points = new List<RailPose>();
            for (long d = -rules.HalfTrainMm; ; d = Math.Min(rules.HalfTrainMm, d + 2000))
            {
                points.Add(train.Path!.PointAt(train.CentreMm + d));
                if (d == rules.HalfTrainMm) return points;
            }
        }
    }

    // Advance in display-sized steps. Returns after checking bodies, continuity, block holders and progress.
    private static void Soak(TrackBuilder builder, long duration, long step, long patience)
    {
        var rules = builder.Rules;
        var traffic = builder.Traffic;
        var tails = new Dictionary<int, (RailPose Head, RailPose Tail)>();
        var progress = new Dictionary<int, (int Trips, long Since)>();
        for (long end = traffic.Tick + duration; traffic.Tick < end;)
        {
            traffic.AdvanceTo(Math.Min(end, traffic.Tick + step));
            Bodies(traffic, rules);
            foreach (var train in traffic.Trains)
            {
                if (train.Path != null)
                {
                    var now = (train.Path.PointAt(train.CentreMm + rules.HalfTrainMm), train.Path.PointAt(train.CentreMm - rules.HalfTrainMm));
                    double limit = rules.SpeedMps * step / 1000d + 0.01;
                    if (tails.TryGetValue(train.Id, out var old) && (Distance(old.Head, now.Item1) > limit || Distance(old.Tail, now.Item2) > limit))
                        throw new Exception($"Train {train.Id} jumped at {traffic.Tick}");
                    tails[train.Id] = now;
                }
                if (train.State == TrainState.Waiting && string.IsNullOrEmpty(train.Reason)) throw new Exception("Unexplained wait");
                if (!progress.TryGetValue(train.Id, out var last) || last.Trips != train.Trips) progress[train.Id] = (train.Trips, traffic.Tick);
                else if (traffic.Tick - last.Since > patience) throw new Exception($"Train {train.Id} starved at {traffic.Tick}: {train.Reason}");
            }
            foreach (var block in traffic.Blocks)
                if (block.Holder != 0 && traffic.Trains.All(t => t.Id != block.Holder)) throw new Exception("Orphaned block");
        }
        static double Distance(RailPose a, RailPose b) => double.Hypot(a.X - b.X, a.Y - b.Y);
    }

    private static void ThreeTrains()
    {
        var one = Line(1, 600);
        foreach (bool end in new[] { false, false, true })
            if (one.Traffic.Add(end) is { } error) throw new Exception(error);
        Check(one.Traffic.Trains.Select(t => t.State).SequenceEqual([TrainState.Moving, TrainState.Queued, TrainState.Moving]),
            "second train queues off the map until its terminal is free");
        Soak(one, 3600000, 100, 400000);
        Check(one.Traffic.Trains.All(t => t.Trips > 10), "three trains share one loop for an hour without contact or starvation");
        var two = Line(2, 600);
        for (int i = 0; i < 3; i++) if (two.Traffic.Add(i == 2, i * 1700) is { } error) throw new Exception(error);
        Soak(two, 3600000, 100, 600000);
        Check(two.Traffic.Trains.All(t => t.Trips > 10), "three trains use two loops for an hour");
        var busy = Line(2, 600);
        for (int i = 0; i < 5; i++) if (busy.Traffic.Add(i % 2 == 1) is { } error) throw new Exception(error);
        Soak(busy, 3600000, 100, 1500000);
        Check(busy.Traffic.Trains.All(t => t.Trips > 5) && busy.Traffic.Add(false) != null,
            "two loops stay live at their limit of five trains");
    }

    private static void Meets()
    {
        // Rear clearance: red may leave before blue has parked, unlike the two-train timetable.
        var line = Line(1, 600);
        var traffic = line.Traffic;
        if (traffic.Add(false) != null || traffic.Add(true, 8000) != null) throw new Exception("Meet setup");
        long parked = 0, released = 0;
        while (released == 0)
        {
            traffic.AdvanceTo(traffic.Tick + 1);
            var red = traffic.Trains[0];
            if (parked == 0 && red.State == TrainState.Waiting)
            {
                parked = traffic.Tick;
                if (!red.Reason.Contains("train 2") || !red.Reason.Contains("end-approach")) throw new Exception(red.Reason);
            }
            else if (parked != 0 && red.State == TrainState.Moving) released = traffic.Tick;
        }
        var blue = traffic.Trains[1];
        Check(parked == 26750 && blue.State == TrainState.Moving && blue.UntilChangeMs > 0 && blue.UntilChangeMs < 8000 &&
            released < 34750, "waiting train names its blocker and leaves once the last wagon clears");

        // Two trains at opposite ends of the single track between two loops ask for it on the same tick.
        string Tie(bool endFirst)
        {
            // The detour from the end is longer, so hold back the train on the straight to arrive together.
            var probe = Line(2, 600);
            if (probe.Traffic.Add(false) != null || probe.Traffic.Add(true) != null) throw new Exception("Tie setup");
            long near = probe.Traffic.Trains[0].UntilChangeMs!.Value, far = probe.Traffic.Trains[1].UntilChangeMs!.Value;
            var tie = Line(2, 600);
            foreach (bool end in new[] { endFirst, !endFirst })
                if (tie.Traffic.Add(end, end ? 0 : (int)(far - near)) != null) throw new Exception("Tie setup");
            tie.Traffic.AdvanceTo(far - 1);
            if (far <= near || tie.Traffic.Trains.Any(t => t.UntilChangeMs != 1)) throw new Exception("Arrivals differ");
            tie.Traffic.AdvanceTo(far);
            var states = tie.Traffic.Trains.Select(t => t.State).ToArray();
            Soak(tie, 600000, 100, 300000);
            return string.Join(',', states);
        }
        Check(Tie(false) == "Moving,Waiting" && Tie(true) == "Moving,Waiting",
            "simultaneous requests go to the lower train number from either side");
    }

    private static void Random()
    {
        // Seeds are independent, so check them side by side.
        int trains = Enumerable.Range(0, 60).AsParallel().Sum(seed =>
        {
            var random = new Random(seed);
            var rules = new RailScenario { Cars = random.Next(1, 9), SpeedMps = random.Next(1, 40), DwellMs = random.Next(0, 5000) };
            int loops = random.Next(1, 4), segment = random.Next(500, 900), gap = 0;
            if (seed % 2 == 1)
            {
                // The tightest loops keep both tracks at minimum clearance right up to the turnouts.
                segment = (int)Math.Ceiling(new TrackBuilder(rules).MinimumLoopMm / 1000d);
                gap = (int)Math.Ceiling(rules.HalfTrainMm / 500d) + random.Next(0, 200);
            }
            var builder = Line(loops, segment, rules, gap: gap);
            int count = random.Next(1, 2 * loops + 2);
            for (int i = 0; i < count; i++)
            {
                if (builder.Traffic.Add(random.Next(2) == 1, random.Next(0, 9000)) is { } error) throw new Exception($"seed {seed}: {error}");
                builder.Traffic.AdvanceTo(builder.Traffic.Tick + random.Next(0, 20000));
            }
            long crossing = (loops * segment + (loops + 1) * gap) * 1000L / rules.SpeedMps + 20000;
            // Run well beyond the longest accepted gap between arrivals. Sample at most about 1.5 m of travel apart.
            long patience = 2L * (count + 1) * crossing;
            try { Soak(builder, 2 * patience, Math.Max(97, 1500 / rules.SpeedMps), patience); }
            catch (Exception e) { throw new Exception($"seed {seed} loops {loops} trains {count}: {e.Message}"); }
            // Any split of the same interval must reach the same state.
            var once = Line(loops, segment, rules, gap: gap);
            var split = Line(loops, segment, rules, gap: gap);
            for (int i = 0; i < count; i++) { once.Traffic.Add(i % 2 == 1, i * 100); split.Traffic.Add(i % 2 == 1, i * 100); }
            once.Traffic.AdvanceTo(200000);
            while (split.Traffic.Tick < 200000) split.Traffic.AdvanceTo(Math.Min(200000, split.Traffic.Tick + random.Next(0, 30000)));
            if (!State(once).SequenceEqual(State(split))) throw new Exception($"seed {seed}: split advance differs");
            return count;
        });
        Check(trains > 100, $"60 seeded networks with {trains} trains keep clear, keep moving and ignore advance steps");
    }

    // Paths are compared by position elsewhere. Everything else must match exactly.
    private static IEnumerable<object> State(TrackBuilder b) =>
        b.Traffic.Trains.Select(t => (object)(t with { Path = null })).Concat(b.Traffic.Blocks.Select(x => (object)x));

    private static void Locks()
    {
        var b = Line(2, 600);
        if (b.Traffic.Add(false) != null) throw new Exception("Lock setup");
        int paths = b.Paths.Length;
        Check(!b.Place(new(1200, 0), new(1300, 0)) && !b.Place(new(300, 0), new(340, 20), true) && !b.PlaceLoop(new(300, 2)) &&
            !b.Undo() && b.UndoBlocked && b.Paths.Length == paths && !b.Dispatch() && !b.DispatchPair() && b.Active == null,
            "protect a line in service from edits, undo and the single-line dispatcher");
        Check(b.Place(new(0, 300), new(400, 300)) && b.Traffic.Add(true) == null && b.Traffic.Trains[1].Line == 4 &&
            !b.Undo(), "build and run a second line beside it");
        b.Traffic.AdvanceTo(5000);
        Check(!b.Traffic.Remove(9) && b.Traffic.Remove(2) && b.Undo() && !b.Undo() && b.Traffic.Blocks.All(x => x.Holder != 2),
            "remove one train and unlock only its line");
        b.Traffic.Clear();
        Check(b.Traffic.Trains.IsEmpty && b.Undo() && b.ChooseRoute(1) && b.Dispatch(5000) && b.Traffic.Add(false) != null,
            "recall unlocks everything and the two services stay exclusive");
        b.Recall();
        Check(b.Traffic.Add(false) == null && b.Traffic.Trains[0].Id == 3, "train numbers are never reused");
    }

    private static void Replay()
    {
        var game = new Session(12345);
        void Do(string line) => game.Apply(line.Split(' '));
        foreach (string line in new[] { "track build 0 0 600 0", "track build 600 0 1200 0", "track loop 300 2", "track loop 900 2",
                     "train add", "train add --at end --delay-ms 2500" }) Do(line);
        game.Advance(31000);
        Do("train add --at start");
        game.Advance(47123);
        string file = Path.GetTempFileName();
        try
        {
            game.Write(file);
            var copy = Session.Read(file);
            Check(copy.Tick == 78123 && State(copy.Tracks).SequenceEqual(State(game.Tracks)), "reload mid-journey restores trains and blocks");
            game.Advance(900000);
            copy.Advance(450000);
            copy.Advance(450000);
            Check(State(copy.Tracks).SequenceEqual(State(game.Tracks)) &&
                copy.Tracks.Traffic.Trains.Select(t => t.Path!.PointAt(t.CentreMm)).SequenceEqual(
                    game.Tracks.Traffic.Trains.Select(t => t.Path!.PointAt(t.CentreMm))), "continue identically after reload");
        }
        finally { File.Delete(file); }
        Check(typeof(Session).Assembly != typeof(TrackBuilder).Assembly &&
            typeof(Session).Assembly.GetReferencedAssemblies().All(a => !a.Name!.StartsWith("Godot") &&
                a.Name is not ("Transport.Presentation" or "Transport.CLI")), "sessions independent of clients and presentation");
    }
}
