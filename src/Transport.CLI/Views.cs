using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

internal static class Views
{
    internal static void Status(Session s) =>
        Console.WriteLine($"seed={s.Seed} tick={s.Tick} tracks={s.Railway.Tracks.Length} signals={s.Railway.Signals.Length} blocks={s.Railway.Map.BlockCount}");

    internal static void Rules(Session s)
    {
        var r = s.Railway.Rules;
        Console.WriteLine($"width_m={r.Width?.ToString() ?? "open"} height_m={r.Height?.ToString() ?? "open"} pine_forest={r.PineForest} ticks_per_second={GameTime.TicksPerSecond}");
        Console.WriteLine($"snap_m={r.Snap} min_track_m={r.MinTrack} min_radius_m={r.MinRadius} clearance_m={r.Clearance} junction_lead_m={r.JunctionLead}");
    }

    private static string Metres(long mm) => $"{mm / 1000m:F3}";
    private static string Point(RailPose p) => $"{p.X:F3},{p.Y:F3}";
    private static string Joint(TrackPoint? at) => at is { } j ? $"track{j.Track + 1}@{Metres(j.AtMm)}" : "none";

    internal static void Proposal(Railway railway, Proposal p) =>
        Console.WriteLine($"valid={p.Valid} length_m={Metres(p.Path?.LengthMm ?? 0)} joins_start={Joint(p.Start)} joins_end={Joint(p.End)} reason=\"{p.Error ?? "none"}\"");

    internal static void Tracks(Session s)
    {
        int id = 0;
        foreach (var (path, start, end) in s.Railway.Tracks)
            Console.WriteLine($"track={++id} start={Point(path.PointAt(0))} end={Point(path.PointAt(path.LengthMm))} length_m={Metres(path.LengthMm)} joins_start={Joint(start)} joins_end={Joint(end)}");
        if (id == 0) Console.WriteLine("tracks=0");
    }

    internal static void Signals(Session s)
    {
        foreach (var signal in s.Railway.Signals)
        {
            var pose = s.Railway.PoseAt(signal.At);
            // Heading of permitted travel, counterclockwise from the positive x axis.
            double degrees = Math.Round((pose.Angle + (signal.Way == SignalWay.Backward ? Math.PI : 0)) * 180 / Math.PI);
            string way = signal.Way == SignalWay.Both ? "both" : $"one-way heading_deg={((degrees % 360) + 360) % 360:F0}";
            Console.WriteLine($"signal at={Point(pose)} track={signal.At.Track + 1} way={way}");
        }
        if (s.Railway.Signals.IsEmpty) Console.WriteLine("signals=0");
    }

    internal static void Blocks(Session s)
    {
        foreach (var block in s.Railway.Map.Pieces.GroupBy(p => p.Block).OrderBy(g => g.Key))
            Console.WriteLine($"block={block.Key + 1} length_m={Metres(block.Sum(p => p.LengthMm))} parts={string.Join(' ', block.Select(p => $"track{p.Track + 1}:{Metres(p.FromMm)}-{Metres(p.ToMm)}"))}");
        if (s.Railway.Map.BlockCount == 0) Console.WriteLine("blocks=0");
    }

    internal static void Route((RailRoute? Route, string? Error) found)
    {
        if (found.Route is not { } route) throw new InvalidDataException(found.Error);
        Console.WriteLine($"length_m={Metres(route.LengthMm)} legs={route.Legs.Length}");
        foreach (var leg in route.Legs)
            Console.WriteLine($"leg track={leg.Track + 1} from_m={Metres(leg.FromMm)} to_m={Metres(leg.ToMm)} block={leg.Block + 1}");
    }

    internal static void Map(Session s, int x, int y, int width)
    {
        if (width <= 0) throw new InvalidDataException("View width must be positive.");
        const int rows = 40, cols = 96;
        var grid = new char[rows, cols];
        void Put(double px, double py, char mark)
        {
            int col = (int)Math.Floor(cols * (0.5 + (px - x) / width));
            int row = (int)Math.Floor(rows / 2d + (py - y) * cols / (width * 2d));
            if (row >= 0 && row < rows && col >= 0 && col < cols) grid[row, col] = mark;
        }
        void Draw(RailPath path, char mark)
        {
            long step = Math.Max(1, width * 1000L / (cols * 2));
            foreach (long d in Preview.Samples(path, step, x, y, width / 2d))
            {
                var p = path.PointAt(d);
                Put(p.X, p.Y, mark);
            }
        }
        // Detail is a view choice. Never enumerate the entire world to draw a terminal map.
        if (width <= 4000)
        {
            int Clip(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);
            long half = width / 2L + 1;
            var window = new Window(Clip(x - half), Clip(y - half), Clip(x + half), Clip(y + half));
            var scene = Preview.World(s.Seed, s.Railway.Rules.PineForest, [.. s.Railway.Tracks.Select(t => t.Path)]);
            foreach (var tree in ForestGenerator.Sample(scene, window))
                Put(tree.X, tree.Y, '^');
        }
        foreach (var track in s.Railway.Tracks) Draw(track.Path, '=');
        foreach (var signal in s.Railway.Signals)
        {
            var p = s.Railway.PoseAt(signal.At);
            Put(p.X, p.Y, signal.Way == SignalWay.Both ? '!' : '1');
        }
        Console.WriteLine($"tick={s.Tick}  ^ forest  = rail  ! signal  1 one-way signal");
        for (int row = rows - 1; row >= 0; row--)
        {
            for (int col = 0; col < cols; col++) Console.Write(grid[row, col] == 0 ? ' ' : grid[row, col]);
            Console.WriteLine();
        }
    }
}
