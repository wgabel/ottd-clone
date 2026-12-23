using Transport.Persistence;
using Transport.Simulation;
using Transport.World;

// Checks for the traffic model. Small cases compare against journeys worked out by hand.
// Larger cases check occupancy, geometry, progress and saves instead of recomputing the scheduler.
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
        Journeys();
        Limits();
        ThreeTrains();
        Meets();
        Branches();
        Random();
        Locks();
        Saves();
        SavedGames();
        DamagedSaves();
    }

    private static void Require(string? error)
    {
        if (error != null) throw new Exception(error);
    }

    private static void Journeys()
    {
        // 200 m of track, a 65 m train and 0.5 m per tick give 135 m and 270 ticks each way, plus 60 ticks at each end.
        var line = Line(0, 200);
        var traffic = line.Traffic;
        Require(traffic.Add(false));
        for (long tick = 0; tick <= 3 * 660; tick++)
        {
            long phase = tick % 660, leg = phase % 330;
            bool outward = phase < 330, moving = leg < 270;
            long travelled = Math.Min(leg, 270) * 500;
            var train = traffic.Trains[0];
            if (traffic.Tick != tick || train.CentreMm != (outward ? 32500 + travelled : 167500 - travelled) ||
                train.State != (moving ? TrainState.Moving : TrainState.Stopped) || train.Heading != (outward ? Terminal.End : Terminal.Start) ||
                train.UntilChange != (moving ? 270 : 330) - leg || train.Trips != tick / 330 + (leg >= 270 ? 1 : 0))
                throw new Exception($"Journey differs at {tick}: {train}");
            // Drawing between ticks must meet the next tick exactly.
            long halfway = train.CentreAt(0.5), next = train.CentreAt(1);
            traffic.Run(1);
            if (next != traffic.Trains[0].CentreMm || moving && Math.Abs(halfway - train.CentreMm) != 250) throw new Exception($"Interpolation at {tick}");
        }
        Check(true, "one train follows the hand-computed journey, stops and positions between ticks");
        var odd = Line(0, 100, new RailScenario { SpeedMps = 7 });
        Require(odd.Traffic.Add(false));
        odd.Traffic.Run(100);
        Check(odd.Traffic.Trains[0] is { State: TrainState.Stopped, CentreMm: 67500 } && odd.Traffic.Trains[0].Trips == 1, "stop exactly at the end when the last step is short");
        int before = GC.CollectionCount(0);
        var busy = Line(2, 600);
        for (int i = 0; i < 5; i++) Require(busy.Traffic.Add(i % 2 == 1));
        busy.Traffic.Run(10000);
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        busy.Traffic.Run(100000);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Check(allocated == 0, $"running ticks allocates no memory ({allocated} bytes)");
    }

    private static void Limits()
    {
        var plain = Line(0, 400);
        Check(plain.Traffic.Add(false) == null && plain.Traffic.Add(true) is { } full && full.Contains("no passing loop"),
            "a line without a loop accepts one train and explains the limit");
        var single = Line(1, 600);
        for (int i = 0; i < 3; i++) Require(single.Traffic.Add(i == 1));
        Check(single.Traffic.Add(false)!.Contains("at most 3 trains"), "one loop accepts three trains and rejects a fourth");
        var tight = Line(2, 200, new RailScenario { LoopStraight = 100 }, gap: 70);
        Check(tight.Traffic.Add(false) == null && tight.Traffic.Blocks.Length == 7 &&
            tight.Traffic.Blocks.Where(b => b.Name.EndsWith("-straight") || b.Name.EndsWith("-detour")).All(b => b.LengthMm == 100000),
            "only the parallel part of a loop is a refuge");
        var cramped = Line(1, 240);
        Check(cramped.Traffic.Add(false) == null && cramped.Traffic.Trains[0].Path!.LengthMm == 240000 &&
            cramped.Traffic.Add(true)!.Contains("65 m"), "one train passes straight through a loop without room to reverse beside it");
        Soak(cramped, 20000, 2, 5000);
        var fits = Line(1, 340);
        var tooClose = Line(1, 338);
        Check(fits.Traffic.Add(false) == null && fits.Traffic.Add(true) == null && fits.Traffic.Add(false) == null &&
            tooClose.Traffic.Add(false) == null && tooClose.Traffic.Add(true) != null, "a 340 m straight is the shortest that shares a loop with default rules");
        var empty = new TrackBuilder();
        var brief = Line(0, 60);
        Check(empty.Traffic.Add(false) != null && brief.Traffic.Add(false) != null && single.Traffic.Add(false, -1) != null,
            "reject missing track, short track and negative delay");
    }

    // A main line with one loop and a 145 m branch at the given place. Side picks which end it can be reached from.
    private static TrackBuilder Fork(int at, int side, int loops = 1)
    {
        var builder = Line(loops, 600);
        if (!builder.Place(new(at, 0), new(at + side * 40, -20), true) ||
            !builder.Place(new(at + side * 40, -20), new(at + side * 100, -100))) throw new Exception("Branch setup");
        return builder;
    }

    private static void Branches()
    {
        foreach (var (at, side, loops, from, to, stops) in new[]
        {
            (450, 1, 1, 0, 550, 3), (150, 1, 1, 0, 250, 2), (150, -1, 1, 600, 50, 3), (450, -1, 1, 600, 350, 2),
            (750, 1, 2, 0, 850, 3), (1050, 1, 2, 0, 1150, 4), (750, -1, 2, 1200, 650, 3)
        })
        {
            var fork = Fork(at, side, loops);
            var expected = fork.SelectedRoute!;
            Require(fork.Traffic.Add(false));
            var path = fork.Traffic.Trains[0].Path!;
            var (a, b) = (path.PointAt(0), path.PointAt(path.LengthMm));
            Soak(fork, 60000, 2, 8000);
            if (double.Hypot(a.X - from, a.Y) > 0.01 || double.Hypot(b.X - to, b.Y + 100) > 0.01 || fork.Traffic.Trains[0].Trips < 5 ||
                double.Hypot(expected.PointAt(0).X - a.X, expected.PointAt(0).Y - a.Y) > 0.01)
                throw new Exception($"Branch at {at} side {side}: {a} {b}");
        }
        Check(true, "branches connect to the correct end of the main line from either side, past loops");

        var shared = Fork(450, 1);
        Require(shared.Traffic.Add(false));
        Require(shared.Traffic.Add(true));
        Check(shared.ChooseRoute(1) && shared.Traffic.Add(true) == null && shared.Traffic.Trains[2].Route == 1 &&
            shared.Traffic.Blocks.Select(b => b.Name).Last() == "branch3" && shared.Traffic.Add(false)!.Contains("at most 3 trains"),
            "a branch and a main line share one loop up to its limit");
        Soak(shared, 72000, 2, 12000);
        Check(shared.Traffic.Trains.All(t => t.Trips > 10), "trains to a branch and along the main line keep moving for an hour");
        var early = Fork(150, 1);
        Check(early.Traffic.Add(false) == null && early.Traffic.Add(true)!.Contains("at most 1 train ") && early.ChooseRoute(1) &&
            early.Traffic.Add(true) == null, "two trains cannot swap at a branch before the first loop, but another route is fine");
        Soak(early, 72000, 2, 12000);
        var stub = Line(1, 600);
        Check(stub.Place(new(450, 0), new(490, -20), true) && stub.Traffic.Add(false) == null && stub.Traffic.Add(false)!.Contains("shorter than 95 m"),
            "a short branch takes one train and explains why");
        var inside = Line(1, 600);
        Check(inside.Place(new(300, 0), new(340, -20), true) && inside.Traffic.Add(false) == null && inside.Traffic.Add(false)!.Contains("inside a passing loop"),
            "a branch inside a loop takes one train and explains why");
        Soak(inside, 20000, 2, 5000);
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
        int steps = 0;
        for (long end = traffic.Tick + duration; traffic.Tick < end;)
        {
            traffic.Run(Math.Min(end - traffic.Tick, step));
            Bodies(traffic, rules);
            foreach (var train in traffic.Trains)
            {
                if (train.Path != null)
                {
                    var now = (train.Path.PointAt(train.CentreMm + rules.HalfTrainMm), train.Path.PointAt(train.CentreMm - rules.HalfTrainMm));
                    double limit = rules.StepMm * step / 1000d + 0.01;
                    if (tails.TryGetValue(train.Id, out var old) && (Distance(old.Head, now.Item1) > limit || Distance(old.Tail, now.Item2) > limit))
                        throw new Exception($"Train {train.Id} jumped at {traffic.Tick}");
                    tails[train.Id] = now;
                }
                if (train.State == TrainState.Waiting && string.IsNullOrEmpty(train.Reason)) throw new Exception("Unexplained wait");
                if (!progress.TryGetValue(train.Id, out var last) || last.Trips != train.Trips) progress[train.Id] = (train.Trips, traffic.Tick);
                else if (traffic.Tick - last.Since > patience) throw new Exception($"Train {train.Id} starved at {traffic.Tick}: {train.Reason}");
            }
            // Block holders are derived on load. They must match the live reservations at any moment.
            if (++steps % 20 == 0 && !State(TrackBuilder.Restore(builder.Capture(), traffic.Tick)).SequenceEqual(State(builder)))
                throw new Exception($"Restored state differs at {traffic.Tick}");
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
        Soak(one, 72000, 2, 8000);
        Check(one.Traffic.Trains.All(t => t.Trips > 10), "three trains share one loop for an hour without contact or starvation");
        var two = Line(2, 600);
        for (int i = 0; i < 3; i++) if (two.Traffic.Add(i == 2, i * 34) is { } error) throw new Exception(error);
        Soak(two, 72000, 2, 12000);
        Check(two.Traffic.Trains.All(t => t.Trips > 10), "three trains use two loops for an hour");
        var busy = Line(2, 600);
        for (int i = 0; i < 5; i++) if (busy.Traffic.Add(i % 2 == 1) is { } error) throw new Exception(error);
        Soak(busy, 72000, 2, 30000);
        Check(busy.Traffic.Trains.All(t => t.Trips > 5) && busy.Traffic.Add(false) != null,
            "two loops stay live at their limit of five trains");
    }

    private static void Meets()
    {
        // Train 1 needs 267.5 m, or 535 ticks, to the loop. Train 2 starts 160 ticks later on a slightly longer track.
        // Its last wagon leaves the single track 27.5 m before it stops: 45 m half refuge, less 32.5 m half train, and it
        // clears the far end of the refuge first, so train 1 leaves well before train 2 has parked.
        var line = Line(1, 600);
        var traffic = line.Traffic;
        Require(traffic.Add(false));
        Require(traffic.Add(true, 160));
        traffic.Run(534);
        Check(traffic.Trains[0].State == TrainState.Moving, "train approaches the loop at full speed");
        traffic.Run(1);
        Check(traffic.Trains[0] is { State: TrainState.Waiting, CentreMm: 300000 } red && red.Reason == "end-approach held by train 2" &&
            traffic.Signals.All(s => !s.Clear), "waiting train names its blocker behind a signal at stop");
        long released = 0;
        for (int i = 0; released == 0 && i < 1000; i++)
        {
            traffic.Run(1);
            if (traffic.Trains[0].State == TrainState.Moving) released = traffic.Tick;
        }
        var blue = traffic.Trains[1];
        // The last wagon is 45 m before the middle of the loop, so the middle of the train has 12.5 m or 25 ticks left.
        Check(released != 0 && blue.State == TrainState.Moving && blue.UntilChange == 25 &&
            traffic.Signals.Single(s => s.Clear) is { Block: "loop1-straight", Exit: Terminal.End }, "it leaves behind a clear signal as soon as the last wagon is off the single track");
        traffic.Run(200);
        Check(traffic.Signals.All(s => s.Block != "loop1-straight" || !s.Clear), "signal returns to stop after the last wagon");

        // Two trains at opposite ends of the single track between two loops ask for it on the same tick.
        string Tie(bool endFirst)
        {
            // The detour from the end is longer, so hold back the train on the straight to arrive together.
            var probe = Line(2, 600);
            Require(probe.Traffic.Add(false));
            Require(probe.Traffic.Add(true));
            long near = probe.Traffic.Trains[0].UntilChange!.Value, far = probe.Traffic.Trains[1].UntilChange!.Value;
            var tie = Line(2, 600);
            foreach (bool end in new[] { endFirst, !endFirst }) Require(tie.Traffic.Add(end, end ? 0 : (int)(far - near)));
            tie.Traffic.Run(far - 1);
            if (far <= near || tie.Traffic.Trains.Any(t => t.UntilChange != 1)) throw new Exception("Arrivals differ");
            tie.Traffic.Run(1);
            var states = tie.Traffic.Trains.Select(t => t.State).ToArray();
            Soak(tie, 12000, 2, 6000);
            return string.Join(',', states);
        }
        Check(Tie(false) == "Moving,Waiting" && Tie(true) == "Moving,Waiting",
            "simultaneous requests go to the lower train number from either side");
    }

    private static void Random()
    {
        // Seeds are independent, so check them side by side.
        var results = Enumerable.Range(0, 120).AsParallel().Select(seed =>
        {
            var random = new Random(seed);
            var rules = new RailScenario { Cars = random.Next(1, 9), SpeedMps = random.Next(1, 40), DwellTicks = random.Next(0, 100) };
            int loops = random.Next(1, 4), segment = random.Next(500, 900), gap = 0;
            if (seed % 2 == 1)
            {
                // The tightest loops keep both tracks at minimum clearance right up to the turnouts.
                segment = (int)Math.Ceiling(new TrackBuilder(rules).MinimumLoopMm / 1000d);
                gap = (int)Math.Ceiling(rules.HalfTrainMm / 500d) + random.Next(0, 200);
            }
            int length = loops * segment + (loops + 1) * gap, branches = 0;
            var plan = new List<(int At, int Side, int Reach)>();
            for (int i = random.Next(0, 4); i > 0; i--) plan.Add((random.Next(20, length - 20), random.Next(2) * 2 - 1, random.Next(1, 4)));
            TrackBuilder Build()
            {
                var builder = Line(loops, segment, rules, gap: gap);
                branches = 0;
                foreach (var (at, side, reach) in plan)
                    if (builder.Place(new(at, 0), new(at + side * 40, -20), true))
                    {
                        branches++;
                        builder.Place(new(at + side * 40, -20), new(at + side * (40 + 60 * reach), -20 - 80 * reach));
                    }
                return builder;
            }
            var builder = Build();
            for (int i = 0; i < 12; i++)
            {
                builder.ChooseRoute(random.Next(1, builder.RouteCount + 1));
                builder.Traffic.Add(random.Next(2) == 1, random.Next(0, 180));
                builder.Traffic.Run(random.Next(0, 400));
            }
            int count = builder.Traffic.Trains.Length;
            long crossing = (length + 400L) * 1000 / rules.StepMm + 400;
            // Run well beyond the longest accepted gap between arrivals. Sample at most about 1.5 m of travel apart.
            long patience = 3L * (count + 1) * crossing;
            try { Soak(builder, 2 * patience, Math.Max(1, 1500 / rules.StepMm), patience); }
            catch (Exception e) { throw new Exception($"seed {seed} loops {loops} trains {count} branches {branches}: {e.Message}\n{string.Join("\n", State(builder))}"); }
            // Any split of the same interval must reach the same state.
            var once = Build();
            var split = Build();
            for (int i = 0; i < count; i++) { once.Traffic.Add(i % 2 == 1, i * 2); split.Traffic.Add(i % 2 == 1, i * 2); }
            once.Traffic.Run(4000);
            while (split.Traffic.Tick < 4000) split.Traffic.Run(Math.Min(4000 - split.Traffic.Tick, random.Next(0, 600)));
            if (!State(once).SequenceEqual(State(split))) throw new Exception($"seed {seed}: split run differs");
            int routes = builder.Traffic.Trains.Select(t => t.Route).Distinct().Count();
            return (Trains: count, Mixed: routes > 1 ? 1 : 0);
        }).ToArray();
        int trains = results.Sum(r => r.Trains), mixed = results.Sum(r => r.Mixed);
        Check(trains > 250 && mixed > 25, $"{results.Length} seeded railways with {trains} trains, {mixed} with mixed routes, keep clear and keep moving");
    }

    // Paths are compared by position elsewhere. Everything else must match exactly.
    private static IEnumerable<object> State(TrackBuilder b) =>
        b.Traffic.Trains.Select(t => (object)(t with { Path = null })).Concat(b.Traffic.Blocks.Select(x => (object)x));

    private static void Locks()
    {
        var b = Line(2, 600);
        Require(b.Traffic.Add(false));
        int paths = b.Paths.Length;
        Check(!b.Place(new(1200, 0), new(1300, 0)) && !b.Place(new(300, 0), new(340, 20), true) && !b.PlaceLoop(new(300, 2)) &&
            !b.Undo() && b.UndoBlocked && b.Paths.Length == paths, "protect a line in service from edits and undo");
        Check(b.Place(new(0, 300), new(400, 300)) && b.Traffic.Add(true) == null && b.Traffic.Trains[1].Route == 4 &&
            !b.Undo(), "build and run a second line beside it");
        b.Traffic.Run(100);
        Check(!b.Traffic.Remove(9) && b.Traffic.Remove(2) && b.Undo() && !b.Undo() && b.Traffic.Blocks.All(x => x.Holder != 2),
            "remove one train and unlock only its line");
        Check(b.Place(new(0, 300), new(400, 300)) && b.Traffic.Add(true) == null && b.Traffic.ClearSelected() == 1 &&
            b.Traffic.Trains.Single().Id == 1 && b.Traffic.ClearSelected() == 0 && b.Undo(), "recall only the selected line");
        b.Traffic.Clear();
        Check(b.Traffic.Trains.IsEmpty && b.Undo() && b.Traffic.Add(false) == null && b.Traffic.Trains[0].Id == 4,
            "recall unlocks everything and train numbers are never reused");
    }

    private static void Saves()
    {
        var game = new Session(12345);
        foreach (string line in new[] { "track build 0 0 600 0", "track build 600 0 1200 0", "track loop 300 2", "track loop 900 2",
                     "train add", "train add --at end --delay-ticks 50" }) game.Apply(line.Split(' '));
        game.Run(620);
        game.Apply(["train", "add"]);
        game.Run(943);
        string file = Path.GetTempFileName();
        try
        {
            game.Write(file);
            var copy = Session.Read(file);
            Check(copy.Tick == 1563 && State(copy.Tracks).SequenceEqual(State(game.Tracks)), "reload mid-journey restores trains and blocks");
            game.Run(18000);
            copy.Run(9000);
            copy.Run(9000);
            Check(copy.ToJson() == game.ToJson() && State(copy.Tracks).SequenceEqual(State(game.Tracks)), "continue identically after reload");
        }
        finally { File.Delete(file); }
        // The file describes the present, so its size must not depend on how long or how much someone has played.
        int size = game.ToJson().Length;
        game.Apply(["train", "remove", "3"]);
        game.Apply(["train", "add"]);
        for (int i = 0; i < 200; i++) { game.Apply(["track", "build", "0", "500", "400", "500"]); game.Apply(["track", "undo"]); }
        Check(Math.Abs(game.ToJson().Length - size) < 100, "save size does not grow with history");
        Check(typeof(Session).Assembly != typeof(TrackBuilder).Assembly &&
            typeof(Session).Assembly.GetReferencedAssemblies().All(a => !a.Name!.StartsWith("Godot") &&
                a.Name is not ("Transport.Presentation" or "Transport.CLI")), "sessions independent of clients and presentation");
    }

    // Play random commands on an original and on copies that are saved and reloaded after every step.
    private static void SavedGames()
    {
        var seen = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
        Enumerable.Range(0, 200).AsParallel().ForAll(seed =>
        {
            var random = new Random(seed);
            string[] options = seed % 4 == 0 ? ["--pine-crossing", "--width", "4000"] : ["--cars", $"{random.Next(1, 7)}", "--speed-mps", $"{random.Next(1, 30)}"];
            var game = Session.Create(options);
            var copy = Session.FromJson(game.ToJson());
            // Start from a mix of lines, some built backwards from their first segment.
            int y = 200, sign = random.Next(2) == 0 ? 1 : -1;
            var script = new List<string> { $"track build 0 {y} {600 * sign} {y}", $"track build {600 * sign} {y} {1200 * sign} {y}", $"track loop {300 * sign} {y + 2}" };
            if (random.Next(2) == 0) script.Add($"track build 0 {y} {-500 * sign} {y}");
            if (random.Next(2) == 0) script.Add($"track loop {900 * sign} {y - 2}");
            if (random.Next(2) == 0) script.AddRange([$"track turnout {500 * sign} {y} {540 * sign} {y - 20}", $"track build {540 * sign} {y - 20} {600 * sign} {y - 100}"]);
            script.Add("track build 0 600 500 600");
            if (random.Next(2) == 0) script.Add("track loop 250 602");
            for (int step = 0; step < 60; step++)
            {
                string command = step < script.Count ? script[step] : random.Next(12) switch
                {
                    0 => $"route select {random.Next(1, 6)}",
                    1 => "route next",
                    2 => "train recall --selected",
                    3 => "train recall",
                    4 or 5 or 6 or 7 => $"train add --at {(random.Next(2) == 0 ? "start" : "end")} --delay-ticks {random.Next(100)}",
                    8 => $"train remove {random.Next(1, 8)}",
                    9 => "track undo",
                    10 => "track build 500 600 560 620",
                    11 when random.Next(2) == 0 => $"track build {1200 * sign} {y} {1300 * sign} {y}",
                    _ => $"track loop {900 * sign} {y - 2}"
                };
                string? Do(Session s)
                {
                    try { s.Apply(command.Split(' ')); return null; }
                    catch (InvalidDataException e) { return e.Message; }
                }
                string? first = Do(game), second = Do(copy);
                if (first != second) throw new Exception($"seed {seed} step {step} {command}: {first} / {second}");
                if (first == null) seen.AddOrUpdate(string.Join(' ', command.Split(' ').Take(2)) + (command.Contains("--selected") ? " --selected" : ""), 1, (_, n) => n + 1);
                int ticks = random.Next(400);
                game.Run(ticks);
                copy.Run(ticks);
                string json = game.ToJson();
                if (json != copy.ToJson()) throw new Exception($"seed {seed} step {step}: games diverged after {command}");
                copy = Session.FromJson(json);
                if (copy.ToJson() != json || !State(copy.Tracks).SequenceEqual(State(game.Tracks)) ||
                    copy.Tracks.UndoBlocked != game.Tracks.UndoBlocked || copy.Tracks.LatestLengthMm != game.Tracks.LatestLengthMm ||
                    copy.Tracks.RouteCount != game.Tracks.RouteCount || copy.Tracks.IsLoop != game.Tracks.IsLoop)
                    throw new Exception($"seed {seed} step {step}: reload changed the game after {command}");
            }
        });
        string[] required = ["train add", "train recall --selected", "train remove", "train recall", "track undo", "track loop", "track turnout", "route select"];
        if (required.FirstOrDefault(c => seen.GetValueOrDefault(c) < 20) is { } rare)
            throw new Exception($"Random games rarely exercise {rare}: {string.Join(", ", seen.Select(x => $"{x.Key} {x.Value}"))}");
        Check(true, "200 random games survive 12000 reloads and continue identically");
    }

    private static void DamagedSaves()
    {
        var game = new Session(5);
        foreach (string line in new[] { "track build 0 0 600 0", "track loop 300 2", "track turnout 100 0 140 -20", "route select 1", "train add", "train add --at end" })
            game.Apply(line.Split(' '));
        game.Run(600);
        string good = game.ToJson();
        var wrong = new List<string>();
        void Reject(string name, Action<System.Text.Json.Nodes.JsonNode> damage, string reason)
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(good)!;
            damage(node);
            try { Session.FromJson(node.ToJsonString()); }
            catch (InvalidDataException e) when (e.Message.Contains(reason)) { return; }
            catch (Exception e) { wrong.Add($"{name}: {e.GetType().Name} {e.Message}"); return; }
            wrong.Add($"{name}: accepted");
        }
        var trains = (System.Text.Json.Nodes.JsonNode n) => n["Traffic"]!["Trains"]!;
        Reject("old version", n => n["Version"] = 4, "format 4");
        Reject("no version", n => n.AsObject().Remove("Version"), "not a railway save");
        Reject("missing part", n => n.AsObject().Remove("Traffic"), "damaged");
        Reject("unknown part", n => n["Extra"] = 1, "damaged");
        Reject("negative clock", n => n["Tick"] = -1, "clock");
        Reject("bad rules", n => n["Tracks"]!["Rules"]!["Cars"] = 0, "positive");
        Reject("null track", n => n["Tracks"]!["Paths"]![0] = null, "damaged");
        Reject("lost link", n => n["Tracks"]!["Links"]!.AsArray().RemoveAt(0), "track links");
        Reject("bad chain", n => n["Tracks"]!["Links"]![0]!["Chain"] = 9, "track 1");
        Reject("moved loop", n => n["Tracks"]!["Junctions"]![0]!["OffsetMm"] = 100000, "track 2");
        Reject("bad host", n => n["Tracks"]!["Junctions"]![0]!["Host"] = 7, "track 2");
        Reject("lost junction", n => n["Tracks"]!["Junctions"]!.AsArray().RemoveAt(1), "track 3");
        Reject("bad route", n => n["Tracks"]!["SelectedRoute"] = 4, "route");
        Reject("shared track", n => { trains(n)[1]!["ToEnd"] = trains(n)[0]!["ToEnd"]!.GetValue<bool>(); trains(n)[1]!["Stop"] = trains(n)[0]!["Stop"]!.GetValue<int>();
            trains(n)[1]!["State"] = trains(n)[0]!["State"]!.GetValue<string>(); trains(n)[1]!["CentreMm"] = trains(n)[0]!["CentreMm"]!.GetValue<long>(); }, "same track");
        Reject("duplicate train", n => trains(n)[1]!["Id"] = 1, "train 1");
        Reject("reused number", n => n["Traffic"]!["LastId"] = 1, "train 2");
        Reject("train on a loop route", n => trains(n)[0]!["Track"] = 1, "train 1");
        Reject("train off the line", n => trains(n)[0]!["CentreMm"] = 9000000, "train 1");
        Reject("unknown stop", n => trains(n)[0]!["Stop"] = 7, "train 1");
        Reject("unknown state", n => trains(n)[0]!["State"] = "Flying", "damaged");
        if (wrong.Count > 0) throw new Exception(string.Join("\n", wrong));
        Check(Session.FromJson(good).ToJson() == good, "reject 20 kinds of damaged or outdated saves with a reason");

        // Any number may be wrong. The file must either load into a game that runs or be refused.
        int refused = 0, loaded = 0;
        var numbers = System.Text.RegularExpressions.Regex.Matches(good, @"(?<=[ :])-?\d[\d.E+-]*(?=[,\r\n])");
        foreach (System.Text.RegularExpressions.Match number in numbers)
        foreach (string value in new[] { "-1", "0", "1", "3", "2147483647", "-2147483648", "9223372036854775807", "1E300" })
        {
            string text = good[..number.Index] + value + good[(number.Index + number.Length)..];
            try
            {
                var odd = Session.FromJson(text);
                odd.Run(500);
                _ = odd.Tracks.Traffic.Trains;
                _ = odd.Tracks.Traffic.Blocks;
                _ = odd.ToJson();
                loaded++;
            }
            catch (InvalidDataException) { refused++; }
            catch (Exception e) { throw new Exception($"{value} at {number.Index} ({good[Math.Max(0, number.Index - 40)..number.Index].Trim()}): {e}"); }
        }
        Check(refused > 100 && loaded > 100, $"{refused + loaded} altered numbers never crash loading");
    }
}
