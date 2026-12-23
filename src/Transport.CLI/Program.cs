using Transport.Presentation;
using Transport.Simulation;

System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
// Resolve help for launch options before interpreting a file path or a snapshot tick.
if (args is [_, "--help" or "-h"] && args[0].StartsWith("--"))
    args = ["help", args[0]];
if (args.Length != 0 && args[0] is not ("--train" or "--built-train" or "--branch" or "--through" or "--loop" or "--signals")
    && !(args.Length == 1 && uint.TryParse(args[0], out _)))
{
    Environment.ExitCode = CommandLine.Run(args);
    return;
}

if (args is ["--loop" or "--signals", ..])
{
    if (args.Length != 2 || !long.TryParse(args[1], out long tick) || tick < 0)
    {
        Console.Error.WriteLine("Usage: --loop | --signals <nonnegative milliseconds>");
        Environment.ExitCode = 2;
        return;
    }
    var plan = new TrackBuilder(RailScenario.Legacy);
    if (!plan.Place(new(-180, 200), new(180, 200)) || !plan.PlaceLoop(new(0, 202)) || !plan.DispatchPair(0, args[0] == "--signals" ? 8000 : 0))
        throw new InvalidOperationException("Failed to build passing loop.");
    foreach (var (name, train) in new[] { ("loop", plan.Active!), ("straight", plan.Opposing!) })
    {
        var pose = train.At(tick);
        var point = train.Line.PointAt(pose.CentreMm);
        Console.WriteLine(FormattableString.Invariant($"route={name} tick_ms={tick} x_m={point.X:F3} y_m={point.Y:F3} speed_mm_s={pose.SpeedMmPerSecond} waiting={pose.WaitingForSignal} clear={pose.ClearedExit?.ToString() ?? "none"} next_ms={pose.UntilChangeMs}"));
    }
    return;
}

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
        var builder = new TrackBuilder(RailScenario.Legacy);
        if (!builder.Place(new(-50, 55), new(-10, 55)) ||
            !builder.Place(new(-10, 55), new(30, 75)) || !builder.Dispatch())
            throw new InvalidOperationException("Failed to build demo route.");
        service = builder.Active!;
    }
    if (args[0] is "--branch" or "--through")
    {
        var builder = new TrackBuilder(RailScenario.Legacy);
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

const int rows = 20, columns = 48;
int Row(double y) => (int)((y - bounds.Bottom) * rows / (bounds.Top - bounds.Bottom));
int Column(double x) => (int)((x - bounds.Left) * columns / (bounds.Right - bounds.Left));

foreach (bool show in new[] { false, true, false })
{
    var view = Preview.Scene(seed, show);
    var pixels = new char[rows, columns];
    int count = 0;
    foreach (var tree in ForestGenerator.Sample(view, bounds))
    {
        pixels[Row(tree.Y), Column(tree.X)] = tree.Species == 0 ? '^' : 'o';
        count++;
    }
    if (view.Alignment is { } path)
        for (long mm = 0; mm <= path.LengthMm; mm += 500)
        {
            var p = path.PointAt(mm);
            pixels[Row(p.Y), Column(p.X)] = '=';
        }
    Console.WriteLine($"Seed {seed} | {(show ? 1 : 0)} rail corridors | {count} trees");
    for (int row = rows - 1; row >= 0; row--)
    {
        for (int col = 0; col < columns; col++)
            Console.Write(pixels[row, col] == 0 ? ' ' : pixels[row, col]);
        Console.WriteLine();
    }
}
