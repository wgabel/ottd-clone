using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

internal static class Views
{
    internal static void Status(Session s) =>
        Console.WriteLine($"seed={s.Seed} tick_ms={s.Tick} tracks={s.Tracks.Paths.Length} routes={s.Tracks.RouteCount} selected={s.Tracks.RouteNumber} length_mm={s.Tracks.LatestLengthMm}");

    internal static void Rules(Session s)
    {
        var r = s.Tracks.Rules;
        Console.WriteLine($"width_m={r.Width?.ToString() ?? "open"} height_m={r.Height?.ToString() ?? "open"} timber={r.TimberLine} cars={r.Cars} speed_mps={r.SpeedMps} dwell_ms={r.DwellMs}");
        Console.WriteLine($"snap_m={r.Snap} min_track_m={r.MinTrack} min_radius_m={r.MinRadius} clearance_m={r.Clearance} junction_lead_m={r.JunctionLead} refuge_mm={r.RefugeMm} min_loop_mm={s.Tracks.MinimumLoopMm} min_route_mm={r.MinimumRouteMm}");
    }

    internal static void Proposal(Proposal p) =>
        Console.WriteLine($"valid={p.Valid} snapped={p.Snapped} start={p.Start.X:F3},{p.Start.Y:F3} length_mm={p.Path?.LengthMm ?? 0} reason={p.Error ?? "none"}");

    internal static void Tracks(Session s)
    {
        int id = 0;
        foreach (var path in s.Tracks.Paths)
        {
            var a = path.PointAt(0);
            var b = path.PointAt(path.LengthMm);
            Console.WriteLine($"track={++id} start={a.X:F3},{a.Y:F3} end={b.X:F3},{b.Y:F3} length_mm={path.LengthMm} spans={path.Spans.Length}");
        }
        if (id == 0) Console.WriteLine("tracks=0");
    }

    internal static void Routes(Session s)
    {
        for (int i = 1; i <= s.Tracks.RouteCount; i++)
        {
            var (kind, path) = s.Tracks.InspectRoute(i);
            Console.WriteLine($"route={i} kind={kind} selected={s.Tracks.RouteNumber == i} length_mm={path.LengthMm}");
        }
        if (s.Tracks.RouteCount == 0) Console.WriteLine("routes=0");
    }

    private static IEnumerable<(string Name, FreightShuttle Train)> Services(Session s)
    {
        if (s.Tracks.Rules.TimberLine) yield return ("timber", FreightShuttle.PineCrossing);
        if (s.Tracks.Active != null) yield return ("red", s.Tracks.Active);
        if (s.Tracks.Opposing != null) yield return ("blue", s.Tracks.Opposing);
    }

    internal static void Trains(Session s)
    {
        foreach (var (name, train) in Services(s))
        {
            var pose = train.At(s.Tick);
            var p = train.Line.PointAt(pose.CentreMm);
            Console.WriteLine($"train={name} tick_ms={s.Tick} x_m={p.X:F3} y_m={p.Y:F3} speed_mm_s={pose.SpeedMmPerSecond} terminal={pose.Terminal} waiting={pose.WaitingForSignal} next_ms={pose.UntilChangeMs}");
        }
        foreach (var train in s.Tracks.Traffic.Trains)
        {
            string x = "none", y = "none";
            if (train.Path?.PointAt(train.CentreMm) is { } p) (x, y) = ($"{p.X:F3}", $"{p.Y:F3}");
            Console.WriteLine($"train={train.Id} tick_ms={s.Tick} x_m={x} y_m={y} speed_mm_s={train.SpeedMmPerSecond} terminal={train.Heading} waiting={train.State == TrainState.Waiting} next_ms={train.UntilChangeMs?.ToString() ?? "unknown"} state={train.State} line={train.Line} trips={train.Trips} reason=\"{train.Reason}\"");
        }
    }

    internal static void Blocks(Session s)
    {
        foreach (var block in s.Tracks.Traffic.Blocks)
            Console.WriteLine($"line={block.Line} block={block.Name} length_mm={block.LengthMm} train={(block.Holder == 0 ? "none" : block.Holder)}");
        if (s.Tracks.Traffic.IsEmpty) Console.WriteLine("blocks=0");
    }

    internal static void Signals(Session s)
    {
        foreach (var train in s.Tracks.Traffic.Trains)
            foreach (var exit in new[] { Terminal.Start, Terminal.End })
                Console.WriteLine($"train={train.Id} exit={exit} aspect={(train.ClearedExit == exit ? "CLEAR" : "STOP")}");
        if (!s.Tracks.Traffic.IsEmpty) return;
        if (s.Tracks.Opposing == null) { Console.WriteLine("signals=0"); return; }
        foreach (var (name, train) in Services(s).Where(service => service.Name != "timber"))
        {
            var pose = train.At(s.Tick);
            foreach (var exit in new[] { Terminal.Start, Terminal.End })
                Console.WriteLine($"train={name} exit={exit} aspect={(pose.ClearedExit == exit ? "CLEAR" : "STOP")}");
        }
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
            var scene = s.Tracks.Rules.TimberLine ? Preview.Scene(s.Seed, true) :
                new ScenerySnapshot(s.Seed, 1, [], []);
            foreach (var tree in ForestGenerator.Sample(scene with { Built = s.Tracks.Paths }, window))
                Put(tree.X, tree.Y, '^');
        }
        if (s.Tracks.Rules.TimberLine) Draw(PineCrossing.Line, '=');
        foreach (var path in s.Tracks.Paths) Draw(path, '=');
        if ((s.Tracks.Active?.Line ?? s.Tracks.SelectedRoute) is { } selected) Draw(selected, '*');
        foreach (var (name, train) in Services(s))
        {
            var p = train.Line.PointAt(train.At(s.Tick).CentreMm);
            Put(p.X, p.Y, char.ToUpperInvariant(name[0]));
        }
        foreach (var train in s.Tracks.Traffic.Trains)
            if (train.Path?.PointAt(train.CentreMm) is { } p) Put(p.X, p.Y, (char)('0' + train.Id % 10));
        Console.WriteLine($"tick_ms={s.Tick}  ^ forest  = rail  * selected  T timber  R red  B blue  0-9 last digit of train number");
        for (int row = rows - 1; row >= 0; row--)
        {
            for (int col = 0; col < cols; col++) Console.Write(grid[row, col] == 0 ? ' ' : grid[row, col]);
            Console.WriteLine();
        }
    }
}
