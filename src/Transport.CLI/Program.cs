using Transport.Presentation;
using Transport.Simulation;

if (args is ["--train" or "--built-train" or "--branch" or "--through", ..])
{
    if (args.Length != 2 || !long.TryParse(args[1], out long tick) || tick < 0)
    {
        Console.Error.WriteLine("Usage: --train | --built-train | --branch | --through <nonnegative milliseconds>");
        Environment.ExitCode = 2;
        return;
    }
    var service = FreightShuttle.PineCrossing;
    if (args[0] == "--built-train")
    {
        var builder = new TrackBuilder();
        if (!builder.Place(new(-50, 55), new(-10, 55)) ||
            !builder.Place(new(-10, 55), new(30, 75)) || !builder.Dispatch())
            throw new InvalidOperationException("Failed to build demo route.");
        service = builder.Active!;
    }
    if (args[0] is "--branch" or "--through")
    {
        var builder = new TrackBuilder();
        if (!builder.Place(new(-65, 60), new(65, 60)) ||
            !builder.Place(new(0, 60), new(40, 80), true) ||
            (args[0] == "--through" && !builder.CycleRoute()) || !builder.Dispatch())
            throw new InvalidOperationException("Failed to build turnout demo.");
        service = builder.Active!;
        var point = service.Line.PointAt(service.At(tick).CentreMm);
        Console.WriteLine(FormattableString.Invariant($"route={args[0][2..]} x_m={point.X:F3} y_m={point.Y:F3}"));
    }
    var pose = service.At(tick);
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
    if (view.Alignment is { } path)
        for (long mm = 0; mm <= path.LengthMm; mm += 500)
        {
            var p = path.PointAt(mm);
            pixels[(int)((p.Y - bounds.Bottom) / 12), (int)((p.X - bounds.Left) / 6)] = '=';
        }
    Console.WriteLine($"Seed {seed} | {(show ? 1 : 0)} rail corridors | {count} trees");
    for (int row = 19; row >= 0; row--)
    {
        for (int col = 0; col < 48; col++)
            Console.Write(pixels[row, col] == 0 ? ' ' : pixels[row, col]);
        Console.WriteLine();
    }
}
