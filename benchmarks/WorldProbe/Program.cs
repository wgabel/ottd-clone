using System.Collections.Immutable;
using Transport.Presentation;
using System.Diagnostics;
using System.Globalization;
using Transport.World;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Console.WriteLine($"{Environment.OSVersion}, .NET {Environment.Version}, {Environment.ProcessorCount} logical processors");
var baseline = new ScenerySnapshot(12345, ForestGenerator.Version, [new Forest(0, 0, 450, 58291, 80, Thing.Conifer)], []);
var original = ForestGenerator.Sample(baseline, new Window(-256, -256, 256, 256)).ToImmutableArray();
var reference = original.ToHashSet();
if (original.Length == 0 || reference.Count != original.Length)
    throw new Exception("Invalid reference sample");

Console.WriteLine("tracks,window_m,windows,trees,median_us,p95_us,bytes_per_pass,mode");
foreach (int count in new[] { 0, 1000, 10000, 100000 })
{
    var tracks = Enumerable.Range(0, count)
        .Select(i => new Corridor(5000 + i, 0, 5100 + i, 100, 5, Structure.Surface)).ToImmutableArray();
    var world = baseline with { Tracks = tracks };
    foreach (int side in new[] { 512, 256, 128, 64 })
    foreach (bool batch in new[] { false, true })
    {
        // Experimental broad phase for the whole viewport. Rebuilt inside every timed pass.
        ScenerySnapshot View() => !batch ? world : world with
        {
            Tracks = tracks.Where(c =>
                (long)Math.Min(c.X1, c.X2) - c.HalfWidth < 256 &&
                (long)Math.Max(c.X1, c.X2) + c.HalfWidth >= -256 &&
                (long)Math.Min(c.Y1, c.Y2) - c.HalfWidth < 256 &&
                (long)Math.Max(c.Y1, c.Y2) + c.HalfWidth >= -256).ToImmutableArray()
        };
        var windows = new List<Window>();
        for (int x = -256; x < 256; x += side)
        for (int y = -256; y < 256; y += side)
            windows.Add(new Window(x, y, x + side, y + side));

        var view = View();
        var actual = windows.SelectMany(w => ForestGenerator.Sample(view, w)).ToImmutableArray();
        if (actual.Length != original.Length || !reference.SetEquals(actual))
            throw new Exception($"Tree mismatch for {side} m, {count} tracks");

        int Pass()
        {
            int trees = 0;
            var input = View();
            foreach (var window in windows)
                foreach (var tree in ForestGenerator.Sample(input, window)) trees++;
            return trees;
        }

        for (int i = 0; i < 10; i++) Pass();
        double[] us = new double[41];
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < us.Length; i++)
        {
            long t = Stopwatch.GetTimestamp();
            int trees = Pass();
            us[i] = Stopwatch.GetElapsedTime(t).TotalMicroseconds;
            if (trees != original.Length) throw new Exception("Sample changed during timing");
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Array.Sort(us);
        Console.WriteLine($"{count},{side},{windows.Count},{original.Length},{us[20]:F1},{us[38]:F1},{bytes / us.Length},{(batch ? "batch" : "direct")}");
    }
}
