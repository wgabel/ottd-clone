using Transport.Presentation;

System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
// Resolve help for launch options before interpreting a file path.
if (args is [_, "--help" or "-h"] && args[0].StartsWith("--"))
    args = ["help", args[0]];
if (args.Length != 0 && !(args.Length == 1 && uint.TryParse(args[0], out _)))
{
    Environment.ExitCode = CommandLine.Run(args);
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
        pixels[Row(tree.Y), Column(tree.X)] = tree.Species switch { Thing.Conifer => '^', Thing.Leafy => 'o', _ => '!' };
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
