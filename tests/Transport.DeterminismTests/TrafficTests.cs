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
        Saves();
        SavedGames();
        DamagedSaves();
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
        int steps = 0;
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

    private static void Saves()
    {
        var game = new Session(12345);
        foreach (string line in new[] { "track build 0 0 600 0", "track build 600 0 1200 0", "track loop 300 2", "track loop 900 2",
                     "train add", "train add --at end --delay-ms 2500" }) game.Apply(line.Split(' '));
        game.Advance(31000);
        game.Apply(["train", "add"]);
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
            if (random.Next(2) == 0) script.Add($"track turnout {700 * sign} {y} {740 * sign} {y + 20}");
            script.Add("track build 0 600 500 600");
            if (seed % 3 == 0 || random.Next(2) == 0) script.Add("track loop 250 602");
            for (int step = 0; step < 60; step++)
            {
                string command = step < script.Count ? script[step] : random.Next(14) switch
                {
                    0 => $"route select {random.Next(1, 6)}",
                    1 => "route next",
                    2 => "train dispatch",
                    3 => $"train dispatch --pair --delay-ms {random.Next(9000)}",
                    4 => "train recall",
                    // Every third game favours the timetabled pair, which excludes numbered trains.
                    5 or 6 or 7 when seed % 3 == 0 => $"train dispatch --pair --delay-ms {random.Next(9000)}",
                    5 or 6 or 7 => $"train add --at {(random.Next(2) == 0 ? "start" : "end")} --delay-ms {random.Next(5000)}",
                    8 => $"train remove {random.Next(1, 8)}",
                    9 => "track undo",
                    10 => "track build 500 600 560 620",
                    11 => $"track build {1200 * sign} {y} {1300 * sign} {y}",
                    12 => "track build 0 900 300 900",
                    _ => $"track loop {900 * sign} {y - 2}"
                };
                string? Do(Session s)
                {
                    try { s.Apply(command.Split(' ')); return null; }
                    catch (InvalidDataException e) { return e.Message; }
                }
                string? first = Do(game), second = Do(copy);
                if (first != second) throw new Exception($"seed {seed} step {step} {command}: {first} / {second}");
                if (first == null) seen.AddOrUpdate(string.Join(' ', command.Split(' ').Take(2)) + (command.Contains("--pair") ? " --pair" : ""), 1, (_, n) => n + 1);
                int ms = random.Next(20000);
                game.Advance(ms);
                copy.Advance(ms);
                string json = game.ToJson();
                if (json != copy.ToJson()) throw new Exception($"seed {seed} step {step}: games diverged after {command}");
                copy = Session.FromJson(json);
                if (copy.ToJson() != json || !State(copy.Tracks).SequenceEqual(State(game.Tracks)) ||
                    copy.Tracks.UndoBlocked != game.Tracks.UndoBlocked || copy.Tracks.LatestLengthMm != game.Tracks.LatestLengthMm ||
                    copy.Tracks.RouteCount != game.Tracks.RouteCount || copy.Tracks.IsLoop != game.Tracks.IsLoop ||
                    copy.Tracks.Active?.At(copy.Tick) != game.Tracks.Active?.At(game.Tick) ||
                    copy.Tracks.Opposing?.At(copy.Tick) != game.Tracks.Opposing?.At(game.Tick))
                    throw new Exception($"seed {seed} step {step}: reload changed the game after {command}");
            }
        });
        string[] required = ["train dispatch", "train dispatch --pair", "train add", "train remove", "train recall", "track undo", "track loop", "track turnout", "route select"];
        if (required.FirstOrDefault(c => seen.GetValueOrDefault(c) < 20) is { } rare)
            throw new Exception($"Random games rarely exercise {rare}: {string.Join(", ", seen.Select(x => $"{x.Key} {x.Value}"))}");
        Check(true, "200 random games survive 12000 reloads and continue identically");
    }

    private static void DamagedSaves()
    {
        var game = new Session(5);
        foreach (string line in new[] { "track build 0 0 600 0", "track loop 300 2", "track turnout 100 0 140 -20", "route select 1", "train add", "train add --at end" })
            game.Apply(line.Split(' '));
        game.Advance(30000);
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
        Reject("old version", n => n["Version"] = 3, "format 3");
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
        Reject("train on a branch", n => trains(n)[0]!["Line"] = 2, "train 1");
        Reject("train off the line", n => trains(n)[0]!["CentreMm"] = 9000000, "train 1");
        Reject("unknown stop", n => trains(n)[0]!["Stop"] = 7, "train 1");
        Reject("unknown state", n => trains(n)[0]!["State"] = "Flying", "damaged");
        Reject("two services", n => n["Tracks"]!["Service"] = System.Text.Json.Nodes.JsonNode.Parse(
            "{\"DispatchedAtMs\":0,\"ProtectedTracks\":1,\"Line\":" + n["Tracks"]!["Paths"]![0]!.ToJsonString() + ",\"Opposing\":null,\"BlueDelayMs\":0}"), "both");
        if (wrong.Count > 0) throw new Exception(string.Join("\n", wrong));
        Check(Session.FromJson(good).ToJson() == good, "reject 21 kinds of damaged or outdated saves with a reason");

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
                odd.Advance(500);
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
