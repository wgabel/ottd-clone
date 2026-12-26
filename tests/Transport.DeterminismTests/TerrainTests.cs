using System.Text.Json.Nodes;
using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

// Height of the land and the rules for track on it.
internal static class TerrainTests
{
    private const uint Seed = 12345;
    // Regions with mountains in the world of this seed.
    private static readonly (int X, int Y)[] Regions = [(-17200, -15600), (-7600, -8000), (14000, -10000), (8400, 10000)];

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine($"PASS {name}");
    }

    internal static void Run()
    {
        Land();
        Rules();
        RandomTrack();
        Growth();
        Drawing();
        Recipes();
        Massifs();
        WideViews();
    }

    private static void Land()
    {
        var land = new Relief(Seed, new(Mountains.Medium));
        // Reference values catch a change of the formula, which would move the land under saved track.
        var known = Regions.Select(r => land.HeightMm(r.X + 77.3, r.Y - 41.9)).ToArray();
        Check(known.SequenceEqual(Reference), $"reference heights {string.Join(' ', known)}");

        var places = Enumerable.Range(0, 15000).Select(i => (X: (i % 150 - 75) * 795.5, Y: (i / 150 - 50) * 1203.25)).ToArray();
        double flat = places.AsParallel().Count(p => land.At(p.X, p.Y).Height == 0) / (double)places.Length;
        Check(flat is > 0.57 and < 0.65, $"about 60% of the land is flat, here {flat:P0}");
        var level = new Relief(Seed, default);
        Check(places.All(p => level.At(p.X, p.Y) == default) && new Relief(1, new(Mountains.Medium)).HeightMm(-7300, -8100) != land.HeightMm(-7300, -8100),
            "flat worlds have no height and every seed has its own land");

        // Any order, any thread and any neighbour give the same answer, also far away and beside negative numbers.
        (double X, double Y)[] asked = [.. Regions.SelectMany(r => Enumerable.Range(0, 3000).Select(i => (r.X + i % 60 * 9.7, r.Y + i / 60 * 11.3))), (0, 0), (-0.001, -0.001), (int.MaxValue, int.MinValue)];
        var first = asked.Select(p => land.At(p.X, p.Y)).ToArray();
        var other = new Relief(Seed, new(Mountains.Medium));
        Check(asked.Reverse().AsParallel().AsOrdered().Select(p => other.At(p.X, p.Y)).ToArray().Reverse().SequenceEqual(first), "height does not depend on order or threads");

        double jump = 0;
        int rock = 0, high = 0;
        foreach (var (x, y) in Regions)
            for (int i = 0; i < 40000; i++)
            {
                double u = x + i % 200 * 5.1, v = y + i / 200 * 5.3;
                var (a, b) = (land.At(u, v), land.At(u + 0.01, v));
                jump = Math.Max(jump, Math.Abs(a.Height - b.Height));
                if (a.Height > 40.001 && !a.Rock) throw new Exception("High land that is not rock");
                if (a.Rock) rock++;
                if (a.Height > 40) high++;
            }
        Check(jump < 0.2 && rock > high && high > 1000, $"land is continuous within {jump:F3} m and everything above 40 m is rock, {rock} places of which {high} high");
        // Corners carry the steepness of the land around them.
        for (int i = 0; i < 4000; i++)
        {
            long a = Regions[1].X / 8 + i % 80, b = Regions[1].Y / 8 + i / 80;
            double dx = (land.Corner(a + 1, b).Height - land.Corner(a - 1, b).Height) / 16, dy = (land.Corner(a, b + 1).Height - land.Corner(a, b - 1).Height) / 16;
            double expected = Math.Max(land.Corner(a, b).Height / 40, Math.Sqrt(dx * dx + dy * dy) / 0.58);
            if (Math.Abs(expected - land.Corner(a, b).Bare) > 1e-9 || land.At(a * 8, b * 8) != land.Corner(a, b)) throw new Exception($"Corner {a},{b}");
        }
        Check(true, "rock begins at 58% steepness or 40 m");
        double Top(Mountains m) { var l = new Relief(Seed, new(m)); return Enumerable.Range(0, 10000).Max(i => l.At(Regions[0].X + i % 100 * 12, Regions[0].Y + i / 100 * 12).Height); }
        Check(Top(Mountains.Low) < Top(Mountains.Medium) && Top(Mountains.Medium) < Top(Mountains.Tall), "low, medium and tall");
    }
    private static readonly long[] Reference = [15519, 38847, 15632, 8819];

    private static Railway World(RailScenario? rules = null, Mountains mountains = Mountains.Medium) => new((rules ?? new()) with { Mountains = mountains }, Seed);

    // Previews of straight track around a region, always the same ones.
    private static IEnumerable<(BuildPoint From, BuildPoint To)> Lines(int seed, int count, int longest = 160)
    {
        var random = new Random(seed);
        for (int i = 0; i < count; i++)
        {
            var (x, y) = Regions[i % Regions.Length];
            BuildPoint from = new(x + random.Next(-1200, 1200), y + random.Next(-1200, 1200));
            yield return (from, new(from.X + random.Next(-longest, longest), from.Y + random.Next(-longest, longest)));
        }
    }

    private static void Rules()
    {
        var railway = World();
        var proposals = Lines(1, 6000).Select(l => (l.From, l.To, Plan: railway.Preview(l.From, l.To))).ToArray();
        int Count(string reason) => proposals.Count(p => p.Plan.Error?.Contains(reason) == true);
        Check(proposals.Count(p => p.Plan is { Valid: true, Slope: > 1 }) > 100 && Count("Too steep") > 100 && Count("Rock. Go") > 100 && Count("below the land") > 5 && Count("above the land") > 5,
            "track climbs hills and is refused for each reason");

        // Both sides of every limit. The rest of the rules stays out of the way.
        var climb = proposals.First(p => p.Plan is { Valid: true, Slope: > 3.2 and < 3.8 });
        Check(World(new() { MaxSlope = 4 }).Preview(climb.From, climb.To).Valid && World(new() { MaxSlope = 3 }).Preview(climb.From, climb.To).Error!.Contains("Too steep"), "both sides of the steepest slope");
        var dig = proposals.First(p => p.Plan is { Valid: true } plan && Math.Max(plan.CutMm, plan.FillMm) is > 3200 and < 3800);
        Check(World(new() { MaxDigging = 4 }).Preview(dig.From, dig.To).Valid && World(new() { MaxDigging = 3 }).Preview(dig.From, dig.To).Error!.Contains("More than 3 m"), "both sides of the digging limit");
        var wide = new RailScenario { MaxSlope = 100, MaxDigging = 500 };
        var top = proposals.First(p => p.Plan.Error?.Contains("Rock. Go") == true);
        Check(World(wide).Preview(top.From, top.To).Error!.Contains("Rock. Go") && World(wide with { RockHeight = 10000, RockSlope = 10000 }).Preview(top.From, top.To).Valid, "rock stops track whatever the other limits are");
        Check(World(null, Mountains.Low).Preview(top.From, top.To).StartHeightMm <= railway.Preview(top.From, top.To).StartHeightMm, "mountain height belongs to the world");
        foreach (var bad in new Func<RailScenario>[] { () => new() { RockHeight = 0 }, () => new() { RockSlope = 0 }, () => new() { MaxSlope = -1 }, () => new() { MaxDigging = -1 }, () => new() { Mountains = (Mountains)9 }, () => new() { PineForest = true, Mountains = Mountains.Low } })
            try { _ = new Railway(bad()); throw new Exception("Bad rules accepted"); } catch (ArgumentException) { }
        Check(Session.PineCrossing().Railway.Land.IsFlat && Session.Create([]).Railway.Rules.Mountains == Mountains.Medium, "Pine Crossing is flat and new worlds have mountains");
    }

    // Lays random connected track over hills and compares it with a slower calculation that uses nothing but the land.
    private static void RandomTrack()
    {
        int laid = 0, joined = 0, above = 0, below = 0, moved = 0;
        for (int seed = 0; seed < 24; seed++)
        {
            var random = new Random(seed);
            var rules = seed % 3 == 0 ? new RailScenario { MaxSlope = 12, MaxDigging = 9, RockHeight = 60 } : new RailScenario { Mountains = seed % 3 == 1 ? Mountains.Low : Mountains.Medium };
            var game = new Session(Seed, rules with { Mountains = rules.Mountains == default ? Mountains.Medium : rules.Mountains });
            var railway = game.Railway;
            var land = new Relief(Seed, railway.Rules.Land);
            var (cx, cy) = Regions[seed % Regions.Length];
            for (int i = 0; i < 260; i++)
            {
                BuildPoint from = new(cx + random.Next(-900, 900), cy + random.Next(-900, 900));
                if (!railway.Tracks.IsEmpty && random.Next(4) != 0)
                {
                    var host = railway.Tracks[random.Next(railway.Tracks.Length)].Path;
                    var p = host.PointAt(random.Next(3) == 0 ? random.NextInt64(host.LengthMm) : host.LengthMm);
                    from = new((int)Math.Round(p.X), (int)Math.Round(p.Y));
                }
                railway.Place(from, new(from.X + random.Next(-150, 150), from.Y + random.Next(-150, 150)));
            }
            foreach (var track in railway.Tracks)
            {
                laid++;
                double length = track.Path.LengthMm / 1000d;
                if (Math.Abs(track.EndHeightMm - track.StartHeightMm) / 10d > railway.Rules.MaxSlope * length + 1e-6) throw new Exception("Track is too steep");
                foreach (var (at, joint) in new[] { (0L, track.Start), (track.Path.LengthMm, track.End) })
                {
                    var p = track.Path.PointAt(at);
                    if (joint is { } j) { joined++; if (railway.Tracks[j.Track].HeightMm(j.AtMm) != track.HeightMm(at)) throw new Exception("A step between joined tracks"); }
                    else if (Math.Abs(track.HeightMm(at) / 1000d - land.At(p.X, p.Y).Height) > 0.001) throw new Exception("An open end leaves the land");
                }
                for (long at = 0; at <= track.Path.LengthMm; at += 1000)
                {
                    var p = track.Path.PointAt(at);
                    var here = land.At(p.X, p.Y);
                    double off = (track.StartHeightMm + (track.EndHeightMm - track.StartHeightMm) * (at / 1000d) / length) / 1000 - here.Height;
                    if (here.Rock || Math.Abs(off) > railway.Rules.MaxDigging + 0.002) throw new Exception($"Track {off:F2} m off the land, rock {here.Rock}");
                    if (off > 1) above++;
                    if (off < -1) below++;
                }
            }
            // Heights survive a save exactly and undo gives back the very same land.
            string text = game.ToJson();
            var again = Session.FromJson(text);
            if (again.ToJson() != text || !again.Railway.Tracks.Select(t => (t.StartHeightMm, t.EndHeightMm)).SequenceEqual(railway.Tracks.Select(t => (t.StartHeightMm, t.EndHeightMm)))) throw new Exception("Save changed the heights");
            if (Lines(seed, 40).Any(l => again.Railway.Preview(l.From, l.To).Error != railway.Preview(l.From, l.To).Error)) throw new Exception("A loaded world builds differently");
            if (railway.Tracks.Length > 0)
            {
                var last = railway.Tracks[^1];
                var ends = (last.Path.PointAt(0), last.Path.PointAt(last.Path.LengthMm));
                if (railway.Undo() != null) throw new Exception("Undo");
                if (last.Start == null && last.End == null)
                {
                    moved++;
                    var back = railway.Preview(new((int)Math.Round(ends.Item1.X), (int)Math.Round(ends.Item1.Y)), new((int)Math.Round(ends.Item2.X), (int)Math.Round(ends.Item2.Y)));
                    if (!back.Valid || back.StartHeightMm != last.StartHeightMm || back.EndHeightMm != last.EndHeightMm) throw new Exception("Undo changed the land");
                }
            }
        }
        Check(laid > 300 && joined > 150 && above > 300 && below > 300 && moved > 0, $"{laid} random tracks keep to the land, {joined} joints, {above} m on banks, {below} m in cuttings");

        // Speed and distance do not change on a slope.
        var hill = World();
        var line = Lines(3, 4000, 220).First(l => hill.Preview(l.From, l.To) is { Valid: true, Slope: > 4 });
        var plain = new Railway(new() { Mountains = Mountains.Flat }, Seed);
        foreach (var r in new[] { hill, plain })
            foreach (var order in new Func<string?>[] { () => r.Place(line.From, line.To), () => r.AddDepot(line.From), () => r.AddDepot(line.To), () => r.CreateTrain(1), () => r.ChangeTrain(1, 1, WagonKind.Open, 1), () => r.SendTrain(1, 2) })
                if (order() is { } error) throw new Exception(error);
        double steepest = 0;
        for (int tick = 0; tick < 2000 && hill.Trains[0].Depot != 2; tick++)
        {
            hill.Run(tick, 1); plain.Run(tick, 1);
            var (a, b) = (hill.PlaceInTrain(1, 0), plain.PlaceInTrain(1, 0));
            if (a?.Pose != b?.Pose || hill.Trains[0].SpeedUm != plain.Trains[0].SpeedUm) throw new Exception("A slope changed the train");
            if (a is { } p) steepest = Math.Max(steepest, Math.Abs(p.HeightMm - hill.Tracks[0].StartHeightMm));
        }
        Check(hill.Trains[0].Depot == 2 && steepest > 1000, "a train follows the climb at its usual speed");

        // Damaged heights are found.
        var level = new Session(7);
        level.Railway.Place(new(0, 0), new(100, 0));
        level.Railway.Place(new(100, 0), new(200, 0));
        var save = JsonNode.Parse(level.ToJson())!;
        save["Railway"]!["Tracks"]![1]!["StartHeightMm"] = 5;
        try { Session.FromJson(save.ToJsonString()); throw new Exception("Step accepted"); } catch (InvalidDataException) { }
        save["Railway"]!["Tracks"]![1]!["StartHeightMm"] = 0; save["Railway"]!["Tracks"]![1]!["EndHeightMm"] = long.MaxValue;
        try { Session.FromJson(save.ToJsonString()); throw new Exception("Height accepted"); } catch (InvalidDataException) { }
        Console.WriteLine("PASS a save with a step between tracks or an impossible height is rejected");
    }

    private static void Growth()
    {
        var shape = new LandShape(Mountains.Medium);
        var land = new Relief(Seed, shape);
        int bare = 0, kept = 0;
        foreach (var (x, y) in Regions)
        {
            var w = new Window(x, y, x + 500, y + 500);
            var world = Preview.World(Seed, false, [], shape);
            var trees = ForestGenerator.Sample(world, w).ToArray();
            var all = ForestGenerator.Sample(world with { Land = default }, w).ToArray();
            // Swamps and sand lie only on low land, so where the flat world has them the plants differ.
            var flat = new Relief(Seed, default);
            bool Firm(Tree t) => Planting.At(Seed, flat, t.X, t.Y).Share == 0;
            if (trees.Any(t => land.At(t.X, t.Y).Rock) || !trees.Where(Firm).SequenceEqual(all.Where(t => Firm(t) && !land.At(t.X, t.Y).Rock))) throw new Exception("Trees on rock");
            if (Undergrowth.Sample(world, w).Any(p => land.At(p.X, p.Y).Rock) || GroundObjects.Sample(world, w).Any(p => land.At(p.X, p.Y).Rock)) throw new Exception("Plants on rock");
            (bare, kept) = (bare + all.Length - trees.Length, kept + trees.Length);
        }
        Check(bare > 200 && kept > 200, "nothing grows on rock and hills keep their plants");
    }

    // The land that clients draw is the land of the rules, except for cuttings and banks around track.
    private static void Drawing()
    {
        var railway = World();
        var land = railway.Land;
        foreach (var x in new[] { 8140, 8300 }) railway.Place(new(x, x == 8140 ? 10420 : 10540), new(x == 8140 ? 8360 : 8460, x == 8140 ? 10420 : 10540));
        var ground = new Earthworks(land, [.. railway.Tracks.Select(t => new BuiltTrack(t.Path, t.StartHeightMm, t.EndHeightMm))]);

        // Corners that neighbouring windows share are the same in both, also where track crosses the border.
        var corners = new Dictionary<(double, double), LandCorner>();
        var middle = new Window(8192, 10240, 8448, 10496);
        int shared = 0, moved = 0;
        foreach (var w in new[] { middle, new(7936, 10240, 8192, 10496), new(8192, 10496, 8448, 10752), new(8448, 10240, 8704, 10496) })
        {
            var mesh = new LandMesh(ground, w);
            foreach (var c in mesh.Corners)
            {
                if (corners.TryGetValue((c.X, c.Y), out var other)) { shared++; if (other != c) throw new Exception($"Seam at {c.X}, {c.Y}"); }
                corners[(c.X, c.Y)] = c;
                if (!c.Dug && c.Bare <= 1 && Math.Abs(c.Height - land.At(c.X, c.Y).Height) > 0.3) throw new Exception("Land is drawn at a wrong height");
                if (!c.Dug) continue;
                moved++;
                if (!railway.Tracks.Any(t => t.Path.Within(c.X, c.Y, Earthworks.Reach))) throw new Exception("Earth moved far from track");
            }
            for (int i = 0; i < mesh.Triangles.Count; i += 3)
            {
                var (a, b, c) = (mesh.Corners[mesh.Triangles[i]], mesh.Corners[mesh.Triangles[i + 1]], mesh.Corners[mesh.Triangles[i + 2]]);
                if ((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X) <= 0) throw new Exception("Triangle is turned over");
            }
        }
        // Squares of different sizes meet without gaps, close to track, at the border of rock and in the mesh for wide views.
        int joints = 0, carved = 0;
        foreach (int step in new[] { 2, 4 })
        foreach (var w in new[] { middle, new(8960, 9728, 9216, 9984), new(8960, 9984, 9216, 10240) })
        {
            var mesh = new LandMesh(ground, w, step);
            var known = mesh.Corners.ToDictionary(c => (c.X, c.Y), c => c.Height);
            carved += mesh.Corners.Count(c => c.Large != default);
            for (int i = 0; i < mesh.Triangles.Count; i++)
            {
                var (a, b) = (mesh.Corners[mesh.Triangles[i]], mesh.Corners[mesh.Triangles[i % 3 == 2 ? i - 2 : i + 1]]);
                double length = Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);
                if (a.X != b.X && a.Y != b.Y) continue;
                for (double d = 1; d < length; d++)
                {
                    if (!known.TryGetValue((a.X + (b.X - a.X) * d / length, a.Y + (b.Y - a.Y) * d / length), out double h)) continue;
                    joints++;
                    if (Math.Abs(h - a.Height - (b.Height - a.Height) * d / length) > 0.02) throw new Exception($"Gap in the land beside {a.X}, {a.Y}");
                }
            }
            if (mesh.Corners.Any(c => c.Large != default && c.Bare <= 1)) throw new Exception("Gully in land that can be built on");
            if (mesh.Top > new Relief(Seed, new(Mountains.Medium)).Highest) throw new Exception("Rock is drawn too high");
        }
        Check(joints > 100 && carved > 1000, $"no gaps between fine and coarse land at {joints} places, and {carved} corners of gullies only in rock");
        Check(shared > 60 && moved > 1000, $"drawn land matches the rules, {shared} shared corners and {moved} in cuttings and banks");

        // The ground under the ballast is level with the track everywhere, so rails are never buried and never float.
        double off = 0;
        foreach (var track in railway.Tracks)
            for (long mm = 0; mm <= track.Path.LengthMm; mm += 500)
            {
                var p = track.Path.PointAt(mm);
                foreach (double side in new[] { -3, 0, 3 })
                {
                    var q = p.Offset(side);
                    off = Math.Max(off, Math.Abs(ground.At(q.X, q.Y).Height - track.HeightMm(mm) / 1000d));
                }
            }
        Check(off < 0.05, $"ground follows the track within {off * 1000:F0} mm");
        Check(new Earthworks(land, []).At(8250, 10420) is { Dug: false } wild && wild.Height == land.At(8250, 10420).Height, "without track the land is as it was");

        // A line of sight stops at the first land in its way.
        var random = new Random(3);
        int highest = land.IsFlat ? 0 : new Relief(Seed, new(Mountains.Medium)).Highest;
        for (int i = 0; i < 300; i++)
        {
            double turn = random.NextDouble() * Math.Tau, x = 8420 + random.Next(-300, 300), y = 10000 + random.Next(-300, 300), rx = Math.Cos(turn) * 0.9, ry = Math.Sin(turn) * 0.9;
            var hit = ground.Hit(x, y, highest, rx, ry);
            double down = Math.Abs(rx) > Math.Abs(ry) ? (hit.X - x) / rx : (hit.Y - y) / ry, h = highest - down;
            if (Math.Abs(h - ground.At(hit.X, hit.Y).Height) > 0.2) throw new Exception("Line of sight misses the land");
            for (double d = 0; d < down - 1; d += 1)
                if (ground.At(x + d * rx, y + d * ry).Height > highest - d + 0.01) throw new Exception("Line of sight goes through a mountain");
        }
        Console.WriteLine("PASS lines of sight stop at the land");

        var flat = new Earthworks(new(Seed, default), [new(PineCrossing.Line)]);
        Check(new LandMesh(flat, new(0, 0, 256, 256)) is { Triangles.Count: 0 } && flat.At(0, 0) == default, "flat land needs no triangles");
        var tall = new Relief(Seed, new(Mountains.Tall));
        double top = Regions.SelectMany(r => Enumerable.Range(0, 10000).Select(i => tall.At(r.X + i % 100 * 24, r.Y + i / 100 * 24).Height)).Max();
        Check(top > 200 && top <= tall.Highest, "no land is higher than promised");
    }

    // The workshop of the desktop game tries other numbers. The game always uses the same ones.
    private static void Recipes()
    {
        const int side = 72;
        int[] Heights(MountainRecipe? recipe, out Relief land, int side = side)
        {
            var made = land = new Relief(Seed, new(Mountains.Medium), recipe);
            return [.. Regions.AsParallel().AsOrdered().SelectMany(r => Enumerable.Range(0, side * side).Select(i => (int)Math.Round(made.Corner(r.X / 8 + i % side - side / 2, r.Y / 8 + i / side - side / 2).Height * 1000)))];
        }
        // A fingerprint of 160,000 corners, taken before the numbers became a recipe.
        ulong print = Heights(null, out _, 200).Aggregate(14695981039346656037, (hash, h) => unchecked((hash ^ (uint)h) * 1099511628211));
        Check(print == 0xa2012bf575c617c3, $"the land of the game has not moved, {print:x}");

        var game = MountainRecipe.Game;
        var usual = Heights(null, out _);
        (string Step, MountainRecipe Without)[] steps =
        [
            ("regions", game with { Regions = false }), ("kinds", game with { Kinds = false }), ("valleys", game with { Valleys = false }), ("hills", game with { Hills = false }),
            ("ranges", game with { Ranges = false }), ("crags", game with { Crags = false }), ("peaks", game with { Peaks = false }), ("blending", game with { Blending = false }),
            ("grooves", game with { Grooves = false }), ("ledges", game with { Ledges = false }), ("terraces", game with { Terraces = false })
        ];
        foreach (var (step, without) in steps)
        {
            var heights = Heights(without, out var land);
            if (heights.SequenceEqual(usual)) throw new Exception($"Nothing changes without {step}");
            if (heights.Max() > land.Highest * 1000) throw new Exception($"Too high without {step}");
        }
        Check(true, $"each of {steps.Length} steps can be left out");

        // The ends of the sliders. Every summit reaches down to its foot, except where the plain cuts it off.
        MountainRecipe[] extremes =
        [
            game with { PeakHeight = 450, PeakSteepness = 0.6, PeakSpacing = 150, PeakRarity = 0, Valleys = false }, game with { CragHeight = 250, CragSteepness = 0.6, CragSpacing = 70, Valleys = false },
            game with { RangeHeight = 350, RangeSides = 150, RangeSharpness = 1, Valleys = false }, game with { HillHeight = 200, Swell = 100, Valleys = false, Peaks = false, Crags = false, Ranges = false },
            game with { Blend = 5, LedgeHeight = 60, LedgeStrength = 1, TerraceHeight = 80 }, game with { Regions = false, Kinds = false, Valleys = false, PeakSides = 9, PeakRidged = 0 }
        ];
        foreach (var recipe in extremes)
        {
            int top = Heights(recipe, out var land).Max();
            if (top > land.Highest * 1000 || top < 50000) throw new Exception($"Highest land {top} mm, promised {land.Highest} m, with {recipe}");
        }
        var smooth = game with { PeakHeight = 450, PeakSteepness = 0.6, PeakSpacing = 150, PeakRarity = 0, PeakRidged = 0, Valleys = false, Ledges = false, Grooves = false, Terraces = false, Crags = false, Ranges = false, Hills = false };
        var whole = Heights(smooth, out _);
        double steepest = Enumerable.Range(0, whole.Length).Where(i => i % side > 0 && whole[i] > 0 && whole[i - 1] > 0).Max(i => Math.Abs(whole[i] - whole[i - 1]) / 8000d);
        Check(steepest < 3, $"summits at the ends of the sliders are whole and not too high, steepest {steepest:F2}");
    }

    // The new way to make mountains, so far only for the workshop. Details must follow the main shape.
    private static void Massifs()
    {
        const int side = 340;
        var usual = MassifRecipe.Usual;
        var plain = usual with { Spurs = false, Bumps = false, Crags = false, Grooves = false, Ledges = false, Tables = false };
        double[] Heights(LandRecipe recipe, int part = side)
        {
            var land = new Relief(Seed, new(Mountains.Medium), recipe);
            var heights = Regions.AsParallel().AsOrdered().SelectMany(r => Enumerable.Range(0, part * part).Select(i => land.Corner(r.X / 8 + i % part - part / 2, r.Y / 8 + i / part - part / 2).Height)).ToArray();
            if (heights.Max() > land.Highest || heights.Max() < 40) throw new Exception($"Highest land {heights.Max()} m, promised {land.Highest} m, with {recipe}");
            return heights;
        }
        var all = Heights(usual);
        var shape = Heights(plain);
        // The highest place within 200 m is a summit. Each stands on the highest third of the main shape, small ones too.
        int summits = 0, walls = 0, edges = 0;
        double lowest = 1;
        var sorted = shape.Order().ToArray();
        for (int r = 0; r < Regions.Length; r++)
            for (int j = 25; j < side - 25; j++)
                for (int i = 25; i < side - 25; i++)
                {
                    int k = (r * side + j) * side + i;
                    double h = all[k];
                    if (h == 0 != (all[k + 1] == 0)) { edges++; if (Math.Max(h, all[k + 1]) > 3) walls++; }
                    if (h < 80) continue;
                    bool top = true;
                    for (int v = -25; v <= 25 && top; v++) for (int u = -25; u <= 25 && top; u++) top = all[k + v * side + u] <= h;
                    if (!top) continue;
                    summits++;
                    int place = Array.BinarySearch(sorted, shape[k]);
                    lowest = Math.Min(lowest, (place < 0 ? ~place : place) / (double)sorted.Length);
                }
        Check(summits > 10 && lowest > 2 / 3d, $"all {summits} summits stand on the highest {1 - lowest:P0} of the main shape");
        Check(edges > 100 && walls == 0, $"mountains fade out at {edges} edges of the plain");

        // Hills belong to the foot of the mountains. Neither their height nor their size may move land above them.
        var bare = Heights(plain);
        int raised = 0;
        foreach (var (high, size) in new[] { (50, 165), (190, 60), (190, 500) })
        {
            var hills = Heights(plain with { Bumps = true, BumpHeight = high, BumpSize = size });
            for (int k = 0; k < bare.Length; k++)
            {
                if (hills[k] != bare[k]) raised++;
                if (bare[k] >= high ? hills[k] != bare[k] : hills[k] < bare[k] || hills[k] > high + 0.01) throw new Exception($"Hills up to {high} m change land from {bare[k]} to {hills[k]} m");
            }
        }
        Check(raised > 10000, "hills raise only land below their height");

        const int small = 72;
        var few = Heights(usual, small);
        MassifRecipe[] without =
        [
            usual with { Regions = false }, usual with { Shape = false }, usual with { Profile = false }, usual with { Spurs = false }, usual with { Ridges = true }, usual with { Bumps = false },
            usual with { Crags = true }, usual with { Grooves = true }, usual with { Ledges = false }, usual with { Tables = false }
        ];
        foreach (var recipe in without) if (Heights(recipe, small).SequenceEqual(few)) throw new Exception($"Nothing changes with {recipe}");
        MassifRecipe[] ends =
        [
            usual with { Height = 600, BumpHeight = 200, Crags = true, CragHeight = 150, Steepness = 1, SpurSize = 100, SpurShrink = 0.8 }, usual with { Height = 600, Steepness = 5, Ridges = true, RidgeDepth = 0.95, ShapeSize = 300, SpurDepth = 0.95, SpurVariation = 1, SpurBranching = 3 },
            usual with { Height = 50, TableShare = 1, TableHeight = 200 }, usual with { Profile = false, LedgeHeight = 150, LedgeSize = 20, LedgeStrength = 1, GrooveDepth = 0 }, usual with { LedgeHeight = 150, LedgeSize = 600, LedgeStrength = 1 }
        ];
        foreach (var recipe in ends) Heights(recipe, small);
        Check(Heights(usual with { }, small).SequenceEqual(few), "every step of the new mountains can be left out and none rises too high");
    }

    // Very wide views have fewer corners, but those stand exactly on the land of the rules.
    private static void WideViews()
    {
        int count = 0;
        foreach (LandRecipe recipe in new LandRecipe[] { MountainRecipe.Game, MassifRecipe.Usual })
            foreach (var region in Regions)
            foreach (int step in new[] { 16, 32 })
            {
                var land = new Relief(Seed, new(Mountains.Medium), recipe);
                var (x, y) = (region.X / 1024 * 1024, region.Y / 1024 * 1024);
                WideLand left = new(land, new(x - 1024, y, x, y + 1024), step), right = new(land, new(x, y, x + 1024, y + 1024), step);
                foreach (var c in left.Corners.Concat(right.Corners))
                {
                    if (c.Height != land.Corner((long)c.X / 8, (long)c.Y / 8).Height) throw new Exception($"Wide land differs at {c.X}, {c.Y}");
                    count++;
                }
                // Raised land goes on in the next window without a gap.
                var border = right.Corners.Where(c => c.X == x).ToDictionary(c => c.Y, c => c.Height);
                if (left.Corners.Any(c => c.X == x && c.Height > 0 && (!border.TryGetValue(c.Y, out double h) || h != c.Height))) throw new Exception("Gap between wide windows");
                if (left.Triangles.Count > 6 * (1024 / step) * (1024 / step)) throw new Exception("Too many triangles");
            }
        Check(count > 5000 && new WideLand(new(Seed, default), new(0, 0, 1024, 1024), 32).Triangles.Count == 0, $"wide views stand on the land at {count} corners and have no gaps");
    }
}
