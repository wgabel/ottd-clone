using Transport.World;

uint seed = args.Length == 0 ? 12345 : uint.Parse(args[0]);
var forest = new Forest(0, 0, 105, 58291, 80, 0);
var world = new WorldDefinition(seed, 1, [forest], []);
var rail = new Corridor(-144, 0, 144, 0, 8, Structure.Surface);
var bounds = new Window(-144, -120, 144, 120);

foreach (var view in new[] { world, world with { Tracks = [rail] }, world })
{
    var pixels = new char[20, 48];
    int count = 0;
    foreach (var tree in ForestGenerator.Sample(view, bounds))
    {
        pixels[(tree.Y + 120) / 12, (tree.X + 144) / 6] = tree.Species == 0 ? '^' : 'o';
        count++;
    }
    Console.WriteLine($"Seed {seed} | {view.Tracks.Length} rail corridors | {count} trees");
    for (int row = 19; row >= 0; row--)
    {
        for (int col = 0; col < 48; col++)
            Console.Write(view.Tracks.Length > 0 && row == 10 ? '=' :
                pixels[row, col] == 0 ? ' ' : pixels[row, col]);
        Console.WriteLine();
    }
}
