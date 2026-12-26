using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

// Craters in the workshop, and in games with mountains and lakes.
internal static class CraterTests
{
    private const uint Seed = 12345;
    // A battlefield of this seed.
    private const int X = 9216, Y = 8704, Side = 160;
    private static readonly LandShape Plain = new(Mountains.Flat);
    private static readonly CraterRecipe Usual = CraterRecipe.Usual;

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new Exception(what);
        Console.WriteLine($"PASS {what}");
    }

    private static double[] Heights(CraterRecipe recipe, bool backwards = false)
    {
        var land = new Relief(Seed, Plain, recipe);
        var all = new double[Side * Side];
        for (int n = 0; n < all.Length; n++)
        {
            int k = backwards ? all.Length - 1 - n : n;
            all[k] = land.Corner(X / 8 + k % Side - Side / 2, Y / 8 + k / Side - Side / 2).Height;
            if (all[k] < land.Lowest || all[k] > land.Highest) throw new Exception($"{all[k]} m is outside {land.Lowest} to {land.Highest} m with {recipe}");
        }
        return all;
    }

    public static void Run()
    {
        var usual = Heights(Usual);
        Check(usual.Min() < -12 && usual.Max() > 3, $"craters lie between {usual.Min():F1} and {usual.Max():F1} m");
        Check(usual.SequenceEqual(Heights(Usual with { }, true)), "craters do not depend on the order of questions");
        Check(new Relief(Seed, Plain) is { IsFlat: true, Lowest: 0 } && new Relief(Seed, new(Mountains.Tall)).Lowest == 0, "land without craters stays as it was");
        Check(Heights(Usual with { Impacts = false }).All(h => h == 0) && Heights(Usual with { Amount = 0 }).All(h => h == 0), "no impacts leave the plain flat");

        CraterRecipe[] without =
        [
            Usual with { Battlefields = false }, Usual with { Floors = false }, Usual with { Rims = false }, Usual with { Thrown = false }, Usual with { Uneven = false }, Usual with { Ages = false }
        ];
        foreach (var recipe in without) if (Heights(recipe).SequenceEqual(usual)) throw new Exception($"Nothing changes with {recipe}");
        // The ends of the sliders.
        CraterRecipe[] ends =
        [
            Usual with { Amount = 0.5, Clustering = 8, Depth = 0.35, RimHeight = 0.1, Spread = 3, Unevenness = 1, Age = 0 }, Usual with { Amount = 0.5, Smallest = 100, Largest = 100, Unevenness = 1 },
            Usual with { Amount = 0.5, Smallest = 40, Largest = 400, FloorSize = 0.8, Spread = 1.4, Battlefields = false }, Usual with { Amount = 0.5, Largest = 100, Depth = 0.05, Age = 1, FloorSize = 0 }
        ];
        foreach (var recipe in ends) Heights(recipe);
        Check(true, "every step can be left out and no slider breaks a limit");

        Clustering();
        Meshes();
        Scorched();
        Games();
    }

    // Battlefields move craters and hardly change how many there are.
    private static void Clustering()
    {
        double Share(CraterRecipe recipe)
        {
            var land = new Relief(Seed, Plain, recipe);
            return Enumerable.Range(0, 200 * 200).AsParallel().Count(k => land.Alone(k % 200 * 25 - 2500, k / 200 * 25 - 2500) < -1) / 40000d;
        }
        double even = Share(Usual with { Battlefields = false }), clustered = Share(Usual);
        Check(even is > 0.03 and < 0.2 && clustered > even * 0.6 && clustered < even * 1.6, $"craters cover {clustered:P1} of the plain, and {even:P1} when they are spread evenly");
    }

    private static void Meshes()
    {
        var land = new Relief(Seed, Plain, Usual);
        var ground = new Earthworks(land, [], GullyRecipe.Game with { Gullies = false });
        int below = 0;
        foreach (int rock in new[] { 2, 4 })
        {
            LandMesh left = new(ground, new(X - 256, Y, X, Y + 256), rock), right = new(ground, new(X, Y, X + 256, Y + 256), rock);
            var border = right.Corners.Where(c => c.X == X).ToDictionary(c => c.Y, c => c.Height);
            // One side can be divided more finely. Its extra corners must lie on the straight edge of the other.
            double Other(double y)
            {
                if (border.TryGetValue(y, out double h)) return h;
                double low = Math.Floor(y / 8) * 8;
                return border.GetValueOrDefault(low) + (border.GetValueOrDefault(low + 8) - border.GetValueOrDefault(low)) * (y - low) / 8;
            }
            foreach (var c in left.Corners.Where(c => c.X == X))
                if (Math.Abs(Other(c.Y) - c.Height) > 0.0001) throw new Exception($"Gap at {c.Y}: {c.Height} and {Other(c.Y)} m");
            // Wherever the land is not level with the plain, a triangle covers it. Otherwise the plain would show through.
            var covered = new HashSet<(int, int)>();
            for (int i = 0; i < right.Triangles.Count; i += 3)
            {
                var (a, b, c) = (right.Corners[right.Triangles[i]], right.Corners[right.Triangles[i + 1]], right.Corners[right.Triangles[i + 2]]);
                covered.Add(((int)Math.Floor((a.X + b.X + c.X) / 24), (int)Math.Floor((a.Y + b.Y + c.Y) / 24)));
            }
            for (int y = Y + 4; y < Y + 256; y += 8)
                for (int x = X + 4; x < X + 256; x += 8)
                {
                    if (land.At(x, y).Height == 0) continue;
                    below++;
                    if (!covered.Contains(((int)Math.Floor(x / 8.0), (int)Math.Floor(y / 8.0)))) throw new Exception($"A hole in the land at {x}, {y}");
                }
        }
        Check(below > 100, "hollows are drawn without holes and gaps");

        // A line of sight passes the plain and ends on the land in a crater.
        var (dx, dy, deepest) = Enumerable.Range(0, Side * Side).Select(k => (X: X + (k % Side - Side / 2) * 8, Y: Y + (k / Side - Side / 2) * 8)).Select(p => (p.X, p.Y, land.At(p.X, p.Y).Height)).MinBy(p => p.Height);
        var (hx, hy) = ground.Hit(dx, dy, land.Highest, 0, 0);
        double high = land.Highest, run = 0.5;
        var (sx, sy) = ground.Hit(dx - (high - deepest) * run, dy, high, run, 0);
        double met = high - (sx - dx + (high - deepest) * run) / run;
        Check((hx, hy) == (dx, dy) && met < -1 && Math.Abs(met - land.At(sx, sy).Height) < 0.05, "lines of sight reach the bottom of a crater");
    }

    private static void Scorched()
    {
        var window = new Window(X - 512, Y - 512, X + 512, Y + 512);
        int Burnt(CraterRecipe recipe, out int all)
        {
            var land = new Relief(Seed, Plain, recipe);
            var bare = new Relief(Seed, Plain, Usual with { Age = 0.2, Scorch = 1 });
            var trees = ForestGenerator.Sample(Preview.World(Seed, false, [], Plain, []), window, land).ToArray();
            all = trees.Length;
            return trees.Count(t => bare.Scorch(t.X, t.Y) > 0.9);
        }
        int fresh = Burnt(Usual with { Age = 0.2, Scorch = 1 }, out int some), grown = Burnt(Usual with { Age = 0.2, Burnt = false }, out int more);
        Check(grown > 100 && fresh < grown / 4 && some < more, $"scorched earth has {fresh} trees where {grown} would grow");
        // Steep walls are rock, but only here and there.
        var usual = new Relief(Seed, Plain, Usual);
        var inside = Enumerable.Range(0, 200 * 200).Select(k => usual.At(X + k % 200 * 8 - 800, Y + k / 200 * 8 - 800)).Where(p => p.Height < -1).ToArray();
        double rock = inside.Count(p => p.Rock) / (double)inside.Length;
        Check(rock is > 0.005 and < 0.06, $"{rock:P1} of the land in craters is rock");

        // Small craters are only paint. No tree stands in one.
        var dented = Enumerable.Range(0, 512 * 512).Count(k => usual.Dent(X - 512 + k % 512 * 2, Y - 512 + k / 512 * 2) > 0) / (512.0 * 512);
        bool same = Heights(Usual with { Dents = false, Overgrown = false }).SequenceEqual(Heights(Usual));
        var scenery = Preview.World(Seed, false, [], Plain, []);
        Check(same && dented is > 0.03 and < 0.4 && ForestGenerator.Sample(scenery, window, usual).All(t => usual.Dent(t.X, t.Y) == 0 || usual.Scorch(t.X, t.Y) > 0.1), $"small craters cover {dented:P0} of a battlefield and hold no trees outside burnt land");
        int Plants(CraterRecipe recipe) { var land = new Relief(Seed, Plain, recipe); return Undergrowth.Sample(scenery, window, null, land).Count(p => usual.Cover(p.X, p.Y).Grown > 0.5); }
        int lush = Plants(Usual), poor = Plants(Usual with { Overgrown = false });
        Check(poor > 100 && lush > poor * 1.1, $"overgrown craters have {lush} plants instead of {poor}");

        var old = new Relief(Seed, Plain, Usual with { Age = 1, Scorch = 1 });
        Check(Enumerable.Range(0, 10000).All(k => old.Scorch(X + k % 100 * 8, Y + k / 100 * 8) == 0), "very old craters are overgrown");
    }

    private static void Games()
    {
        // A narrow grid finds every place where craters could meet mountains and lakes.
        var shape = new LandShape(Mountains.Medium, Lakes: Lakes.Many);
        var places = Enumerable.Range(0, 160000).Select(i => (X: (i % 400 - 200) * 37.0, Y: (i / 400 - 200) * 37.0)).ToArray();
        var before = new Relief(Seed, shape);
        Relief With(CraterAmount amount) => new(Seed, shape with { Craters = amount });
        var land = With(CraterAmount.Medium);
        Check(places.AsParallel().All(p => before.At(p.X, p.Y) is var old && (old.Height == 0 && !old.Water || land.At(p.X, p.Y) is var now && (now.Height, now.Rock, now.Water) == (old.Height, old.Rock, old.Water))), "craters never change mountains and lakes");
        var mine = new Relief(Seed, Plain, Usual);
        var plain = new Relief(Seed, new(Mountains.Flat, Craters: CraterAmount.Medium));
        Check(places.AsParallel().All(p => mine.At(p.X, p.Y) == plain.At(p.X, p.Y)), "games have exactly the craters of the workshop");
        var again = With(CraterAmount.Medium);
        Check(places.Reverse().AsParallel().All(p => again.At(p.X, p.Y) == land.At(p.X, p.Y)), "craters of games do not depend on the order of questions");
        int Hollow(Relief r) => places.AsParallel().Count(p => r.At(p.X, p.Y).Height < -1);
        int few = Hollow(With(CraterAmount.Few)), medium = Hollow(land), many = Hollow(With(CraterAmount.Many));
        Check(Hollow(before) == 0 && 0 < few && few < medium && medium < many, $"few, medium and many craters, {few}, {medium} and {many} places");

        // Level ground beside a hollow is drawn too, or things under it would show.
        for (int n = 0; n < 40; n++)
        {
            var w = new Window(n % 8 * 256 - 1024, n / 8 * 256, n % 8 * 256 - 768, n / 8 * 256 + 256);
            var mesh = new LandMesh(new Earthworks(land, []), w, 4);
            double area = 0;
            foreach (var list in new[] { mesh.Triangles, mesh.Level })
                for (int i = 0; i < list.Count; i += 3)
                {
                    var (a, b, c) = (mesh.Corners[list[i]], mesh.Corners[list[i + 1]], mesh.Corners[list[i + 2]]);
                    area += ((b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y)) / 2;
                }
            if (Math.Abs(area - 256 * 256) > 0.01) throw new Exception($"The land covers {area} square metres of a tile");
        }
        Check(true, "land and level ground cover every tile exactly once");

        var game = Session.Create([]);
        Check(game.Railway.Rules.Craters == CraterAmount.Medium && Session.Create(["--pine-crossing"]).Railway.Rules.Craters == CraterAmount.Medium, "all new worlds have medium craters");
        // Track crosses a shallow place within the limits of digging, and is refused when it would hang too high.
        var random = new Random(5);
        int across = 0, high = 0;
        for (int n = 0; n < 4000; n++)
        {
            var (x, y) = (random.Next(-3000, 3000), random.Next(-3000, 3000));
            var plan = game.Railway.Preview(new(x, y), new(x + 200, y));
            double low = Enumerable.Range(0, 26).Min(k => game.Railway.Land.At(x + k * 8, y).Height);
            if (plan.Valid && low < -3) { across++; if (across == 1) game.Apply(["track", "build", $"{x}", $"{y}", $"{x + 200}", $"{y}"]); }
            if (low < -12 && plan.Error?.Contains("above the land") == true) high++;
        }
        Check(across > 0 && high > 0, $"track crosses shallow craters {across} times and deep ones refuse it {high} times");
        game.Run(77);
        var reloaded = Session.FromJson(game.ToJson());
        Check(reloaded.ToJson() == game.ToJson() && reloaded.Railway.Tracks.Length == 1 && reloaded.Railway.Land.At(100, 700) == game.Railway.Land.At(100, 700), "craters survive a save");

        Parallel.For(0, 40, seed =>
        {
            var full = Session.Create(["--game", "--seed", $"{seed}", "--craters", "many"]).Railway;
            var actors = full.Industry.Actors;
            bool ok = actors.All(a => Enumerable.Range(0, 81).All(i => full.Land.At(a.X + (i % 9 - 4) * 10, a.Y + (i / 9 - 4) * 10) is { Rock: false, Height: > -5 and < 5 }));
            for (int i = 1; i < 5; i++)
                for (double t = 0; t <= 1; t += 0.02)
                    ok &= full.Land.At(actors[i - 1].X + (actors[i].X - actors[i - 1].X) * t, actors[i - 1].Y + (actors[i].Y - actors[i - 1].Y) * t).Height > -8;
            if (!ok) throw new Exception($"A place stands in a crater: seed {seed}");
        });
        Console.WriteLine("PASS places stand on level ground and no deep crater cuts the first trade in 40 worlds");
    }
}
