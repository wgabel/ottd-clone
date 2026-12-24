using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

internal static class Views
{
    internal static void Status(Session s) =>
        Console.WriteLine($"seed={s.Seed} tick={s.Tick} tracks={s.Tracks.Paths.Length} routes={s.Tracks.RouteCount} selected={s.Tracks.RouteNumber} length_mm={s.Tracks.LatestLengthMm}");

    internal static void Rules(Session s)
    {
        var r = s.Tracks.Rules;
        Console.WriteLine($"width_m={r.Width?.ToString() ?? "open"} height_m={r.Height?.ToString() ?? "open"} pine_forest={r.PineForest} cars={r.Cars} speed_mps={r.SpeedMps} dwell_ticks={r.DwellTicks} ticks_per_second={GameTime.TicksPerSecond}");
        Console.WriteLine($"snap_m={r.Snap} min_track_m={r.MinTrack} min_radius_m={r.MinRadius} clearance_m={r.Clearance} junction_lead_m={r.JunctionLead} refuge_mm={r.RefugeMm} min_loop_mm={s.Tracks.MinimumLoopMm} min_route_mm={r.MinimumRouteMm}");
    }

    internal static void Proposal(Proposal p) =>
        Console.WriteLine($"valid={p.Valid} snapped={p.Snapped} start={p.Start.X:F3},{p.Start.Y:F3} length_mm={p.Path?.LengthMm ?? 0} reason={p.Error ?? "none"}");

    internal static void Tracks(Session s)
    {
        static string End(TrackLink? link) => link is not { } l ? "none" : $"{(l.IsSwitch ? "switch" : "end")}-on-{l.Track}";
        foreach (var (id, path, start, end) in s.Tracks.Segments)
        {
            var a = path.PointAt(0);
            var b = path.PointAt(path.LengthMm);
            Console.WriteLine($"track={id} start={a.X:F3},{a.Y:F3} end={b.X:F3},{b.Y:F3} length_mm={path.LengthMm} spans={path.Spans.Length} start_joins={End(start)} end_joins={End(end)}");
        }
        if (s.Tracks.Segments.IsEmpty) Console.WriteLine("tracks=0");
    }

    private static string Point(RailPath path, long mm) => path.PointAt(mm) is var p ? $"{p.X:F3},{p.Y:F3}" : "";

    internal static void Routes(Session s)
    {
        for (int i = 1; i <= s.Tracks.RouteCount; i++)
        {
            var path = s.Tracks.RoutePath(i);
            Console.WriteLine($"route={i} selected={s.Tracks.RouteNumber == i} length_mm={path.LengthMm} start={Point(path, 0)} end={Point(path, path.LengthMm)}");
        }
        if (s.Tracks.RouteCount == 0) Console.WriteLine("routes=0");
    }

    // Orders may name an end whose track has since been removed.
    private static string End(Session s, TrackEnd end) => s.Tracks.Segments.FirstOrDefault(t => t.Id == end.Track) is { } track ?
        Point(track.Path, end.AtEnd ? track.Path.LengthMm : 0) : "removed";

    internal static void Trains(Session s)
    {
        foreach (var train in s.Tracks.Traffic.Trains)
        {
            var p = train.Path.PointAt(train.CentreMm);
            Console.WriteLine($"train={train.Id} tick={s.Tick} x_m={p.X:F3} y_m={p.Y:F3} state={train.State} to={End(s, train.To)} next_ticks={train.UntilChange?.ToString() ?? "unknown"} trips={train.Trips} jammed={train.Jammed} reason=\"{train.Reason}\"");
        }
        if (s.Tracks.Traffic.IsEmpty) Console.WriteLine("trains=0");
    }

    internal static void Blocks(Session s)
    {
        foreach (var block in s.Tracks.Traffic.Blocks)
            Console.WriteLine($"block={block.Name} length_mm={block.LengthMm} train={(block.Holder == 0 ? "none" : block.Holder)}");
        if (s.Tracks.Traffic.Blocks.IsEmpty) Console.WriteLine("blocks=0");
    }

    internal static void Signals(Session s)
    {
        var signals = s.Tracks.Traffic.Signals;
        foreach (var signal in signals)
            Console.WriteLine($"signal={signal.Block} x_m={signal.Pose.X:F3} y_m={signal.Pose.Y:F3} aspect={(signal.Clear ? "CLEAR" : "STOP")}");
        if (signals.IsEmpty) Console.WriteLine("signals=0");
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
            var scene = Preview.World(s.Seed, s.Tracks.Rules.PineForest, s.Tracks.Paths);
            foreach (var tree in ForestGenerator.Sample(scene, window))
                Put(tree.X, tree.Y, '^');
        }
        foreach (var path in s.Tracks.Paths) Draw(path, '=');
        if (s.Tracks.SelectedRoute is { } selected) Draw(selected, '*');
        foreach (var train in s.Tracks.Traffic.Trains)
            if (train.Path.PointAt(train.CentreMm) is var p) Put(p.X, p.Y, (char)('0' + train.Id % 10));
        Console.WriteLine($"tick={s.Tick}  ^ forest  = rail  * selected  0-9 last digit of train number");
        for (int row = 0; row < rows; row++)
        {
            for (int col = 0; col < cols; col++) Console.Write(grid[row, col] == 0 ? ' ' : grid[row, col]);
            Console.WriteLine();
        }
    }
}
