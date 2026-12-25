using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

internal static class Views
{
    internal static void Status(Session s) =>
        Console.WriteLine($"seed={s.Seed} style={s.Style.Name()} tick={s.Tick} tracks={s.Railway.Tracks.Length} signals={s.Railway.Signals.Length} blocks={s.Railway.Map.BlockCount} depots={s.Railway.Depots.Length} trains={s.Railway.TrainCount}");

    internal static void Rules(Session s)
    {
        var r = s.Railway.Rules;
        Console.WriteLine($"width_m={r.Width?.ToString() ?? "open"} height_m={r.Height?.ToString() ?? "open"} pine_forest={r.PineForest} ticks_per_second={GameTime.TicksPerSecond}");
        Console.WriteLine($"snap_m={r.Snap} min_track_m={r.MinTrack} min_radius_m={r.MinRadius} clearance_m={r.Clearance} junction_lead_m={r.JunctionLead}");
        Console.WriteLine($"mountains={r.Mountains.ToString().ToLowerInvariant()} rock_height_m={r.RockHeight} rock_slope_percent={r.RockSlope} max_slope_percent={r.MaxSlope} max_digging_m={r.MaxDigging}");
        Console.WriteLine($"vehicle_length_m={r.VehicleLength} speed_mps={r.Speed} acceleration_cmps2={r.Acceleration} braking_cmps2={r.Braking}");
    }

    internal static void Land(Railway railway, BuildPoint point)
    {
        var land = railway.Land.At(point.X, point.Y);
        Console.WriteLine($"at={point.X},{point.Y} height_m={land.Height:F3} rock={land.Rock}");
    }

    private static string Metres(long mm) => $"{mm / 1000m:F3}";
    private static string Point(RailPose p) => $"{p.X:F3},{p.Y:F3}";
    private static string Joint(TrackPoint? at) => at is { } j ? $"track{j.Track + 1}@{Metres(j.AtMm)}" : "none";

    internal static void Proposal(Railway railway, Proposal p) =>
        Console.WriteLine($"valid={p.Valid} length_m={Metres(p.Path?.LengthMm ?? 0)} joins_start={Joint(p.Start)} joins_end={Joint(p.End)} climb_m={Metres(p.EndHeightMm - p.StartHeightMm)} slope_percent={p.Slope:F1} cut_m={Metres(p.CutMm)} fill_m={Metres(p.FillMm)} reason=\"{p.Error ?? "none"}\"");

    internal static void Tracks(Session s)
    {
        int id = 0;
        foreach (var (path, start, end, startHeight, endHeight) in s.Railway.Tracks)
            Console.WriteLine($"track={++id} start={Point(path.PointAt(0))} end={Point(path.PointAt(path.LengthMm))} length_m={Metres(path.LengthMm)} joins_start={Joint(start)} joins_end={Joint(end)} heights_m={Metres(startHeight)},{Metres(endHeight)}");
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
            Console.WriteLine($"signal at={Point(pose)} track={signal.At.Track + 1} way={way} light={Lights(signal)}");
        }
        if (s.Railway.Signals.IsEmpty) Console.WriteLine("signals=0");

        // Along the track as it was built, then against it.
        string Lights(RailSignal signal)
        {
            string Light(bool forward) => s.Railway.IsGreen(signal, forward) ? "green" : "red";
            return signal.Way == SignalWay.Both ? $"{Light(true)},{Light(false)}" : Light(signal.Way == SignalWay.Forward);
        }
    }

    internal static void Depots(Session s)
    {
        foreach (var depot in s.Railway.Depots)
        {
            var inside = s.Railway.Trains.Where(t => t.Depot == depot.Id).Select(t => t.Id).ToArray();
            Console.WriteLine($"depot={depot.Id} at={Point(s.Railway.PoseAt(depot.At))} track={depot.At.Track + 1} height_m={Metres(s.Railway.HeightMm(depot.At))} trains={(inside.Length == 0 ? "none" : string.Join(',', inside))}");
        }
        if (s.Railway.Depots.IsEmpty) Console.WriteLine("depots=0");
    }

    internal static void Trains(Session s)
    {
        var trains = s.Railway.Trains;
        foreach (var t in trains)
        {
            string state = t switch
            {
                { Mode: TrainMode.Crashed } => "crashed",
                { Mode: TrainMode.Lost } => "lost",
                { WaitingBlock: not null } => "waiting",
                { Mode: TrainMode.Running, Depot: not null } => "leaving",
                { Mode: TrainMode.Running } => "running",
                { Depot: not null } => "parked",
                { SpeedUm: > 0 } => "stopping",
                _ => "stopped"
            };
            // The front is out of sight once it has entered the destination.
            string at = t.Depot is { } d ? $"depot{d}" : s.Railway.PoseInTrain(t.Id, 0) is { } p ? Point(p) : $"depot{t.Destination}";
            string height = s.Railway.PlaceInTrain(t.Id, 0) is { } place ? $" height_m={Metres(place.HeightMm)}" : "";
            string wait = t.WaitingBlock is not { } block ? "" : $" waiting_for_block={block + 1} held_by_train={Holders(trains, block)}" +
                $" waiting_s={t.WaitTicks / (decimal)GameTime.TicksPerSecond:F1}";
            string reason = t.Mode switch
            {
                TrainMode.Lost => " reason=\"No way to the destination. Start the train again once there is one.\"",
                TrainMode.Crashed => " reason=\"Crashed. Remove the train to clear the track.\"",
                _ => ""
            };
            Console.WriteLine($"train={t.Id} state={state} at={at}{height} destination={(t.Destination is { } goal ? $"depot{goal}" : "none")} locomotive={(t.Locomotive ? 1 : 0)} wagons={t.Wagons}" +
                $" length_m={Metres(t.LengthMm)} speed_kmh={t.SpeedUm * GameTime.TicksPerSecond * 36 / 10_000_000m:F1}" +
                $" blocks={(t.Blocks.IsEmpty ? "none" : string.Join(',', t.Blocks.Select(b => b + 1)))}{wait}{reason}");
        }
        if (trains.IsEmpty) Console.WriteLine("trains=0");
    }

    private static string Holders(IEnumerable<TrainView> trains, int block) =>
        string.Join(',', trains.Where(t => t.Blocks.Contains(block)).Select(t => t.Id));

    internal static void Blocks(Session s)
    {
        var trains = s.Railway.Trains;
        foreach (var block in s.Railway.Map.Pieces.GroupBy(p => p.Block).OrderBy(g => g.Key))
            Console.WriteLine($"block={block.Key + 1} length_m={Metres(block.Sum(p => p.LengthMm))} parts={string.Join(' ', block.Select(p => $"track{p.Track + 1}:{Metres(p.FromMm)}-{Metres(p.ToMm)}"))} occupied_by={(Holders(trains, block.Key) is { Length: > 0 } held ? $"train{held}" : "none")}");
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
        // One question to the land for each character.
        for (int row = 0; row < rows && !s.Railway.Land.IsFlat; row++)
        for (int col = 0; col < cols; col++)
        {
            var land = s.Railway.Land.At(x + ((col + 0.5) / cols - 0.5) * width, y + (row + 0.5 - rows / 2d) * width * 2 / cols);
            if (land.Rock) grid[row, col] = '#'; else if (land.Height > 2) grid[row, col] = '.';
        }
        // Detail is a view choice. Never enumerate the entire world to draw a terminal map.
        if (width <= 4000)
        {
            int Clip(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);
            long half = width / 2L + 1;
            var window = new Window(Clip(x - half), Clip(y - half), Clip(x + half), Clip(y + half));
            var scene = Preview.World(s.Seed, s.Railway.Rules.PineForest, [.. s.Railway.Tracks.Select(t => t.Path)], s.Railway.Rules.Land);
            foreach (var tree in ForestGenerator.Sample(scene, window, s.Railway.Land))
                Put(tree.X, tree.Y, '^');
        }
        foreach (var track in s.Railway.Tracks) Draw(track.Path, '=');
        foreach (var signal in s.Railway.Signals)
        {
            var p = s.Railway.PoseAt(signal.At);
            Put(p.X, p.Y, signal.Way == SignalWay.Both ? '!' : '1');
        }
        foreach (var depot in s.Railway.Depots) Put(s.Railway.PoseAt(depot.At).X, s.Railway.PoseAt(depot.At).Y, 'D');
        foreach (var train in s.Railway.Trains)
            // One mark per vehicle at its middle, the front one last.
            for (int car = train.Wagons; car >= 0; car--)
                if (s.Railway.PoseInTrain(train.Id, (2 * car + 1) * s.Railway.Rules.VehicleLength * 500L) is { } p) Put(p.X, p.Y, car == 0 ? '@' : 'o');
        Console.WriteLine($"tick={s.Tick}  ^ forest  . hills  # rock  = rail  ! signal  1 one-way signal  D depot  @ locomotive  o wagon");
        for (int row = rows - 1; row >= 0; row--)
        {
            for (int col = 0; col < cols; col++) Console.Write(grid[row, col] == 0 ? ' ' : grid[row, col]);
            Console.WriteLine();
        }
    }
}
