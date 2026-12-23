using System.Text.Json;
using Transport.World;

static void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine($"PASS {name}");
}

var world = new WorldDefinition(12345, 1, [new Forest(0, 0, 180, 58291, 80, 1)], []);
var bounds = new Window(-701, -507, 700, 609);
Tree[] Sample(WorldDefinition d) => ForestGenerator.Sample(d, bounds).ToArray();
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
var copy = JsonSerializer.Deserialize<WorldDefinition>(JsonSerializer.Serialize(built))!;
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
