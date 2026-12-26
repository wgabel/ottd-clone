using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

// Lakes, which nobody can build on, and swamps and sand, which are only a look.
internal static class LakeTests
{
    private const uint Seed = 12345;

    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine($"PASS {name}");
    }

    internal static void Run()
    {
        Amounts();
        Rules();
        Swamps();
        InWater();
        Sand();
    }

    private static void Amounts()
    {
        var places = Enumerable.Range(0, 14400).Select(i => (X: (i % 120 - 60) * 795.5, Y: (i / 120 - 60) * 803.25)).ToArray();
        double Share(Mountains mountains, Lakes lakes)
        {
            var land = new Relief(Seed, new(mountains, Lakes: lakes));
            var plain = places.AsParallel().Where(p => land.At(p.X, p.Y).Height == 0).ToArray();
            return plain.AsParallel().Count(p => land.At(p.X, p.Y).Water) / (double)plain.Length;
        }
        double[] shares = [.. new[] { Lakes.None, Lakes.Few, Lakes.Medium, Lakes.Many }.Select(l => Share(Mountains.Flat, l))], among = [.. new[] { Lakes.Few, Lakes.Medium, Lakes.Many }.Select(l => Share(Mountains.Medium, l))];
        Check(shares[0] == 0 && shares.Concat([0, .. among]).Zip(new[] { 0, 0.03, 0.06, 0.12, 0, 0.03, 0.06, 0.12 }).All(s => Math.Abs(s.First - s.Second) <= 0.025),
            $"lakes cover about 0, 3, 6 and 12% of the plain, here {string.Join(' ', shares.Select(s => $"{s:P1}"))}");

        var tall = new Relief(Seed, new(Mountains.Tall, Lakes: Lakes.Many));
        var bare = new Relief(Seed, new(Mountains.Tall));
        // A narrow grid finds every place where water could meet a slope.
        var near = Enumerable.Range(0, 160000).Select(i => (X: (i % 400 - 200) * 37.0, Y: (i / 400 - 200) * 37.0)).ToArray();
        Check(near.AsParallel().All(p => tall.At(p.X, p.Y) is var at && at.Height == bare.At(p.X, p.Y).Height && at.Bare == bare.At(p.X, p.Y).Bare &&
            (!at.Water || at.Height == 0 && tall.At(p.X + 20, p.Y).Height == 0 && tall.At(p.X, p.Y - 20).Height == 0)), "lakes lie on the plain, end before the land rises and never change them");

        // Any order and any thread give the same answer, and the picture has the samples of the rules.
        var again = new Relief(Seed, new(Mountains.Tall, Lakes: Lakes.Many));
        Check(near.Reverse().AsParallel().All(p => again.At(p.X, p.Y) == tall.At(p.X, p.Y)), "lakes do not depend on the order of questions");
        var (left, bottom) = (-260, 90);
        var sheet = new Surface(Seed, tall, left, bottom, 128);
        Check(Enumerable.Range(0, 128 * 128).All(i => sheet.Wet[2 * i] == (float)tall.Water.Sample(left + i % 128, bottom + i / 128) &&
            Math.Abs(tall.Water.At((left + i % 128 + 0.5) * Water.Cell, (bottom + i / 128 + 0.5) * Water.Cell) - tall.Water.Sample(left + i % 128, bottom + i / 128)) < 1e-12),
            "lakes are drawn where the rules have them");
        // A reference place catches a change of the formula, which would move lakes under saved track.
        double known = new Water(Seed, new(Mountains.Medium, Lakes: Lakes.Medium)).Sample(100, -500);
        Check(Math.Abs(known - Reference) < 1e-12, $"reference value of lakes {known:R}");
    }

    private const double Reference = 0.01172373987287545;

    private static void Rules()
    {
        // A row of places through the middle of a lake, with dry land on both sides.
        var game = Session.Create(["--mountains", "flat", "--craters", "none"]);
        var land = game.Railway.Land;
        Check(game.Railway.Rules.Lakes == Lakes.Medium && Session.PineCrossing().Railway.Land.IsEmpty, "new worlds have medium lakes and Pine Crossing has none");
        int y = 0, west = 0, east = 0;
        for (y = -4000; y < 4000 && east == 0; y += 40)
            for (int x = -4000; x < 4000 && east == 0; x += 10)
            {
                if (land.At(x, y).Water || !land.At(x + 10, y).Water) continue;
                int end = x + 10;
                while (land.At(end, y).Water) end++;
                if (end - x > 100) (west, east) = (x, end);
            }
        y -= 40;
        string? Refused(int x1, int y1, int x2, int y2) => game.Railway.Preview(new(x1, y1), new(x2, y2)).Error;
        int middle = (west + east) / 2, shore = west;
        while (!land.At(shore + 1, y).Water) shore++;
        Check(Refused(west - 60, y, east + 60, y) == "Water. Go around it" && Refused(west - 60, y, middle, y) == "Water. Go around it" && Refused(middle - 20, y, middle + 20, y) == "Water. Go around it", "nobody builds on water, also not from shore to shore");
        Check(Refused(shore - 50, y, shore, y) == null && Refused(shore - 50, y, shore + 1, y) == "Water. Go around it", "track may reach the shore and not one metre more");
        var dry = Session.Create(["--mountains", "flat", "--lakes", "none", "--craters", "none"]);
        Check(dry.Railway.Preview(new(west - 60, y), new(east + 60, y)).Error == null, "the same track is allowed without lakes");

        // Track that ends at the shore survives a save, and so does the amount of water.
        game.Apply(["track", "build", $"{shore - 50}", $"{y}", $"{shore}", $"{y}"]);
        game.Run(77);
        var reloaded = Session.FromJson(game.ToJson());
        Check(reloaded.ToJson() == game.ToJson() && reloaded.Railway.Rules.Lakes == Lakes.Medium && reloaded.Railway.Land.At(middle, y).Water, "lakes survive a save");

        Parallel.For(0, 40, seed =>
        {
            var full = Session.Create(["--game", "--seed", $"{seed}", "--lakes", "many", "--craters", "none"]).Railway;
            var actors = full.Industry.Actors;
            bool ok = actors.All(a => Enumerable.Range(0, 61 * 61).All(i => !full.Land.At(a.X + (i % 61 - 30) * 1.5, a.Y + (i / 61 - 30) * 1.5).Water || double.Hypot(i % 61 - 30, i / 61 - 30) * 1.5 > Industry.Footprint - 10));
            // The first five places form the first trade.
            for (int i = 1; i < 5; i++)
                for (double t = 0; t <= 1; t += 0.02)
                    ok &= !full.Land.At(actors[i - 1].X + (actors[i].X - actors[i - 1].X) * t, actors[i - 1].Y + (actors[i].Y - actors[i - 1].Y) * t).Water;
            if (!ok) throw new Exception($"A place stands in water: seed {seed}");
        });
        Console.WriteLine("PASS places stand on dry land and no lake cuts the first trade in 40 worlds");
    }

    private static void Swamps()
    {
        int reeds = 0, living = 0, before = 0, dead = 0;
        var pairs = new List<(double Swamp, bool Shore)>();
        for (uint seed = 1; seed <= 4; seed++)
        {
            var shape = new LandShape(Mountains.Medium, Lakes: Lakes.Many);
            var land = new Relief(seed, shape);
            for (int i = 0; i < 20000; i++)
            {
                double x = (i % 200 - 100) * 61, y = (i / 200 - 50) * 61, swamp = Planting.Swamp(seed, land, x, y);
                if (swamp is < 0 or > 1 || swamp > 0 && WorldMaps.Moisture.At(seed, x, y) < 0.62 || swamp > 0 && land.At(x, y).Height > 6) throw new Exception("Swamp in the wrong place");
                double level = land.Water.At(x, y);
                if (level <= 0 && land.At(x, y).Height == 0) pairs.Add((swamp, level > -0.05));
            }
            foreach (var (x, y) in Enumerable.Range(0, 400).Select(i => ((i % 20 - 10) * 512, (i / 20 - 10) * 512)).Where(p => Planting.Swamp(seed, land, p.Item1 + 128, p.Item2 + 128) > 0.9).Take(4))
            {
                var w = new Window(x, y, x + 256, y + 256);
                var world = Preview.World(seed, false, [], shape);
                var trees = ForestGenerator.Sample(world, w, land).ToArray();
                var plants = Undergrowth.Sample(world, w, null, land).ToArray();
                if (trees.Any(t => !land.At(t.X, t.Y).Usable) || plants.Any(p => !land.At(p.X, p.Y).Usable) || GroundObjects.Sample(world, w, null, land).Any(o => !land.At(o.X, o.Y).Usable)) throw new Exception("Something grows in water");
                if (plants.Any(p => p.Kind == Thing.Reeds && Planting.Swamp(seed, land, p.X, p.Y) == 0)) throw new Exception("Reeds outside a swamp");
                reeds += plants.Count(p => p.Kind == Thing.Reeds);
                bool Deep(Tree t) => Planting.Swamp(seed, land, t.X, t.Y) > 0.9;
                living += trees.Count(t => t.Species != Thing.DeadTree && Deep(t));
                dead += trees.Count(t => t.Species == Thing.DeadTree && Deep(t));
                // What the maps alone would grow in the same deep swamp.
                for (int k = 0; k < 42 * 42; k++)
                    if (Planting.Swamp(seed, land, x + k % 42 * 6, y + k / 42 * 6) > 0.9 && land.At(x + k % 42 * 6, y + k / 42 * 6).Usable) before++;

                // Plants keep off track and come back. Swamps never stop anybody.
                var track = RailCurve.Straight(x, y + 128, x + 256, y + 128)!;
                var built = ForestGenerator.Sample(world with { Built = [track] }, w, land).ToArray();
                if (!built.SequenceEqual(trees.Where(t => !track.Within(t.X, t.Y, world.Setback)))) throw new Exception("Trees did not make room for track");
                if (!Undergrowth.Sample(world with { Built = [track] }, w, null, land).SequenceEqual(plants.Where(p => !track.Within(p.X, p.Y, 3.6)))) throw new Exception("Reeds did not make room for track");
            }
        }
        Check(reeds > 500 && dead > 100 && living < before * 0.12, $"swamps have reeds and dead trees and few living ones, here {reeds}, {dead} and {living}");
        double shore = pairs.Where(p => p.Shore).Average(p => p.Swamp), away = pairs.Where(p => !p.Shore).Average(p => p.Swamp);
        Check(shore > away * 1.3, $"swamps are more common beside lakes, {shore:P0} against {away:P0}");
    }

    // Reeds, irises and lilies in lakes keep to their distance from the shore and leave most of the water free.
    private static void InWater()
    {
        var shape = new LandShape(Mountains.Flat, Lakes: Lakes.Many);
        var land = new Relief(Seed, shape);
        var world = Preview.World(Seed, false, [], shape);
        var counts = new Dictionary<Thing, int>();
        int near = 0, free = 0;
        RailPath? track = null;
        foreach (var (x, y) in Enumerable.Range(0, 144).Select(i => ((i % 12 - 6) * 256, (i / 12 - 6) * 256)))
        {
            var plants = Undergrowth.InWater(world, new(x, y, x + 256, y + 256), land).ToArray();
            foreach (var plant in plants)
            {
                counts[plant.Kind] = counts.GetValueOrDefault(plant.Kind) + 1;
                var belt = Planting.InWater.Single(b => b.Rule.Thing == plant.Kind);
                double inside = land.Water.Inside(plant.X, plant.Y);
                if (!land.At(plant.X, plant.Y).Water || inside < belt.From || inside > belt.To) throw new Exception("A water plant in the wrong place");
            }
            for (int k = 0; k < 64 * 64; k++)
            {
                double a = x + k % 64 * 4, b = y + k / 64 * 4;
                if (land.Water.Inside(a, b) is < 1 or > 17) continue;
                near++;
                if (WorldMaps.Reedbeds.At(Seed, a, b) < 0.42 || WorldMaps.Moisture.At(Seed, a, b) < 0.15) free++;
            }
            if (track != null || plants.Length < 100) continue;
            // The same plants in two halves, and room for track along the shore.
            var halves = new[] { new Window(x, y, x + 100, y + 256), new Window(x + 100, y, x + 256, y + 256) }.SelectMany(w => Undergrowth.InWater(world, w, land));
            if (!halves.ToHashSet().SetEquals(plants)) throw new Exception("Water plants depend on the window");
            track = RailCurve.Straight(x, (int)plants[50].Y, x + 256, (int)plants[50].Y)!;
            var left = Undergrowth.InWater(world with { Built = [track] }, new(x, y, x + 256, y + 256), land).ToArray();
            if (left.Length == plants.Length || !left.SequenceEqual(plants.Where(p => !track.Within(p.X, p.Y, 3.6)))) throw new Exception("Water plants did not make room for track");
        }
        Check(track != null && Planting.InWater.All(b => counts.GetValueOrDefault(b.Rule.Thing) > 100) && free > near * 0.4,
            $"reeds, irises and lilies stand in lakes and leave shores free, here {string.Join(' ', counts.Select(c => $"{c.Value} {c.Key}"))} and {(double)free / near:P0} free");
        Check(!Undergrowth.InWater(Preview.World(Seed, false, [], new(Mountains.Flat)), new(-2000, -2000, 2000, 2000)).Any(), "worlds without lakes have no water plants");
    }

    private static void Sand()
    {
        int plain = 0, dunes = 0, shore = 0, beach = 0, grass = 0, wide = 0, seen = 0;
        double widest = 0;
        Parallel.For(1, 21, n =>
        {
            uint seed = (uint)n;
            var land = new Relief(seed, new(Mountains.Medium, Lakes: Lakes.Medium));
            int[] own = new int[5];
            double far = 0;
            for (int i = 0; i < 40000; i++)
            {
                double x = (i % 200 - 100) * 59.7, y = (i / 200 - 100) * 59.3, sand = Planting.Sand(seed, land, x, y), inside = land.Water.Inside(x, y);
                double height = land.At(x, y).Height;
                if (sand is < 0 or > 1 || sand > 0 && (height > 2 || Planting.Swamp(seed, land, x, y) > 0 || WorldMaps.Moisture.At(seed, x, y) > 0.62)) throw new Exception("Sand in the wrong place");
                if (height > 0 || inside > 0) continue;
                own[0]++;
                bool dry = Planting.Dryness(seed, land, x, y) > 0.5;
                if (dry) own[1]++;
                if (inside > -6) { own[2]++; if (sand > 0.5) own[3]++; }
                // Without the help of a shore the sand ends where the dunes end.
                if (inside < -26 && sand > 0.5 != dry) throw new Exception("A beach far from water");
                if (sand > 0.5 && !dry) far = Math.Max(far, -inside);
            }
            lock (typeof(LakeTests)) { (plain, dunes, shore, beach) = (plain + own[0], dunes + own[1], shore + own[2], beach + own[3]); widest = Math.Max(widest, far); }
        });
        Check(dunes > plain * 0.06 && dunes < plain * 0.11 && beach > shore * 0.25 && beach < shore * 0.45 && widest is > 10 and <= 26,
            $"dunes cover {dunes / (double)plain:P1} of the plain and beaches {beach / (double)shore:P0} of the shores, up to {widest:0} m wide");

        // What stands on sand, and what the sheet of the picture says about it.
        for (uint seed = 1; seed <= 4; seed++)
        {
            var shape = new LandShape(Mountains.Medium, Lakes: Lakes.Medium);
            var land = new Relief(seed, shape);
            foreach (var (x, y) in Enumerable.Range(0, 900).Select(i => (X: (i % 30 - 15) * 512, Y: (i / 30 - 15) * 512)).Where(p => Planting.Sand(seed, land, p.X + 128, p.Y + 128) == 1).Take(4))
            {
                var w = new Window(x, y, x + 256, y + 256);
                var world = Preview.World(seed, false, [], shape);
                bool Deep(double a, double b) => Planting.Sand(seed, land, a, b) == 1;
                var ground = Surface.Around(seed, land, w);
                if (ForestGenerator.Sample(world, w, land).Any(t => Deep(t.X, t.Y) && t.Species != Thing.DeadTree)) throw new Exception("A living tree on sand");
                if (Undergrowth.Sample(world, w, ground, land).Any(p => Deep(p.X, p.Y) && p.Kind is not (Thing.Grass or Thing.Stone))) throw new Exception("A wrong plant on sand");
                for (int i = 0; i < 64 * 64; i++)
                {
                    double a = x + i % 64 * 4, b = y + i / 64 * 4;
                    if (!Deep(a, b) || !Deep(a - 24, b) || !Deep(a + 24, b) || !Deep(a, b - 24) || !Deep(a, b + 24)) continue;
                    seen++;
                    var kind = ground.At(a, b).Kind;
                    if (kind == Ground.Grass) grass++;
                    if (kind == Ground.Earth) wide++;
                }
            }
        }
        Check(seen > 1000 && grass > 0 && wide <= seen / 50, $"sand has no living trees and hardly any bare earth, {wide} of {seen} places");

        // Sand never stops anybody and any thread gives the same answer.
        var plains = Session.Create(["--mountains", "flat", "--lakes", "none", "--craters", "none"]).Railway;
        var free = new Relief(Seed, default);
        var spot = Enumerable.Range(0, 10000).Select(i => (X: (i % 100 - 50) * 80, Y: (i / 100 - 50) * 80)).First(p => Planting.Sand(Seed, free, p.X, p.Y) == 1);
        Check(plains.Preview(new(spot.X, spot.Y), new(spot.X + 100, spot.Y)).Error == null, "track is allowed on sand");
        var places = Enumerable.Range(0, 5000).Select(i => (X: i % 100 * 33.0, Y: i / 100 * 31.0)).ToArray();
        var lakes = new LandShape(Mountains.Medium, Lakes: Lakes.Medium);
        var one = places.Select(p => Planting.Sand(Seed, new(Seed, lakes), p.X, p.Y)).Take(50).ToArray();
        var shared = new Relief(Seed, lakes);
        Check(places.Reverse().AsParallel().AsOrdered().Select(p => Planting.Sand(Seed, shared, p.X, p.Y)).Reverse().Take(50).ToArray().SequenceEqual(one), "sand does not depend on the order of questions");
    }
}
