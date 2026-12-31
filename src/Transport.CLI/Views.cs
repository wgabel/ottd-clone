using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;
using CityRules = Transport.Simulation.City;

internal static class Views
{
    internal static void Status(Session s) =>
        Console.WriteLine($"seed={s.Seed} tick={s.Tick} tracks={s.Railway.Tracks.Length} signals={s.Railway.Signals.Length} blocks={s.Railway.Map.BlockCount} depots={s.Railway.Depots.Length} trains={s.Railway.TrainCount}{Game(s)}");

    // Shown only in worlds with places.
    private static string Game(Session s)
    {
        var r = s.Railway;
        return r.Industry.City is not { } c ? "" : $" day={s.Tick / Industry.TicksPerDay} yards={r.Yards.Length} energy={r.Energy:F1} uses_per_day={r.TrainsUse + r.TrackUse:F1} brought_last_day={r.BroughtLastDay:F0} people={c.People / 1000} city=\"{CityRules.Stages[c.Stage].Title}\" cards={r.Cards.Hand.Length} cards_to_choose={r.CardsToChoose}";
    }

    private static string Listed(IEnumerable<string> words) => string.Join(',', words) is { Length: > 0 } text ? text : "none";
    private static string Goods(IEnumerable<(Resource Resource, decimal Tonnes)> goods) => Listed(goods.Where(g => g.Tonnes > 0).Select(g => $"{g.Resource.Word()}:{g.Tonnes:0.##}"));
    private static string Goods(IEnumerable<int> tonnes) => Goods(tonnes.Select((t, r) => ((Resource)r, (decimal)t)));

    internal static void Places(Session s)
    {
        foreach (var a in s.Railway.Industry.Actors)
        {
            string line = $"place={a.Id} kind=\"{a.Kind.Title()}\" at={a.X},{a.Y}";
            Console.WriteLine(Industry.RecipeOf(a.Kind) is not { } recipe ? line : $"{line} makes={Listed(Industry.GivesOf(a).Select(r => r.Word()))} takes={Listed(recipe.Takes.Select(t => $"{t.Tonnes}{t.Resource.Word()}"))} per_day_t={Industry.PerDay(a):0.#}{(recipe.Raw ? $" at_most_t={Industry.MostOf(a)}" : "")} " +
                $"state={Industry.WorkOf(a).ToString().ToLowerInvariant()} stock_t={Goods(a.Stock.Select((parts, r) => ((Resource)r, decimal.Floor(parts * 10m / Industry.Tonne) / 10)))} room_t={Goods(Industry.Resources.Select(r => (r, (decimal)(Industry.Holds(a, r) / Industry.Tonne))))} stands_on=\"{s.Railway.Industry.ReasonFor(a) ?? "none"}\"");
        }
        if (s.Railway.Industry.Actors.IsEmpty) Console.WriteLine("places=0");
    }

    internal static void City(Session s)
    {
        if (s.Railway.Industry is not { City: { } c, CityPlace: { } at }) { Console.WriteLine("city=none"); return; }
        var stage = CityRules.Stages[c.Stage];
        bool last = c.Stage + 1 == CityRules.Stages.Length;
        Console.WriteLine($"city=\"{stage.Title}\" at={at.X},{at.Y} people={c.People / 1000} most_ever={c.Top / 1000} never_below={stage.People} level={CityRules.Level(c)} checkpoint={c.Stage} of={CityRules.Checkpoints} next_checkpoint={CityRules.NextPeople(c)} progress_percent={(int)(CityRules.Progress(c) * 100)} " +
            $"supplied_percent={CityRules.Supplied(c) * 100:F0} change_percent_per_day={CityRules.ChangePerDay(c):F2} fields={Math.Min(CityRules.FieldsOf(c), s.CityFields!.Homes.Length)} fields_at_checkpoint={CityRules.FieldsNext(c)} reach_m={s.Railway.StorageRange} storages_in_reach={Listed(s.Railway.Storages.Where(s.Railway.InRange).Select(y => $"yard{y.Id}"))}");
        foreach (var (resource, percent) in stage.Needs)
            Console.WriteLine($"needs={resource.Word()} per_day_t={CityRules.TonnesPerDay(c, percent):F1} gets_percent={CityRules.CoverOf(c, resource) * 100:F0}");
        if (!last) Console.WriteLine($"next=\"{CityRules.Stages[c.Stage + 1].Title}\" needs={Listed(CityRules.Stages[c.Stage + 1].Needs.Select(n => n.Resource.Word()))} waits_for={Listed(CityRules.Blocking(c).Select(r => r.Word()))}");
    }

    // Main roads that the city has besides the old ones.
    internal static void CityRoads(Session s)
    {
        if (s.CityFields is not { } fields) { Console.WriteLine("city=none"); return; }
        foreach (var line in fields.Roads.Lines)
            Console.WriteLine($"main_road from={line[0].X:F0},{line[0].Y:F0} to={line[^1].X:F0},{line[^1].Y:F0} length_m={line.Zip(line.Skip(1), (a, b) => double.Hypot(b.X - a.X, b.Y - a.Y)).Sum():F0} points={Listed(line.Where((_, i) => i % 10 == 0).Select(p => $"{p.X:F0}:{p.Y:F0}"))}");
    }

    // The land of the city in the order in which it grows. A park follows the houses of its district.
    internal static void CityFields(Session s)
    {
        if (s.Railway.Industry.City is not { } c || s.CityFields is not { } fields) { Console.WriteLine("city=none"); return; }
        int own = CityRules.FieldsOf(c), next = CityRules.FieldsNext(c);
        bool filling = c.People % (CityRules.InField * 1000L) != 0;
        for (int i = 0; i < fields.Homes.Length; i++)
        {
            var f = fields.Homes[i];
            Console.WriteLine($"field={i + 1} at={f.X},{f.Y} district={f.District + 1} kind={Transport.World.CityFields.KindOf(f.District)} state={(i == own - 1 && filling ? "filling" : i < own ? "city" : i < next ? "checkpoint" : "later")}");
        }
        foreach (var f in fields.Parks) Console.WriteLine($"park at={f.X},{f.Y} district={f.District + 1}");
        if (fields.Homes.Length < CityRules.MostPeople / CityRules.InField) Console.WriteLine($"no_more_land=true fields={fields.Homes.Length}");
    }

    // The cards to choose from, those that wait to be used and what the used ones for trains do.
    internal static void Cards(Session s)
    {
        var r = s.Railway;
        Console.WriteLine($"cards={r.Cards.Hand.Length} cards_to_choose={r.CardsToChoose} locomotive_power_percent={100 + Railway.BoilerPercent * r.Cards.Boilers} wagon_holds_t={r.WagonLoad}");
        foreach (var kind in r.Offer) Show("offer", kind);
        foreach (var kind in r.Cards.Hand) Show("card", kind);

        static void Show(string what, CardKind kind) => Console.WriteLine($"{what}={kind.Word()} title=\"{Railway.CardOf(kind).Title}\" for={Railway.CardOf(kind).Target.ToString().ToLowerInvariant()} effect=\"{Railway.CardOf(kind).Text}\"");
    }

    internal static void CardCheck(Session s, CardKind kind, int? target) =>
        Console.WriteLine($"valid={s.Railway.WhyNotCard(kind, target) == null} reason=\"{s.Railway.WhyNotCard(kind, target) ?? "none"}\"");

    // Every cell with the place that stands in it.
    internal static void Cells(Session s)
    {
        var cells = s.Railway.Cells;
        for (int i = 0; i < cells.All.Length; i++)
        {
            var c = cells.All[i];
            Console.WriteLine($"cell={i + 1} use={c.Use.ToString().ToLowerInvariant()} middle={c.X},{c.Y} spot={(c.Use is CellUse.Place or CellUse.Empty ? $"{c.SpotX},{c.SpotY}" : "none")} holds={Listed(s.Railway.Industry.Actors.Where(a => cells.At(a.X, a.Y) == i).Select(a => $"place{a.Id}"))} corners={string.Join(' ', cells.Outline(i).Select(p => $"{p.X:F0},{p.Y:F0}"))}");
        }
        if (cells.All.IsEmpty) Console.WriteLine("cells=0");
    }

    internal static void Engines(Session s)
    {
        foreach (var kind in Railway.EngineKinds)
        {
            var e = Railway.EngineOf(kind);
            string Speed(bool full, double slope) => Kmh(s.Railway.SpeedUm(kind, e.Wagons, full, slope));
            Console.WriteLine($"engine={kind.Word()} title=\"{e.Title}\" available={s.Railway.Unlocked(kind)} from_people={e.People} price={e.Price} energy_per_day={e.UseTenths / 10m} weight_t={e.Tonnes} power_kw={s.Railway.PowerOf(kind)} pull_kn={e.Pull} usual_wagons={e.Wagons} full_kmh={Speed(true, 0)} empty_kmh={Speed(false, 0)} full_up_3_percent_kmh={Speed(true, 3)}");
        }
    }

    // Roads of the old world. An end that no other road shares belongs to the place it leads to.
    internal static void Roads(Session s)
    {
        var ends = s.Roads.SelectMany(r => new[] { r.Path.PointAt(0), r.Path.PointAt(r.Path.LengthMm) }).ToArray();
        var junctions = new List<RailPose>();
        static bool Same(RailPose a, RailPose b) => double.Hypot(a.X - b.X, a.Y - b.Y) < 1;
        string End(RailPose at)
        {
            if (ends.Count(e => Same(e, at)) == 1)
                return s.Railway.Industry.Actors.IsEmpty ? "none" : $"place{s.Railway.Industry.Actors.MinBy(a => double.Hypot(a.X - at.X, a.Y - at.Y))!.Id}";
            int known = junctions.FindIndex(j => Same(j, at));
            if (known < 0) { known = junctions.Count; junctions.Add(at); }
            return $"junction{known + 1}";
        }
        for (int i = 0; i < s.Roads.Length; i++)
        {
            var (path, condition) = s.Roads[i];
            var (start, end) = (path.PointAt(0), path.PointAt(path.LengthMm));
            Console.WriteLine($"road={i + 1} start={Point(start)} end={Point(end)} from={End(start)} to={End(end)} length_m={Metres(path.LengthMm)} condition_percent={condition.Average():F0} invisible_percent={condition.Count(c => c == 0) * 100d / condition.Length:F0} sections={string.Join(',', condition)}");
        }
        if (s.Roads.IsEmpty) Console.WriteLine("roads=0");
    }

    internal static void Yards(Session s)
    {
        foreach (var yard in s.Railway.Yards)
        {
            var place = s.Railway.PlaceOf(yard);
            Console.WriteLine($"yard={yard.Id} {Place(yard)} kind=\"{place?.Kind.Title() ?? "Storage"}\"{(place != null ? $" place={place.Id}" : s.Railway.Rules.Industry ? $" serves_city={s.Railway.InRange(yard)} holds_t={yard.Capacity} reach_m={s.Railway.ReachOf(yard)}" : "")} goods_t={Goods(s.Railway.GoodsAt(yard))} stop_tracks={s.Railway.Map.YardTracks.Count(t => t.Yard == yard.Id)}");
            YardTracks(s.Railway.Map, s.Railway.Map.YardTracks.Concat(s.Railway.Map.UnservedTracks).Where(t => t.Yard == yard.Id));
        }
        if (s.Railway.Yards.IsEmpty) Console.WriteLine("yards=0");
    }

    private static string Place(Yard y) => $"at={y.X:F3},{y.Y:F3} heading_deg={((Math.Round(y.Angle * 180 / Math.PI) % 360) + 360) % 360:F0} height_m={Metres(y.HeightMm)}";

    // Trains stop with their front at either end of a track that they can stop on.
    private static void YardTracks(RailMap map, IEnumerable<YardTrack> tracks)
    {
        foreach (var t in tracks)
            Console.WriteLine($"yard_track yard={t.Yard} trains_stop={t.Problem == null} from={Point(map.Along(t, 1)[0].Pose)} to={Point(map.Along(t, 1)[1].Pose)} tracks={string.Join(',', t.Legs.Select(l => l.Track + 1).Distinct())} reason=\"{t.Problem ?? "none"}\"");
    }

    internal static void YardPlan(Railway railway, YardPlan plan)
    {
        Console.WriteLine($"valid={plan.Error == null}{(plan.Yard is { } yard ? $" {Place(yard)}" : "")} place={plan.Place?.Id.ToString() ?? "none"} price={plan.Price}{(railway.Rules.Industry && plan is { Yard: { } storage, Place: null } ? $" serves_city={railway.InRange(storage)}" : "")} stop_tracks={plan.Served.Length} reason=\"{plan.Error ?? "none"}\"");
        YardTracks(railway.Map, plan.Served.Concat(plan.Unserved));
    }

    // What new track would change in freight yards.
    private static void InYards(Railway railway, params ReadOnlySpan<Proposal> plan)
    {
        var (served, hint, map) = railway.PreviewYards(plan);
        YardTracks(map, served);
        if (hint != null) Console.WriteLine($"yard_hint=\"{hint}\"");
    }

    internal static void Removal(Session s, Removal r) => Console.WriteLine($"valid={r.Error == null} length_m={Metres(r.LengthMm)} signals={r.Signals.Length}" +
        $" parts={(r.Parts.IsEmpty ? "none" : string.Join(' ', r.Parts.Select(p => $"track{p.Track + 1}:{Metres(p.FromMm)}-{Metres(p.ToMm)}")))} reason=\"{r.Error ?? "none"}\"");

    internal static void Rules(Session s)
    {
        var r = s.Railway.Rules;
        Console.WriteLine($"width_m={r.Width?.ToString() ?? "open"} height_m={r.Height?.ToString() ?? "open"} pine_forest={r.PineForest} ticks_per_second={GameTime.TicksPerSecond}");
        Console.WriteLine($"snap_m={r.Snap} min_track_m={r.MinTrack} min_radius_m={r.MinRadius} clearance_m={r.Clearance} step_m={r.Step} step_angle_deg={r.StepAngle} beside_m={r.Beside}");
        Console.WriteLine($"mountains={r.Mountains.ToString().ToLowerInvariant()} rock_height_m={r.RockHeight} rock_slope_percent={r.RockSlope} land_height_percent={r.LandHeight} max_slope_percent={r.MaxSlope} max_digging_m={r.MaxDigging} headroom_m={r.Headroom} lakes={r.Lakes.ToString().ToLowerInvariant()} craters={r.Craters.ToString().ToLowerInvariant()} hills={r.Hills.ToString().ToLowerInvariant()} ravines={r.Ravines.ToString().ToLowerInvariant()}");
        if (r.Industry) Console.WriteLine($"start_energy={r.StartEnergy} stop_time_s={r.StopTime}");
        Console.WriteLine($"vehicle_length_m={r.VehicleLength} most_speed_mps={r.Speed} acceleration_cmps2={r.Acceleration} braking_cmps2={r.Braking} slope_weight_percent={r.SlopeWeight}");
    }

    internal static void Land(Railway railway, BuildPoint point)
    {
        var land = railway.Land.At(point.X, point.Y);
        Console.WriteLine($"at={point.X},{point.Y} height_m={land.Height:F3} natural_height_m={railway.Natural.At(point.X, point.Y).Height:F3} made_level={(railway.Natural.Works.Any(w => w.From(point.X, point.Y).Away < w.Reach) ? "yes" : "no")} rock={land.Rock} water={land.Water} buildable_percent={railway.Land.Buildable(point.X, point.Y) * 100:F0} ground_of={railway.Industry.At(point.X, point.Y)?.Id.ToString() ?? "none"} cell={(railway.Cells.At(point.X, point.Y) is >= 0 and var cell ? $"{cell + 1}" : "none")} ground=\"{railway.Industry.GroundAt(point.X, point.Y)}\"");
    }

    internal static void LandPlan(Railway railway, LandPlan plan)
    {
        Console.WriteLine($"valid={plan.Valid} corners={plan.Moves.Length} dug_m3={plan.Dug} raised_m3={plan.Raised} deepest_m={Metres(plan.DeepestMm)} highest_m={Metres(plan.HighestMm)}{(railway.Rules.Industry ? $" energy_per_day={Railway.TrackUseOf(plan.WorthMm):F3}" : "")} reason=\"{plan.Error ?? "none"}\"");
    }

    private static string Metres(long mm) => $"{mm / 1000m:F3}";
    private static string Kmh(long um) => $"{um * GameTime.TicksPerSecond * 36 / 10_000_000m:F1}";
    private static string Point(RailPose p) => $"{p.X:F3},{p.Y:F3}";
    private static string Joint(TrackPoint? at) => at is { } j ? $"track{j.Track + 1}@{Metres(j.AtMm)}" : "none";

    internal static void Proposal(Railway railway, Proposal p)
    {
        Console.WriteLine($"valid={p.Valid} length_m={Metres(p.Path?.LengthMm ?? 0)} joins_start={Joint(p.Start)} joins_end={Joint(p.End)} climb_m={Metres(p.EndHeightMm - p.StartHeightMm)} slope_percent={p.Slope:F1} full_train_kmh={Kmh(railway.FullTrainUm(p))} cut_m={Metres(p.CutMm)} fill_m={Metres(p.FillMm)} bridge_m={Metres(OnBridge(railway, p))}{(railway.Rules.Industry ? $" earthworks_m={Metres(p.EarthworksMm)} energy_per_day={Railway.TrackUseOf(p.WorthMm):F3}" : "")}{Shape(p)} mirrored={p.Mirrored} reason=\"{p.Error ?? "none"}\"");
        InYards(railway, p);
    }

    // Free track from this place that would repeat the shape of a track that joins there.
    internal static void Mirrored(Railway railway, BuildPoint from, bool follow)
    {
        foreach (var p in railway.Mirrored(from, follow)) Console.WriteLine($"mirrored_track length_m={Metres(p.Path!.LengthMm)} joins_end={Joint(p.End)}{Shape(p)}");
    }

    internal static void MirrorsNear(Railway railway, BuildPoint point)
    {
        var all = railway.MirrorsNear(point);
        foreach (var p in all) Console.WriteLine($"mirrored_track completes_x={p.CompletesX} valid={p.Valid} length_m={Metres(p.Path?.LengthMm ?? 0)} joins_start={Joint(p.Start)} joins_end={Joint(p.End)}{Shape(p)} reason=\"{p.Error ?? "none"}\"");
        if (all.Count == 0) Console.WriteLine("mirrored_tracks=0");
    }

    internal static void Crossings(Railway railway)
    {
        foreach (var (first, second) in railway.Map.Crossings)
            Console.WriteLine($"crossing at={Point(railway.PoseAt(first))} tracks={first.Track + 1},{second.Track + 1} block={railway.Map.Pieces.First(p => p.Track == first.Track && p.FromMm <= first.AtMm && first.AtMm <= p.ToMm).Block + 1}");
        if (railway.Map.Crossings.IsEmpty) Console.WriteLine("crossings=0");
    }

    private static long OnBridge(Railway railway, Proposal p) => p.Path == null ? 0 : railway.BridgesOf(p.Laid).Sum(b => b.ToMm - b.FromMm);

    internal static void Bridges(Railway railway)
    {
        int count = 0;
        for (int i = 0; i < railway.Tracks.Length; i++)
            foreach (var (from, to) in railway.BridgesOf(i))
            {
                count++;
                Console.WriteLine($"bridge track={i + 1} from={Point(railway.PoseAt(new(i, from)))} to={Point(railway.PoseAt(new(i, to)))} length_m={Metres(to - from)} heights_m={Metres(railway.HeightMm(new(i, from)))},{Metres(railway.HeightMm(new(i, to)))}");
            }
        if (count == 0) Console.WriteLine("bridges=0");
    }

    // The whole plan in one line, then each of its tracks.
    internal static void Plan(Railway railway, Plan plan)
    {
        Console.WriteLine($"valid={plan.Valid} tracks={plan.Parts.Length} length_m={Metres(plan.LengthMm)} climb_m={Metres(plan.ClimbMm)} slope_percent={plan.Slope:F1} full_train_kmh={Kmh(railway.FullTrainUm(plan))} cut_m={Metres(plan.CutMm)} fill_m={Metres(plan.FillMm)} bridge_m={Metres(plan.Parts.Sum(p => OnBridge(railway, p)))}{(railway.Rules.Industry ? $" earthworks_m={Metres(plan.EarthworksMm)} energy_per_day={Railway.TrackUseOf(plan.WorthMm):F3}" : "")} reason=\"{plan.Error ?? "none"}\"");
        foreach (var p in plan.Parts) Console.WriteLine($"new_track length_m={Metres(p.Path!.LengthMm)} joins_start={Joint(p.Start)} joins_end={Joint(p.End)}{Shape(p)}");
        InYards(railway, [.. plan.Parts]);
    }

    // Tightest and widest radius, and where the track begins and ends.
    private static string Shape(Proposal p) => p.Path == null ? "" :
        $" start={Point(p.Path.PointAt(0))} end={Point(p.Path.PointAt(p.Path.LengthMm))} radius_m={(p.Radii is { } r ? $"{r.Least:F1}-{r.Most:F1}" : "straight")} slope_changes={p.Bends.Length}";

    internal static void Tracks(Session s)
    {
        int id = 0;
        foreach (var track in s.Railway.Tracks)
        {
            var (path, start, end, startHeight, endHeight) = track;
            Console.WriteLine($"track={++id} start={Point(path.PointAt(0))} end={Point(path.PointAt(path.LengthMm))} length_m={Metres(path.LengthMm)} joins_start={Joint(start)} joins_end={Joint(end)} heights_m={Metres(startHeight)},{Metres(endHeight)}{(track.Bends.IsEmpty ? "" : $" slope_changes_m={string.Join(',', track.Bends.Select(b => $"{Metres(b.AtMm)}:{Metres(b.HeightMm)}"))}")}");
        }
        if (id == 0) Console.WriteLine("tracks=0");
    }

    internal static void Signals(Session s)
    {
        foreach (var signal in s.Railway.Signals)
        {
            var pose = s.Railway.PoseAt(signal.At);
            // Heading of permitted travel, counterclockwise from the positive x axis.
            double degrees = Math.Round((pose.Angle + (signal.Way == SignalWay.Backward ? Math.PI : 0)) * 180 / Math.PI);
            string heading = $"heading_deg={((degrees % 360) + 360) % 360:F0}";
            string way = signal.Way == SignalWay.Both ? "both" : signal.Kind == SignalKind.Path ? $"passable-from-behind {heading}" : $"one-way {heading}";
            Console.WriteLine($"signal at={Point(pose)} track={signal.At.Track + 1} kind={(signal.IsPath ? "path" : "block")} way={way} light={Lights(signal)}");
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

    internal static void FreeEnds(Railway railway)
    {
        var ends = railway.FreeEnds.ToArray();
        foreach (var at in ends) Console.WriteLine($"end at={Point(railway.PoseAt(at))} track={at.Track + 1} height_m={Metres(railway.HeightMm(at))}");
        if (ends.Length == 0) Console.WriteLine("ends=0");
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
                { Mode: TrainMode.Running, AtYard: true } => "loading",
                { Mode: TrainMode.Running, Depot: not null } => "leaving",
                { Mode: TrainMode.Running } => "running",
                { Depot: not null } => "parked",
                { SpeedUm: > 0 } => "stopping",
                _ => "stopped"
            };
            // The front is out of sight once it has entered the destination.
            string at = t.Depot is { } d ? $"depot{d}" : s.Railway.PoseInTrain(t.Id, 0) is { } p ? Point(p) : $"depot{t.Destination}";
            string height = s.Railway.PlaceInTrain(t.Id, 0) is { } place ? $" height_m={Metres(place.HeightMm)}" : "";
            string wait = t.WaitingBlock is not { } block ? "" : $" waiting_for_block={block + 1}{(t.WaitsForPath ? " waiting_for=path" : "")} held_by_train={Holders(trains, block)}" +
                $" waiting_s={t.WaitTicks / (decimal)GameTime.TicksPerSecond:F1}";
            string route = t.Route.IsEmpty && t.Cargo.Sum() == 0 && !s.Railway.Rules.Industry ? "" : $" route={t.RouteId?.ToString() ?? "unspecified"} stops={Listed(t.Route.Select(Session.TextOf))} next_yard={t.NextYard?.ToString() ?? "none"} cargo_t={Goods(t.Cargo)} capacity_t={t.Capacity}{(t.Crawls ? " without_energy=True" : "")}";
            string leaves = !t.AtYard ? "" : t.Route[t.Next].Leave switch
            {
                Departure.Full => $" waits_for=full_load loaded_t={t.Load.Filled}/{t.Load.Most}",
                Departure.Timed => $" leaves_in_s={t.LeavesIn / (decimal)GameTime.TicksPerSecond:F1}",
                _ => ""
            };
            string reason = t.Mode switch
            {
                TrainMode.Lost => " reason=\"No way to the destination. Start the train again once there is one.\"",
                TrainMode.Crashed => " reason=\"Crashed. Remove the train to clear the track.\"",
                _ => ""
            };
            Console.WriteLine($"train={t.Id} state={state} at={at}{height} destination={(t.Destination is { } goal ? $"depot{goal}" : "none")} engine={t.Engine?.Word() ?? "none"} wagons={Goods(t.Cars)}" +
                $" length_m={Metres(t.LengthMm)} weight_t={t.Weight} speed_kmh={Kmh(t.SpeedUm)} slope_percent={t.Slope:F1}" +
                $" blocks={(t.Blocks.IsEmpty ? "none" : string.Join(',', t.Blocks.Select(b => b + 1)))} claimed_ahead={Claimed(t.Id)}{route}{leaves}{wait}{reason}");
        }
        if (trains.IsEmpty) Console.WriteLine("trains=0");

        string Claimed(int id) => s.Railway.ClaimedAhead(id) is { IsEmpty: false } legs ? string.Join(',', legs.Select(l => $"track{l.Track + 1}:{Metres(l.FromMm)}-{Metres(l.ToMm)}")) : "none";
    }

    // Each vehicle of one train from front to back, with what is in it.
    internal static void Train(Session s, int id)
    {
        var t = s.Railway.Trains.FirstOrDefault(t => t.Id == id) ?? throw new InvalidDataException($"There is no train {id}.");
        int number = 1;
        if (t.Locomotive)
            Console.WriteLine($"vehicle={number++} kind=locomotive engine={t.Engine!.Value.Word()} speed_kmh={Kmh(t.SpeedUm)} weight_t={t.Weight}{(s.Railway.Rules.Industry ? $" energy_per_day={Railway.EngineOf(t.Engine!.Value).UseTenths / 10m}" : "")}");
        foreach (var w in t.Contents) Console.WriteLine($"vehicle={number++} kind=wagon goods={w.Kind.Word()} load_t={w.Tonnes} room_t={w.Room}");
        if (number == 1) Console.WriteLine("vehicles=0");
    }

    private static string Holders(IEnumerable<TrainView> trains, int block) =>
        string.Join(',', trains.Where(t => t.Blocks.Contains(block)).Select(t => t.Id));

    internal static void Blocks(Session s)
    {
        var trains = s.Railway.Trains;
        var ways = s.Railway.Map.Ways;
        string Way(int piece) => ways[piece] switch { (true, true) => "both", (true, false) => "forward", (false, true) => "backward", _ => "none" };
        foreach (var block in s.Railway.Map.Pieces.Select((p, i) => (Piece: p, Way: Way(i))).GroupBy(p => p.Piece.Block).OrderBy(g => g.Key))
            Console.WriteLine($"block={block.Key + 1} length_m={Metres(block.Sum(p => p.Piece.LengthMm))} parts={string.Join(' ', block.Select(p => $"track{p.Piece.Track + 1}:{Metres(p.Piece.FromMm)}-{Metres(p.Piece.ToMm)}:{p.Way}"))} occupied_by={(Holders(trains, block.Key) is { Length: > 0 } held ? $"train{held}" : "none")}");
        if (s.Railway.Map.BlockCount == 0) Console.WriteLine("blocks=0");
    }

    internal static void Routes(Session s)
    {
        var trains = s.Railway.Trains;
        foreach (var r in s.Railway.Routes)
            Console.WriteLine($"route={r.Id} name=\"{s.Railway.NameOf(r)}\" stops={string.Join(',', r.Stops.Select(Session.TextOf))} trains={On(r.Id)}");
        Console.WriteLine($"route=unspecified trains={On(null)}");

        string On(int? id) => trains.Where(t => t.RouteId == id).Select(t => $"{t.Id}").ToArray() is { Length: > 0 } on ? string.Join(',', on) : "none";
    }

    // What the window of a route shows: its numbers, its trains and the slopes of a whole round.
    internal static void RouteData(Session s, int id)
    {
        var route = s.Railway.RouteWith(id) ?? throw new InvalidDataException($"There is no route {id}.");
        var profile = s.Railway.ProfileOf(route);
        Console.WriteLine($"route={id} name=\"{s.Railway.NameOf(route)}\" stops={string.Join(',', route.Stops.Select(Session.TextOf))}" + (profile.Problem is { } problem ? $" problem=\"{problem}\"" :
            $" round_m={Metres(profile.LengthMm)} climb_m={Metres(profile.ClimbMm)} steepest_percent={profile.Steepest?.Slope ?? 0:F1}"));
        foreach (var t in s.Railway.Trains.Where(t => t.RouteId == id))
            Console.WriteLine($"train={t.Id} slowest_when_full_kmh={(profile.Problem == null && s.Railway.FullSpeedUm(t, profile) is { } speed ? Kmh(speed) : "none")}");
        foreach (var (at, stop) in profile.Stops) Console.WriteLine($"stop={stop + 1} at_m={Metres(at)} yard={route.Stops[stop].Yard} place=\"{s.Railway.PlaceName(route.Stops[stop].Yard)}\"");
        foreach (var (at, depot) in profile.Depots) Console.WriteLine($"depot={depot} at_m={Metres(at)}");
        foreach (var p in profile.Parts)
            Console.WriteLine($"part at_m={Metres(p.AtMm)} length_m={Metres(p.LengthMm)} track={p.Track + 1} height_m={Metres(p.StartHeightMm)} to_height_m={Metres(p.EndHeightMm)} slope_percent={p.Slope:F1}");
    }

    internal static void Route((RailRoute? Route, string? Error) found)
    {
        if (found.Route is not { } route) throw new InvalidDataException(found.Error);
        Console.WriteLine($"length_m={Metres(route.LengthMm)} legs={route.Legs.Length}");
        foreach (var leg in route.Legs)
            Console.WriteLine($"leg track={leg.Track + 1} from_m={Metres(leg.FromMm)} to_m={Metres(leg.ToMm)} block={leg.Block + 1}");
    }

    private const int MapRows = 40, MapColumns = 96;

    // One digit for the middle of each character. Rounds up, so that only rock and water are 0.
    internal static void Buildable(Session s, int x, int y, int width)
    {
        if (width <= 0) throw new InvalidDataException("View width must be positive.");
        double step = (double)width / MapColumns;
        Console.WriteLine($"center={x},{y} column_m={step:0.###} row_m={2 * step:0.###}  0 rock or water  1 steepest  9 level");
        for (int row = MapRows - 1; row >= 0; row--)
            Console.WriteLine(string.Concat(Enumerable.Range(0, MapColumns).Select(col =>
                (int)Math.Ceiling(s.Railway.Land.Buildable(x + (col + 0.5 - MapColumns / 2d) * step, y + (row + 0.5 - MapRows / 2d) * 2 * step) * 9))));
    }

    internal static void Map(Session s, int x, int y, int width)
    {
        if (width <= 0) throw new InvalidDataException("View width must be positive.");
        const int rows = MapRows, cols = MapColumns;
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
        for (int row = 0; row < rows && !s.Railway.Land.IsEmpty; row++)
        for (int col = 0; col < cols; col++)
        {
            var land = s.Railway.Land.At(x + ((col + 0.5) / cols - 0.5) * width, y + (row + 0.5 - rows / 2d) * width * 2 / cols);
            double above = land.Height - s.Railway.Land.Plain(x + ((col + 0.5) / cols - 0.5) * width, y + (row + 0.5 - rows / 2d) * width * 2 / cols);
            if (land.Rock) grid[row, col] = '#'; else if (land.Water) grid[row, col] = '~'; else if (above > 10) grid[row, col] = ':'; else if (above > 2) grid[row, col] = '.'; else if (above < -2) grid[row, col] = ',';
            if (land.Usable && s.Railway.Industry.At(x + ((col + 0.5) / cols - 0.5) * width, y + (row + 0.5 - rows / 2d) * width * 2 / cols) != null) grid[row, col] = '"';
        }
        // Detail is a view choice. Never enumerate the entire world to draw a terminal map.
        if (width <= 4000)
        {
            int Clip(long value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);
            long half = width / 2L + 1;
            var window = new Window(Clip(x - half), Clip(y - half), Clip(x + half), Clip(y + half));
            var roads = OldRoads.Pieces(s.Roads, s.CityFields?.Roads);
            var town = s.Railway.Industry is { CityPlace: { } city, City: { } now } && s.CityFields is { Homes.IsEmpty: false } fields ? new TownPlan(s.Seed, s.Railway.Natural, fields, city.Id, roads).At(now.People / 1000) : null;
            var scene = Preview.World(s.Seed, s.Railway.Rules.PineForest, [.. s.Railway.Tracks.Select(t => new BuiltTrack(t.Path)), .. s.Railway.Yards.SelectMany(y => y.Ground).Select(line => new BuiltTrack(line, Rails: false))], s.Railway.Rules.Land,
                Surroundings.Of(s.Seed, s.Railway.Land, s.Railway.Industry.Actors.Where(a => Math.Abs((long)a.X - x) < half + PlaceGround.Farthest && Math.Abs((long)a.Y - y) < half + PlaceGround.Farthest)
                    .Select(a => new Place(a.Kind.ToString(), a.Id, a.X, a.Y, s.Railway.Industry.SizeOf(a), s.Railway.Industry.GroundOf(a))), Industry.Footprint, roads, town: town));
            foreach (var tree in ForestGenerator.Sample(scene, window, s.Railway.Land))
                Put(tree.X, tree.Y, '^');
            foreach (var plot in scene.Places.Standing(scene.Built)) if (!plot.Between) Put(plot.X, plot.Y, 'h');
            foreach (var b in scene.Places.Town.Buildings) if (b.Kind != TownKind.Pond && b.Stands(scene.Built, s.Railway.Land)) Put(b.X, b.Y, b.Building ? 'h' : '^');
        }
        foreach (var line in s.CityFields?.Roads.Lines ?? []) foreach (var p in line) Put(p.X, p.Y, '-');
        foreach (var road in s.Roads) Draw(road.Path, '-');
        foreach (var track in s.Railway.Tracks) Draw(track.Path, '=');
        foreach (var signal in s.Railway.Signals)
        {
            var p = s.Railway.PoseAt(signal.At);
            Put(p.X, p.Y, signal.IsPath ? 'P' : signal.Way == SignalWay.Both ? '!' : '1');
        }
        foreach (var depot in s.Railway.Depots) Put(s.Railway.PoseAt(depot.At).X, s.Railway.PoseAt(depot.At).Y, 'D');
        foreach (var train in s.Railway.Trains)
            // One mark per vehicle at its middle, the front one last.
            for (int car = train.Wagons; car >= 0; car--)
                if (s.Railway.PoseInTrain(train.Id, (2 * car + 1) * s.Railway.Rules.VehicleLength * 500L) is { } p) Put(p.X, p.Y, car == 0 ? '@' : 'o');
        foreach (var yard in s.Railway.Yards) Put(yard.X, yard.Y, 'G');
        foreach (var actor in s.Railway.Industry.Actors) Put(actor.X, actor.Y, "TCFLQBIW"[(int)actor.Kind]);
        if (s.Railway.Rules.Industry) Console.WriteLine("T city  C coal mine  F farm  L sawmill  Q quarry  B brick kiln  I iron mine  W steel mill  h buildings around them  \" ground of a place  G freight yard");
        Console.WriteLine($"tick={s.Tick}  ^ forest  . above 2 m  : above 10 m  , craters  # rock  ~ water  = rail  ! signal  1 one-way signal  P path signal  D depot  @ locomotive  o wagon");
        for (int row = rows - 1; row >= 0; row--)
        {
            for (int col = 0; col < cols; col++) Console.Write(grid[row, col] == 0 ? ' ' : grid[row, col]);
            Console.WriteLine();
        }
    }
}
