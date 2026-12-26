using Transport.Presentation;
using Transport.World;

// The maps of the world and the rules that read them.
static class LandTests
{
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine($"PASS {name}");
    }

    public static void Run()
    {
        var places = Enumerable.Range(0, 20000).Select(i => (X: (i % 200 - 100) * 4997.5, Y: (i / 200 - 50) * 5003.25)).ToArray();
        foreach (var map in WorldMaps.All)
        {
            var values = places.Select(p => map.At(5, p.X, p.Y)).ToArray();
            bool even = Enumerable.Range(1, 9).All(i => Math.Abs(values.Count(v => v < i / 10d) / (double)values.Length - i / 10d) < 0.04);
            if (!even || values.Any(v => v is < 0 or > 1)) throw new Exception($"{map.Name} is not a share of the land");
        }
        Console.WriteLine("PASS every map gives a share of the land");
        Check(WorldMaps.All.Select(m => m.Name).Distinct().Count() == WorldMaps.All.Count &&
            WorldMaps.All.All(m => m.Main is null || m.Main.Main is null && m.Size < m.Main.Size && WorldMaps.All.Contains(m.Main)), "maps have two levels");
        Check(WorldMaps.All.Select(m => m.Region).OfType<WorldMap>().All(r => r is { Main: null, Region: null } && WorldMaps.All.Contains(r) &&
            WorldMaps.All.All(m => m.Region != r || m.Size < r.Size)), "regions are larger than their maps and lean on nothing");
        // Regions make parts of the world differ. Compare squares of 2 km, over many worlds because each has few regions.
        double[] forest = [.. Enumerable.Range(1, 40).SelectMany(s => Enumerable.Range(0, 25).Select(k => Enumerable.Range(0, 400).Average(i =>
            Planting.Forest((uint)s, (k % 5 - 2) * 2000 + i % 20 * 100, (k / 5 - 2) * 2000 + i / 20 * 100))))];
        Check(forest.Count(f => f < 0.03) > 100 && forest.Count(f => f > 0.45) > 50 && forest.Average() is > 0.14 and < 0.24, $"open plains, great forests and {forest.Average():P0} forest on average");

        // Reference values catch a change of the formula, which would reshape every world.
        double[] known = [WorldMaps.Moisture.At(12345, 0, 0), WorldMaps.Ruin.At(12345, -5000, 7000), WorldMaps.Meadow.At(7, int.MinValue, int.MaxValue)];
        Check(known.Zip(new[] { 0.22360205215294662, 0.8494711166936563, 0.7367237996696433 }).All(p => Math.Abs(p.First - p.Second) < 1e-12), $"reference values of maps {string.Join(' ', known.Select(v => v.ToString("R")))}");
        // Random numbers follow the name alone, so a new map cannot change an old one.
        Check(new WorldMap("moisture", 1500, null, WorldMaps.WetLand, 0.9).At(12345, 40, 70) == WorldMaps.Moisture.At(12345, 40, 70) &&
            new WorldMap("height", 1500, null, WorldMaps.WetLand, 0.9).At(12345, 40, 70) != WorldMaps.Moisture.At(12345, 40, 70), "maps are independent of each other");
        double jump = Enumerable.Range(0, 20000).Max(i => Math.Abs(WorldMaps.Moisture.At(3, i, 11) - WorldMaps.Moisture.At(3, i + 1, 11)));
        Check(jump < 0.02, "maps are smooth");

        // Wet and dry places of several worlds follow the rules.
        var trees = new List<(Tree Tree, uint Seed)>();
        var things = new List<(GroundObject Thing, uint Seed)>();
        for (uint seed = 1; seed <= 12; seed++)
        {
            var world = Preview.World(seed, false, []);
            for (int i = 0; i < 6; i++)
            {
                var w = new Window(i * 3000, -i * 2000, i * 3000 + 256, 256 - i * 2000);
                trees.AddRange(ForestGenerator.Sample(world, w).Select(t => (t, seed)));
                things.AddRange(GroundObjects.Sample(world, w).Select(t => (t, seed)));
                var ground = Surface.Around(seed, w);
                if (Undergrowth.Sample(world, w).Any(p => p.Kind != Thing.Stone && ground.At(p.X, p.Y).Kind != Ground.Grass)) throw new Exception("Plant on bare ground");
                if (GroundObjects.Sample(world, w).Any(o => ground.At(o.X, o.Y).Kind is var k && (o.Kind == GroundKind.Flowers ? k != Ground.Grass : o.Kind == GroundKind.Rubble && k != Ground.Concrete)))
                    throw new Exception("Object on the wrong ground");
                if (GroundObjects.Sample(world, w).Count() > 256 * 256 / 50) throw new Exception("Too many objects");
            }
        }
        Console.WriteLine("PASS plants and objects stand on the right ground and stay few");
        double Wet((Tree Tree, uint Seed) t) => WorldMaps.Moisture.At(t.Seed, t.Tree.X, t.Tree.Y);
        double Type((Tree Tree, uint Seed) t) => WorldMaps.TreeType.At(t.Seed, t.Tree.X, t.Tree.Y);
        var conifers = trees.Where(t => t.Tree.Species == Thing.Conifer).ToArray();
        var leafy = trees.Where(t => t.Tree.Species == Thing.Leafy).ToArray();
        Check(conifers.Length > 500 && leafy.Length > 500 && conifers.All(t => Wet(t) >= 0.62 && Type(t) >= 0.38) && leafy.All(t => Wet(t) >= 0.3) &&
            conifers.Any(t => Type(t) < 0.55) && leafy.Any(t => Type(t) > 0.45 && Wet(t) > 0.62), "forests follow moisture and mix at their borders");

        // Pieces of ground share one grid, so neighbors agree.
        Surface left = Surface.Around(9, new(0, 0, 256, 256)), right = Surface.Around(9, new(200, 100, 456, 356));
        Check(Enumerable.Range(0, 2000).All(i => { double x = 201 + i % 50, y = 101 + i / 50 * 3.7; return left.At(x, y) == right.At(x, y) && left.Bloom(x, y) == right.Bloom(x, y); }),
            "ground does not depend on tiles");
        Check(Enumerable.Range(0, 400).Any(i => Surface.Around(1, new(0, 0, 200, 200)).At(i % 20 * 10, i / 20 * 10) != Surface.Around(2, new(0, 0, 200, 200)).At(i % 20 * 10, i / 20 * 10)),
            "every world has its own patches");

        var line = PineCrossing.Line;
        var open = Preview.World(12345, false, []);
        var before = GroundObjects.Sample(open, Preview.Bounds).ToArray();
        Check(GroundObjects.Sample(open with { Built = [line] }, Preview.Bounds).SequenceEqual(before.Where(o => !line.Within(o.X, o.Y, 4.2))), "objects keep off the track and come back");
    }
}
