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
            if (!builder.PlaceLoop(new(x + gap + i * (segment + gap) + segment / 2, y - 2))) throw new Exception($"Loop setup {i}");
        return builder;
    }

    internal static void Run(string[] only)
    {
        // Name one of the slow checks to repeat it alone.
        var slow = new Action[] { Branches, SharedLoops, Random, Growing, SavedGames };
        if (only.Length > 0)
        {
            foreach (var check in slow.Where(c => only.Contains(c.Method.Name))) check();
            return;
        }
        Journeys();
        Limits();
        Meets();
        Joining();
        Building();
        Orders();
        // Seeds and long runs are independent of each other.
        Parallel.Invoke(slow);
        Saves();
        DamagedSaves();
    }

    private static void Require(string? error)
    {
        if (error != null) throw new Exception(error);
    }

    private static void Built(bool ok)
    {
        if (!ok) throw new Exception("Setup");
    }

    // Adds trains at both ends in turn as soon as an end is free.
    private static void Fill(TrackBuilder builder, int count)
    {
        for (int i = 0; i < count; i++)
        {
            long limit = builder.Traffic.Tick + 100000;
            while (builder.AddTrain(i % 2 == 1) is { } error)
            {
                if (!error.Contains("in the way") || builder.Traffic.Tick > limit) throw new Exception(error);
                builder.Traffic.Run(10);
            }
        }
    }

    private static void Journeys()
    {
        // 200 m of track, a 65 m train and 0.5 m per tick give 135 m and 270 ticks each way, plus 60 ticks at each end.
        var line = Line(0, 200);
        var traffic = line.Traffic;
        Require(line.AddTrain(false));
        for (long tick = 0; tick <= 3 * 660; tick++)
        {
            long phase = tick % 660, leg = phase % 330;
            bool outward = phase < 330, moving = leg < 270;
            long travelled = Math.Min(leg, 270) * 500;
            var train = traffic.Trains[0];
            // Vehicle 0 stays nearest the east end although the train never turns round.
            var front = train.Path.PointAt(train.CentreMm + 32000);
            var centre = train.Path.PointAt(train.CentreMm);
            double x = (outward ? 32500 + travelled : 167500 - travelled) / 1000d;
            if (traffic.Tick != tick || Math.Abs(centre.X - x) > 1e-6 || Math.Abs(front.X - x - 32) > 1e-6 ||
                train.State != (moving ? TrainState.Moving : TrainState.Stopped) || train.To.AtEnd != (outward == moving) ||
                train.UntilChange != (moving ? 270 : 330) - leg || train.Trips != tick / 330 + (leg >= 270 ? 1 : 0))
                throw new Exception($"Journey differs at {tick}: {train}");
            // Drawing between ticks must meet the next tick exactly.
            double halfway = train.Path.PointAt(train.CentreAt(0.5)).X, next = train.Path.PointAt(train.CentreAt(1)).X;
            traffic.Run(1);
            var after = traffic.Trains[0];
            if (Math.Abs(next - after.Path.PointAt(after.CentreMm).X) > 1e-6 || moving && Math.Abs(Math.Abs(halfway - centre.X) - 0.25) > 1e-6) throw new Exception($"Interpolation at {tick}");
        }
        Check(true, "one train follows the hand-computed journey, stops and positions between ticks");
        var odd = Line(0, 100, new RailScenario { SpeedMps = 7 });
        Require(odd.AddTrain(false));
        odd.Traffic.Run(100);
        Check(odd.Traffic.Trains[0] is { State: TrainState.Stopped, CentreMm: 67500, Trips: 1 }, "stop exactly at the end when the last step is short");
        var busy = Line(2, 600);
        Fill(busy, 5);
        busy.Traffic.Run(20000);
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        busy.Traffic.Run(100000);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Check(allocated == 0, $"running ticks allocates no memory ({allocated} bytes)");
    }

    private static void Limits()
    {
        var plain = Line(0, 400);
        Check(plain.AddTrain(false) == null && plain.AddTrain(true) is { } full && full.Contains("Add a passing loop"),
            "a line without a loop accepts one train and explains the limit");
        var fits = Line(1, 340);
        Require(fits.AddTrain(false));
        Check(fits.AddTrain(false)!.Contains("Train 1 is in the way"), "a train cannot appear on top of another");
        Fill(fits, 2);
        Soak(fits, 20000, 2, 6000);
        // One train too many fills every place, and each waits for the next.
        var crowded = Line(1, 600);
        Fill(crowded, 4);
        crowded.Traffic.Run(20000);
        var stuck = crowded.Traffic.Trains;
        Check(stuck.All(t => t.Jammed && t.State == TrainState.Waiting && t.Reason.Contains("jammed")), "a jam is reported on every train in it");
        Check(crowded.Traffic.Remove(4) && crowded.Traffic.Trains.All(t => !t.Jammed), "removing one train frees the jam");
        Soak(crowded, 40000, 2, 12000);
        var empty = new TrackBuilder();
        var brief = Line(0, 60);
        Check(empty.AddTrain(false) != null && brief.AddTrain(false)!.Contains("65.5 m") && Line(1, 600).AddTrain(false, -1) != null,
            "reject missing track, short track and negative delay");
    }

    private static void SharedLoops()
    {
        foreach (var (loops, trains) in new[] { (1, 3), (2, 3), (2, 5) })
        {
            var line = Line(loops, 600);
            Fill(line, trains);
            Soak(line, 72000, 2, 30000);
            if (line.Traffic.Trains.Any(t => t.Trips <= 5)) throw new Exception("Too few trips");
        }
        Check(true, "lines with K loops keep 2K + 1 trains moving for an hour without contact or starvation");
    }

    private static void Branches()
    {
        foreach (var (at, side, loops, from, to) in new[]
        {
            (450, 1, 1, 0, 550), (150, 1, 1, 0, 250), (150, -1, 1, 600, 50), (450, -1, 1, 600, 350),
            (750, 1, 2, 0, 850), (1050, 1, 2, 0, 1150), (750, -1, 2, 1200, 650), (300, 1, 1, 0, 400)
        })
        {
            var fork = Line(loops, 600);
            // A branch inside a loop still leaves a place to pass on both tracks.
            Built(fork.Place(new(at, 0), new(at + side * 40, 20), true) && fork.Place(new(at + side * 40, 20), new(at + side * 100, 100)));
            var expected = fork.SelectedRoute!;
            Require(fork.AddTrain(false));
            var ends = new[] { expected.PointAt(0), expected.PointAt(expected.LengthMm) };
            if (!ends.Any(p => double.Hypot(p.X - from, p.Y) < 0.01) || !ends.Any(p => double.Hypot(p.X - to, p.Y - 100) < 0.01))
                throw new Exception($"Branch at {at} side {side}: {ends[0]} {ends[1]}");
            Soak(fork, 60000, 2, 8000);
            // Another train on the main line shares the track with it.
            Built(fork.ChooseRoute(1));
            for (int i = 0; fork.AddTrain(from == 0) != null; i++)
            {
                if (i > 2000) throw new Exception("The end never becomes free");
                fork.Traffic.Run(10);
            }
            Soak(fork, 60000, 2, 12000);
        }
        Check(true, "branches connect to the correct end of the main line and share it with other trains");
    }

    private static void Joining()
    {
        // The case that started this: two separate lines and the piece between them.
        var b = new TrackBuilder();
        Built(b.Place(new(0, 0), new(200, 0)) && b.Place(new(300, 0), new(500, 0)));
        Check(b.RouteCount == 2 && b.Place(new(200, 0), new(300, 0)) && b.RouteCount == 1 && b.LatestLengthMm == 500000, "join two lines end to end");
        Require(b.AddTrain(false));
        b.Traffic.Run(870);
        Check(b.Traffic.Trains[0] is { Trips: 1 } far && Math.Abs(far.Path.PointAt(far.CentreMm).X - 467.5) < 1e-6, "a train runs over the joined line");
        // Lines at an angle need a double bend. Both joints must be smooth.
        var bent = new TrackBuilder();
        Built(bent.Place(new(0, 0), new(200, 0)) && bent.Place(new(400, 80), new(600, 120)) && bent.Place(new(200, 0), new(400, 80)));
        Smooth(bent.SelectedRoute!, 0.01, 0.001);
        Check(bent.RouteCount == 1 && bent.Paths[2].Spans.Length == 2, "join lines at an angle with two smooth bends");
        var apart = new TrackBuilder();
        Built(apart.Place(new(0, 0), new(200, 0)) && apart.Place(new(100, 60), new(300, 60)));
        Check(!apart.Place(new(200, 0), new(100, 60)) && apart.Paths.Length == 2, "refuse to join ends that point away from each other");
        var loose = new TrackBuilder();
        Built(loose.Place(new(200, 0), new(400, 0)) && loose.Place(new(0, 60), new(200, 0)));
        Smooth(loose.SelectedRoute!, 0.01, 0.001);
        Check(loose.RouteCount == 1, "track that starts free and ends at an open end joins it");

        // Merge into the middle of a straight.
        var merge = new TrackBuilder();
        Built(merge.Place(new(0, 0), new(600, 0)) && merge.Place(new(0, 80), new(150, 80)) && merge.Place(new(150, 80), new(350, 0)));
        Check(merge.RouteCount == 2 && merge.SelectedRoute!.Within(600, 0, 0.01) && !merge.SelectedRoute.Within(100, 0, 1), "merge a line into a straight");
        Check(!merge.Place(new(565, 30), new(570, 0)), "reject a merge that is too steep");

        // Close a ring and let two trains circulate on a line that leads through it.
        var siding = new TrackBuilder();
        Built(siding.Place(new(0, 0), new(1000, 0)) && siding.Place(new(200, 0), new(300, 30), true) && siding.Place(new(300, 30), new(700, 30)) );
        Built(siding.Place(new(700, 30), new(850, 0)));
        Check(siding.RouteCount == 1 && siding.Traffic.Signals.Length == 2, "two switches and parallel track make a passing place without the loop tool");
        Fill(siding, 3);
        Soak(siding, 40000, 2, 12000);

        // Very short pieces next to each other.
        var tiny = new TrackBuilder(new RailScenario { MinTrack = 4 });
        for (int i = 0; i < 6; i++) Built(tiny.Place(new(4 * i, 0), new(4 * i + 4, 0)));
        Check(tiny.LatestLengthMm == 24000 && !tiny.Place(new(24, 0), new(20, 3)), "extend through very short pieces");

        // Middle pieces can go, and their neighbours stay.
        Require(merge.Remove(1));
        Check(merge.RouteCount == 1 && merge.Segments.Select(t => t.Id).SequenceEqual([2, 3]) && merge.Remove(1) != null && merge.Place(new(0, -200), new(100, -200)) &&
            merge.Segments[^1].Id == 4, "remove any track without renumbering the others");
    }

    private static void Smooth(RailPath path, double metres, double radians)
    {
        for (int i = 1; i < path.Spans.Length; i++)
        {
            var (a, b) = (path.Spans[i - 1].At(path.Spans[i - 1].LengthMm), path.Spans[i].Start);
            if (double.Hypot(a.X - b.X, a.Y - b.Y) > metres || Math.Abs(Math.IEEERemainder(a.Angle - b.Angle, Math.Tau)) > radians) throw new Exception($"Kink {a} {b}");
        }
    }

    private static void Building()
    {
        // Stop a train on the way and rebuild the railway around it.
        var b = Line(0, 1000);
        var traffic = b.Traffic;
        Require(b.AddTrain(false));
        traffic.Run(200);
        Check(b.PreviewLoop(new(600, 2)).Error!.Contains("Train 1 is in the way") && b.Remove(1) != null && b.Paths.Length == 1,
            "a moving train protects the track that it has reserved");
        Check(traffic.Stop(1) && !traffic.Stop(1) && traffic.Trains[0] is { State: TrainState.Held, CentreMm: 132500, Reason: "stopped by you" }, "stop a train where it stands");
        Check(!b.Place(new(130, 0), new(170, 20), true) && !b.PlaceLoop(new(200, 2)) && b.PlaceLoop(new(600, 2)) &&
            b.Place(new(1000, 0), new(1200, 0)) && b.Undo() == null, "build around a stopped train but not under it");
        Check(b.AddTrain(true) == null, "the new loop makes room for a second train");
        traffic.Run(5000);
        Check(traffic.Trains[1] is { State: TrainState.Waiting, Jammed: false } waiting && waiting.Reason.EndsWith("held by train 1") &&
            Math.Abs(waiting.Path.PointAt(waiting.CentreMm).X - 600) < 0.01, "other trains wait at the nearest passing place for a stopped train");
        Check(traffic.Start(1) && !traffic.Start(1), "start it again");
        Soak(b, 40000, 2, 10000);

        // Loops can be added until the straight is full.
        var many = Line(0, 3000);
        Require(many.AddTrain(false));
        traffic = many.Traffic;
        Built(traffic.Stop(1));
        Check(many.PlaceLoop(new(500, 2)) && many.PlaceLoop(new(1500, 2)) && many.PlaceLoop(new(2500, -2)) && !many.PlaceLoop(new(1520, 2)), "several loops on one long straight");
        Built(traffic.Start(1));
        Fill(many, 5);
        Soak(many, 60000, 2, 20000);

        // A jam on a plain joined line disappears once a loop is built between the trains.
        var jam = new TrackBuilder();
        Built(jam.Place(new(0, 0), new(300, 0)) && jam.Place(new(700, 0), new(1000, 0)));
        Built(jam.ChooseRoute(1));
        Require(jam.AddTrain(false));
        Built(jam.ChooseRoute(2));
        Require(jam.AddTrain(true));
        jam.Traffic.Run(100);
        Built(jam.Traffic.StopAll() == 2 && jam.Place(new(300, 0), new(700, 0)));
        Require(jam.AssignTrain(1));
        Require(jam.AssignTrain(2));
        Built(jam.Traffic.StartAll() == 2);
        // Train 1 heads for the far end, and so does train 2, which then has to come back.
        jam.Traffic.Run(20000);
        Check(jam.Traffic.Trains.All(t => t.Jammed) && jam.PlaceLoop(new(500, 2)) && jam.Traffic.Trains.All(t => !t.Jammed), "a loop built between two jammed trains frees them");
        Soak(jam, 40000, 2, 12000);
    }

    private static void Orders()
    {
        var b = Line(0, 400);
        Require(b.AddTrain(false));
        b.Traffic.Run(100);
        Built(b.Place(new(400, 0), new(600, 0)));
        b.Traffic.Run(3000);
        Check(b.Traffic.Trains[0] is { Trips: 3 or 4 } old && Math.Max(old.Path.PointAt(0).X, old.Path.PointAt(old.Path.LengthMm).X) < 400.01, "a train keeps its orders when its line grows");
        Built(b.Traffic.Stop(1));
        Require(b.AssignTrain(1));
        Built(b.Traffic.Start(1));
        b.Traffic.Run(3000);
        Check(b.Traffic.Trains[0].Path.LengthMm >= 599000 || b.Traffic.Trains[0].Path.Within(600, 0, 0.01), "new orders send it to the new end");
        // Take away the way ahead, then give it back.
        Built(b.Traffic.Stop(1));
        var c = Line(0, 200);
        Built(c.Place(new(200, 0), new(400, 0)));
        Require(c.AddTrain(false));
        Built(c.Traffic.Stop(1));
        Require(c.Remove(2));
        Built(c.Traffic.Start(1));
        c.Traffic.Run(500);
        Check(c.Traffic.Trains[0] is { State: TrainState.Waiting, Jammed: false, CentreMm: 32500 } lost && lost.Reason.Contains("no track"), "a train without a way ahead waits and says so");
        Require(c.AssignTrain(1));
        c.Traffic.Run(1000);
        Check(c.Traffic.Trains[0].Trips > 0 && c.AssignTrain(9) != null, "it runs again with new orders");
        var two = Line(1, 600);
        Built(two.Place(new(0, 300), new(400, 300)));
        Require(two.AddTrain(true));
        Check(two.ChooseRoute(1) && two.AssignTrain(1)!.Contains("cannot reach") && two.AddTrain(false) == null && two.ChooseRoute(2) && two.ClearSelected() == 1 &&
            two.Traffic.Trains.Single().Id == 2 && two.Undo() == null, "trains and track of separate networks do not affect each other");
        two.Traffic.Clear();
        Check(two.Traffic.IsEmpty && two.AddTrain(false) == null && two.Traffic.Trains[0].Id == 3, "train numbers are never reused");
    }

    private static void Meets()
    {
        // Train 1 needs 267.5 m, or 535 ticks, to the loop. Train 2 starts 160 ticks later.
        var line = Line(1, 600);
        var traffic = line.Traffic;
        Require(line.AddTrain(false));
        Require(line.AddTrain(true, 160));
        traffic.Run(534);
        Check(traffic.Trains[0].State == TrainState.Moving, "train approaches the loop at full speed");
        traffic.Run(1);
        var red = traffic.Trains[0];
        Check(red is { State: TrainState.Waiting } && Math.Abs(red.Path.PointAt(red.CentreMm).X - 300) < 0.01 && red.Reason.EndsWith("held by train 2") &&
            traffic.Signals.Length == 2 && traffic.Signals.All(s => !s.Clear), "waiting train names its blocker behind a signal at stop");
        for (int i = 0; traffic.Trains[0].State != TrainState.Moving; i++)
        {
            if (i > 1000) throw new Exception("Never released");
            traffic.Run(1);
        }
        // The last wagon of train 2 leaves the switch 27.5 m before it stops: 45 m half refuge less 32.5 m half train
        // puts its middle 12.5 m, or 25 ticks, from the place where it waits.
        Check(traffic.Trains[1] is { State: TrainState.Moving, UntilChange: 25 } && traffic.Signals.Count(s => s.Clear) == 1,
            "it leaves behind a clear signal as soon as the last wagon is off the switch");
        traffic.Run(200);
        Check(traffic.Signals.All(s => !s.Clear), "signal returns to stop once passed");

        // Two trains at opposite ends of the single track between two loops ask for it on the same tick.
        string Tie(bool endFirst)
        {
            var probe = Line(2, 600);
            Require(probe.AddTrain(false));
            Require(probe.AddTrain(true));
            var times = probe.Traffic.Trains.Select(t => t.UntilChange!.Value).ToArray();
            var tie = Line(2, 600);
            foreach (bool end in new[] { endFirst, !endFirst }) Require(tie.AddTrain(end, (int)(times.Max() - times[end ? 1 : 0])));
            tie.Traffic.Run(times.Max() - 1);
            if (tie.Traffic.Trains.Any(t => t.UntilChange != 1)) throw new Exception("Arrivals differ");
            tie.Traffic.Run(1);
            var states = tie.Traffic.Trains.Select(t => t.State).ToArray();
            Soak(tie, 12000, 2, 6000);
            return string.Join(',', states);
        }
        Check(Tie(false) == "Moving,Waiting" && Tie(true) == "Moving,Waiting",
            "simultaneous requests go to the lower train number from either side");
    }

    // Independent of block bookkeeping: compare the drawn bodies of all trains.
    private static void Bodies(RailTraffic traffic, RailScenario rules)
    {
        var trains = traffic.Trains;
        for (int i = 0; i < trains.Length; i++)
        for (int j = i + 1; j < trains.Length; j++)
        {
            // Bodies cannot touch when their centres are more than a train length and the clearance apart.
            var (a, b) = (trains[i].Path.PointAt(trains[i].CentreMm), trains[j].Path.PointAt(trains[j].CentreMm));
            if (double.Hypot(a.X - b.X, a.Y - b.Y) > 2 * rules.HalfTrainMm / 1000d + 7) continue;
            var other = Body(trains[j]);
            foreach (var (p, depth) in Body(trains[i]))
            foreach (var (q, otherDepth) in other)
            {
                // Sampling every 2 m can hide at most 1 m along the track, so 5.9 m is a safe floor for 6.25 m spacing.
                double distance = double.Hypot(p.X - q.X, p.Y - q.Y);
                if (distance >= 5.9) continue;
                // One behind the other on the same track they may stand end to end, but never overlap.
                double aside = Math.Abs((q.Y - p.Y) * Math.Cos(p.Angle) - (q.X - p.X) * Math.Sin(p.Angle));
                if (aside > 1 || distance < depth + otherDepth - 0.05)
                    throw new Exception($"Trains {trains[i].Id} and {trains[j].Id} touch at {traffic.Tick}");
            }
        }
        // Points along a train with their distance from its nearest end.
        List<(RailPose Point, double Depth)> Body(TrainView train)
        {
            var points = new List<(RailPose, double)>();
            for (long d = -rules.HalfTrainMm; ; d = Math.Min(rules.HalfTrainMm, d + 2000))
            {
                points.Add((train.Path.PointAt(train.CentreMm + d), (rules.HalfTrainMm - Math.Abs(d)) / 1000d));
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
                {
                    var now = (train.Path.PointAt(train.CentreMm + rules.HalfTrainMm), train.Path.PointAt(train.CentreMm - rules.HalfTrainMm));
                    double limit = rules.StepMm * step / 1000d + 0.01;
                    if (tails.TryGetValue(train.Id, out var old) && (Distance(old.Head, now.Item1) > limit || Distance(old.Tail, now.Item2) > limit))
                        throw new Exception($"Train {train.Id} jumped at {traffic.Tick}");
                    tails[train.Id] = now;
                }
                if (train.State == TrainState.Waiting && string.IsNullOrEmpty(train.Reason)) throw new Exception("Unexplained wait");
                if (train.Jammed) throw new Exception($"Jam at {traffic.Tick}: {train.Reason}");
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

    private static void Random()
    {
        // Trains below the limit of a line with loops must always keep moving, with tight and roomy layouts alike.
        int trains = Enumerable.Range(0, 120).AsParallel().Sum(seed =>
        {
            var random = new Random(seed);
            var rules = new RailScenario { Cars = random.Next(1, 9), SpeedMps = random.Next(1, 40), DwellTicks = random.Next(0, 100) };
            int loops = random.Next(1, 4), segment = random.Next(500, 900), gap = 0;
            if (seed % 2 == 1)
            {
                segment = (int)Math.Ceiling(new TrackBuilder(rules).MinimumLoopMm / 1000d);
                gap = (int)Math.Ceiling(rules.HalfTrainMm / 500d) + random.Next(0, 200);
            }
            int length = loops * segment + (loops + 1) * gap, count = random.Next(1, 2 * loops + 2);
            TrackBuilder Build()
            {
                var builder = Line(loops, segment, rules, gap: gap);
                Fill(builder, count);
                return builder;
            }
            var line = Build();
            long crossing = (length + 400L) * 1000 / rules.StepMm + 400, patience = 3L * (count + 1) * crossing;
            try { Soak(line, 2 * patience, Math.Max(1, 1500 / rules.StepMm), patience); }
            catch (Exception e) { throw new Exception($"seed {seed} loops {loops} trains {count}: {e.Message}\n{string.Join("\n", State(line))}"); }
            // Any split of the same interval must reach the same state.
            var (once, split) = (Build(), Build());
            once.Traffic.Run(4000);
            for (long end = split.Traffic.Tick + 4000; split.Traffic.Tick < end;) split.Traffic.Run(Math.Min(end - split.Traffic.Tick, random.Next(0, 600)));
            if (!State(once).SequenceEqual(State(split))) throw new Exception($"seed {seed}: split run differs");
            return count;
        });
        Check(trains > 250, $"120 seeded lines with {trains} trains keep clear and keep moving");
    }

    // Grow, join and demolish random networks while trains run on them.
    private static void Growing()
    {
        int joins = 0, jams = 0, stuck = 0, edits = 0, refused = 0, removed = 0;
        Enumerable.Range(0, 300).AsParallel().ForAll(seed =>
        {
            var random = new Random(seed);
            var rules = new RailScenario { Cars = random.Next(1, 7), SpeedMps = random.Next(5, 40), DwellTicks = random.Next(0, 60) };
            var b = new TrackBuilder(rules);
            long step = Math.Max(1, 1500 / rules.StepMm);
            var idle = new Dictionary<int, (long Trips, long Since)>();
            BuildPoint Free() => new(random.Next(0, 9) * 100, random.Next(0, 5) * 60);
            BuildPoint Pick()
            {
                if (b.Segments.IsEmpty || random.Next(4) == 0) return Free();
                var path = b.Paths[random.Next(b.Paths.Length)];
                long at = random.Next(3) switch { 0 => 0, 1 => path.LengthMm, _ => random.NextInt64(path.LengthMm) };
                var p = path.PointAt(at);
                return new((int)Math.Round(p.X), (int)Math.Round(p.Y));
            }
            for (int turn = 0; turn < 90; turn++)
            {
                int routes = b.RouteCount, before = b.Segments.Length;
                bool ok = random.Next(15) switch
                {
                    < 5 => b.Place(Pick(), Pick(), random.Next(2) == 0),
                    5 => b.PlaceLoop(Pick()),
                    6 when before > 0 => b.Remove(b.Segments[random.Next(before)].Id) == null,
                    7 when b.RouteCount > 0 => b.ChooseRoute(random.Next(1, b.RouteCount + 1)) && b.AddTrain(random.Next(2) == 0, random.Next(50)) == null,
                    8 or 9 when b.RouteCount > 0 => b.ChooseRoute(random.Next(1, b.RouteCount + 1)) && b.AddTrain(random.Next(2) == 0) == null,
                    10 => b.Traffic.Stop(random.Next(1, 8)),
                    11 or 12 => b.Traffic.StartAll() > 0,
                    13 when b.RouteCount > 0 => b.ChooseRoute(random.Next(1, b.RouteCount + 1)) && b.AssignTrain(random.Next(1, 8)) == null,
                    _ => b.Traffic.Remove(random.Next(1, 20))
                };
                if (b.Segments.Length > before) { Interlocked.Increment(ref edits); if (b.RouteCount < routes) Interlocked.Increment(ref joins); }
                if (b.Segments.Length < before) Interlocked.Increment(ref removed);
                if (!ok) Interlocked.Increment(ref refused);
                try
                {
                    for (int route = 1; route <= Math.Min(3, b.RouteCount); route++) Smooth(b.RoutePath(route), 0.01, 0.001);
                    for (long end = b.Traffic.Tick + random.Next(0, 500); ;)
                    {
                        Bodies(b.Traffic, rules);
                        if (b.Traffic.Tick >= end) break;
                        b.Traffic.Run(Math.Min(step, end - b.Traffic.Tick));
                    }
                    if (!State(TrackBuilder.Restore(b.Capture(), b.Traffic.Tick)).SequenceEqual(State(b))) throw new Exception("Restored state differs");
                }
                catch (Exception e) { throw new Exception($"seed {seed} turn {turn}: {e.Message}\n{string.Join("\n", State(b))}\n{string.Join("\n", b.Segments)}", e); }
            }
            // Leave the network alone. Every train must keep arriving unless the game says why it cannot.
            b.Traffic.StartAll();
            long patience = 40L * (3000 * 1000 / rules.StepMm + 200);
            b.Traffic.Run(patience);
            var old = b.Traffic.Trains;
            b.Traffic.Run(patience);
            foreach (var (was, now) in old.Zip(b.Traffic.Trains))
            {
                if (now.Jammed) Interlocked.Increment(ref jams);
                bool explained = now.Reason.Contains("no track") || b.Traffic.Trains.Any(t => t.Jammed || t.Reason.Contains("no track"));
                if (now.Trips == was.Trips && !explained) Interlocked.Increment(ref stuck);
            }
        });
        // Some layouts leave a train no way out although others keep moving around it. An exhaustive search over the orders of
        // moves confirmed this for these cases. The game names the blocking train but does not call it a jam.
        Check(stuck <= 5 && joins > 30 && removed > 200 && jams > 0, $"300 random networks grow under traffic: {edits} tracks laid, {joins} lines joined, {removed} removed, {refused} refused, {jams} trains reported as jammed, {stuck} boxed in");
    }

    // Paths are compared by position elsewhere. Everything else must match exactly.
    private static IEnumerable<object> State(TrackBuilder b) =>
        b.Traffic.Trains.Select(t => (object)(t with { Path = null! })).Concat(b.Traffic.Blocks.Select(x => (object)x)).Concat(b.Traffic.Signals.Select(x => (object)x));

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
        int size = 0;
        for (int i = 0; i < 200; i++)
        {
            game.Apply(["track", "build", "0", "500", "400", "500"]);
            game.Apply(["track", "undo"]);
            if (i == 0) size = game.ToJson().Length;
        }
        Check(Math.Abs(game.ToJson().Length - size) < 100, "save size does not grow with history");
        // Another computer can round the last digit of a calculated position differently. Saves must still open.
        var bent = new Session(1);
        foreach (string line in new[] { "track build -300 -100 300 77", "track loop 0 -10", "track build 300 77 400 160" }) bent.Apply(line.Split(' '));
        var node = System.Text.Json.Nodes.JsonNode.Parse(bent.ToJson())!;
        foreach (var track in node["Tracks"]!["Tracks"]!.AsArray())
            foreach (string axis in new[] { "X", "Y", "Angle" })
                track!["Path"]!["Start"]![axis] = Math.BitIncrement(track["Path"]!["Start"]![axis]!.GetValue<double>());
        Check(!bent.ToJson().Contains("Spans") && Session.FromJson(node.ToJsonString()).Tracks.Paths.Length == 3, "saves open where positions round differently");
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
            if (random.Next(2) == 0) script.AddRange([$"track turnout {500 * sign} {y} {540 * sign} {y - 20}", $"track build {540 * sign} {y - 20} {600 * sign} {y - 100}"]);
            script.Add("track build 0 600 500 600");
            for (int step = 0; step < 60; step++)
            {
                string command = step < script.Count ? script[step] : random.Next(18) switch
                {
                    0 => $"route select {random.Next(1, 6)}",
                    1 => "route next",
                    2 => "train recall --selected",
                    3 => random.Next(3) == 0 ? "train recall" : "train stop all",
                    4 or 5 or 6 or 7 => $"train add --at {(random.Next(2) == 0 ? "start" : "end")} --delay-ticks {random.Next(100)}",
                    8 => $"train remove {random.Next(1, 8)}",
                    9 => "track undo",
                    10 => "track build 500 600 560 620",
                    11 => $"track build {1200 * sign} {y} {1300 * sign} {y}",
                    12 => $"train stop {random.Next(1, 8)}",
                    13 => $"train start {random.Next(1, 8)}",
                    14 => "train start all",
                    15 => $"train assign {random.Next(1, 8)}",
                    16 => $"track remove {random.Next(1, 14)}",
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
                if (copy.ToJson() != json || !State(copy.Tracks).SequenceEqual(State(game.Tracks)) || copy.Tracks.LatestLengthMm != game.Tracks.LatestLengthMm ||
                    copy.Tracks.RouteCount != game.Tracks.RouteCount || copy.Tracks.RouteNumber != game.Tracks.RouteNumber)
                    throw new Exception($"seed {seed} step {step}: reload changed the game after {command}");
            }
        });
        string[] required = ["train add", "train recall --selected", "train remove", "train recall", "train stop", "train start", "train assign", "track undo", "track remove", "track loop", "track turnout", "route select"];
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
        var tracks = (System.Text.Json.Nodes.JsonNode n) => n["Tracks"]!["Tracks"]!;
        Reject("old version", n => n["Version"] = 5, "format 5");
        Reject("no version", n => n.AsObject().Remove("Version"), "not a railway save");
        Reject("missing part", n => n.AsObject().Remove("Traffic"), "damaged");
        Reject("unknown part", n => n["Extra"] = 1, "damaged");
        Reject("negative clock", n => n["Tick"] = -1, "clock");
        Reject("bad rules", n => n["Tracks"]!["Rules"]!["Cars"] = 0, "positive");
        Reject("null track", n => tracks(n)[0] = null, "damaged");
        Reject("lost host", n => tracks(n).AsArray().RemoveAt(0), "track 2");
        Reject("moved switch", n => tracks(n)[1]!["Start"]!["AtMm"] = 100000, "track 2");
        Reject("duplicate track", n => tracks(n)[1]!["Id"] = 1, "track 1");
        Reject("reused track number", n => n["Tracks"]!["LastTrack"] = 2, "track 3");
        Reject("bad route", n => n["Tracks"]!["RouteFrom"]!["Track"] = 9, "route");
        Reject("half a route", n => n["Tracks"]!["RouteFrom"] = null, "route");
        Reject("shared track", n => { int id = trains(n)[1]!["Id"]!.GetValue<int>(); trains(n)[1] = trains(n)[0]!.DeepClone(); trains(n)[1]!["Id"] = id; }, "same track");
        Reject("duplicate train", n => trains(n)[1]!["Id"] = 1, "train 1");
        Reject("reused number", n => n["Traffic"]!["LastId"] = 1, "train 2");
        Reject("train on missing track", n => trains(n)[0]!["Legs"]![0]!["Track"] = 9, "train 1");
        Reject("broken journey", n => trains(n)[0]!["Legs"]!.AsArray().Add(trains(n)[0]!["Legs"]![0]!.DeepClone()), "train 1");
        Reject("train off its journey", n => trains(n)[0]!["CentreMm"] = 9000000, "train 1");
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
