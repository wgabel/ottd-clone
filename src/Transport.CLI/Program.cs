using Transport.Presentation;
using Transport.Simulation;

if (args is ["--train", ..])
{
    if (args.Length != 2 || !long.TryParse(args[1], out long tick) || tick < 0)
    {
        Console.Error.WriteLine("Usage: --train <nonnegative milliseconds>");
        Environment.ExitCode = 2;
        return;
    }
    var pose = FreightShuttle.PineCrossing.At(tick);
    Console.WriteLine($"tick_ms={tick} centre_mm={pose.CentreMm} speed_mm_s={pose.SpeedMmPerSecond} " +
        $"terminal={pose.Terminal} stopped={pose.Stopped} next_ms={pose.UntilChangeMs}");
    return;
}

uint seed = args.Length == 0 ? 12345 : uint.Parse(args[0]);
var bounds = Preview.Bounds;

foreach (bool show in new[] { false, true, false })
{
    var view = Preview.Scene(seed, show);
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
