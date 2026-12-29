using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

internal static class Views
{
    internal static void Status(Session s) =>
        Console.WriteLine($"seed={s.Seed} style={s.Style.Name()} tick={s.Tick} tracks={s.Railway.Tracks.Length} signals={s.Railway.Signals.Length} blocks={s.Railway.Map.BlockCount} depots={s.Railway.Depots.Length} trains={s.Railway.TrainCount}{Game(s)}");

    // Shown only in worlds with actors.
    private static string Game(Session s)
    {
        var i = s.Railway.Industry;
        if (!s.Railway.Rules.Industry) return "";
        int Contracts(ContractStage stage) => i.Contracts.Count(c => c.Stage == stage);
        return $" yards={s.Railway.Yards.Length} rifts={s.Railway.Rifts.Length} people={i.PeopleSettled}/{s.Railway.Rules.PeopleGoal} contracts_offered={Contracts(ContractStage.Offered)} contracts_taken={Contracts(ContractStage.Taken)} offers={i.Offers.Length} hand={i.Hand.Length}" +
            $" homestead_t={Goods(i.Stored)} spare_track_m={Metres(i.SpareTrackMm)} spare_locomotives={i.SpareLocomotives} spare_skyiron_engines={i.SpareEngines[(int)EngineKind.Skyiron]} spare_ichor_engines={i.SpareEngines[(int)EngineKind.Ichor]} spare_wagons={Wagons(i.SpareWagons)}" +
            (i.FinishedAt is { } at ? $" finished_s={at / GameTime.TicksPerSecond}" : "");
    }

    private static string Listed(IEnumerable<string> words) => string.Join(',', words) is { Length: > 0 } text ? text : "none";
    private static string Goods(IEnumerable<(Resource Resource, decimal Tonnes)> goods) => Listed(goods.Where(g => g.Tonnes > 0).Select(g => $"{g.Resource.Word()}:{g.Tonnes:0.##}"));
    private static string Goods(IEnumerable<int> tonnes) => Goods(tonnes.Select((t, r) => ((Resource)r, (decimal)t)));
    private static string Wagons(IEnumerable<int> cars) => Listed(cars.Select((n, k) => (n, k)).Where(c => c.n > 0).Select(c => $"{((WagonKind)c.k).ToString().ToLowerInvariant()}:{c.n}"));

    internal static void Actors(Session s)
    {
        foreach (var a in s.Railway.Industry.Actors)
        {
            var recipe = Industry.RecipeOf(a.Kind);
            string trade = Listed(Industry.DealsOf(a).Select(d => $"{d.Pay}{d.Takes.Word()}{(d.Get > 0 ? $"->{d.Get}{recipe.Gives!.Value.Word()}" : "")}"));
            string makes = (recipe.Stores ? " stores=True" : "") + (recipe.Grows ? $" size={a.Size} needs_t={Listed(Industry.NeedsOf(a).Select(n => $"{n.Resource.Word()}:{a.Fed[(int)n.Resource] / 100m:0.##}/{n.Tonnes}"))} next_step_adds={Listed(Industry.NextNeedsOf(a).Select(n => n.Resource.Word()))}" : recipe.Keeps > 0 ? $" uses_t={recipe.Keeps} room_t={Industry.StationRoom}{(recipe.Gives is { } made ? $" makes={made.Word()}" : "")}" : recipe.Builds ? " builds=engines" : recipe.Lasts ?
                $" makes={recipe.Gives!.Value.Word()} per_day_t={Industry.AlonePerDay(a):0.##}{(recipe.FromSupplies > 0 ? $" from_supplies_t={Industry.BoostPerDay(a):0.##} boosted={Industry.IsBoosted(a)}" : "")} makes_now_t={Industry.MakesPerDay(a):0.##}{(recipe.FromSupplies > 0 ? $" uses_now_t={Goods(recipe.Supplies.SelectMany(u => u).Select(r => (r, Industry.UsesPerDay(a, r))))}" : "")}" : " runs_out=True");
            var supplies = Industry.SuppliesOf(a);
            string uses = supplies.IsEmpty ? "" : $" supplies={Listed(supplies.Select(u => $"{string.Join('|', u.AnyOf.Select(r => r.Word()))}:{u.Use.ToString().ToLowerInvariant()}"))}" +
                $" supplies_last_s={Listed(supplies.Select(u => $"{u.Ticks / (decimal)GameTime.TicksPerSecond:0.##}"))}";
            Console.WriteLine($"actor={a.Id} kind=\"{a.Kind.Title()}\" at={a.X},{a.Y} trade={trade}{makes}{uses} equipment={a.Equipment} people={a.People} stands_on=\"{s.Railway.Industry.ReasonFor(a) ?? "none"}\"" +
                $" stock_t={Goods(a.Stock.Select((parts, r) => ((Resource)r, decimal.Floor(parts * 100m / Industry.Tonne) / 100)))}");
        }
        if (s.Railway.Industry.Actors.IsEmpty) Console.WriteLine("actors=0");
    }

    // Each Rift with its cell, what it does now, and what its station needs.
    internal static void Rifts(Session s)
    {
        foreach (var r in s.Railway.Rifts)
        {
            var stage = s.Railway.StageOf(r);
            var needs = Industry.RecipeOf(Railway.StationOf(r.Kind)).Supplies[0][0];
            var middle = s.Railway.MiddleOf(r);
            Console.WriteLine($"rift={r.Id} kind={r.Kind.ToString().ToLowerInvariant()} stage={stage.ToString().ToLowerInvariant()} middle={middle.X},{middle.Y} station_at={r.StationX},{r.StationY} station={r.Station?.ToString() ?? "none"} supplies={needs.Word()}" +
                $"{(r.Twin is { } twin ? $" twin={twin}" : "")} effect=\"{(stage == RiftStage.Controlled ? r.Kind.Gain() : r.Kind.Harm())}\" when_controlled=\"{r.Kind.Gain()}\" corners={string.Join(' ', s.Railway.Cells.Outline(r.Cell).Select(c => $"{c.X:F0},{c.Y:F0}"))}");
        }
        if (s.Railway.Rifts.IsEmpty) Console.WriteLine("rifts=0");
        if (s.Railway.Map.Portal is var (a, b)) Console.WriteLine($"portal ends={Joint(a)},{Joint(b)}");
        var i = s.Railway.Industry;
        if (i.Wanderer is { } w && i.Find(w.Actor) is { } at)
            Console.WriteLine($"wanderer actor={w.Actor} at={at.X},{at.Y} leaves_in_s={i.WandererLeavesIn / GameTime.TicksPerSecond} next={(i.WandererNext is var (x, y) ? $"{x},{y}" : "unknown")} hold_costs_t={i.HoldCost} held={w.Holds}");
    }

    // Every cell with what stands in it.
    internal static void Cells(Session s)
    {
        var cells = s.Railway.Cells;
        for (int i = 0; i < cells.All.Length; i++)
        {
            var c = cells.All[i];
            string holds = s.Railway.Rifts.FirstOrDefault(r => r.Cell == i) is { } rift ? $"rift{rift.Id}" : Listed(s.Railway.Industry.Actors.Where(a => cells.At(a.X, a.Y) == i).Select(a => $"actor{a.Id}"));
            string plans = c.Empty ? $" build={Listed(Industry.Plans.Select(p => $"{p.Kind.ToString().ToLowerInvariant()}:{(s.Railway.WhyNotPlace(p.Kind, i) == null ? "yes" : "no")}"))} ground=\"{s.Railway.Industry.GroundAt(c.SpotX, c.SpotY)}\" reason=\"{s.Railway.WhyNotPlace(ActorKind.Farm, i) ?? "none"}\"" : "";
            Console.WriteLine($"cell={i + 1} use={c.Use.ToString().ToLowerInvariant()} middle={c.X},{c.Y} spot={(c.Use is CellUse.Place or CellUse.Empty ? $"{c.SpotX},{c.SpotY}" : "none")} holds={holds}{plans} corners={string.Join(' ', cells.Outline(i).Select(p => $"{p.X:F0},{p.Y:F0}"))}");
        }
        if (cells.All.IsEmpty) Console.WriteLine("cells=0");
    }

    // What the engine works can build now.
    internal static void Engines(Session s)
    {
        foreach (var kind in Industry.EngineKinds.Where(k => !Industry.PriceOf(k).IsEmpty))
            Console.WriteLine($"engine={kind.ToString().ToLowerInvariant()} spare={s.Railway.Industry.SpareEngines[(int)kind]} price_t={Goods(Industry.PriceOf(kind).Select(p => (p.Resource, (decimal)p.Tonnes)))} effect=\"{kind.Effect()}\" reason=\"{s.Railway.Industry.WhyNotEngine(kind) ?? "none"}\"");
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
                return s.Railway.Industry.Actors.IsEmpty ? "none" : $"actor{s.Railway.Industry.Actors.MinBy(a => double.Hypot(a.X - at.X, a.Y - at.Y))!.Id}";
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
            var actor = s.Railway.ActorAt(yard);
            Console.WriteLine($"yard={yard.Id} {Place(yard)} actor={actor?.Id.ToString() ?? "none"} kind=\"{actor?.Kind.Title() ?? "Storage"}\" goods_t={Goods(s.Railway.GoodsAt(yard))} stop_tracks={s.Railway.Map.YardTracks.Count(t => t.Yard == yard.Id)}");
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
        Console.WriteLine($"valid={plan.Error == null}{(plan.Yard is { } yard ? $" {Place(yard)}" : "")} actor={plan.Actor?.Id.ToString() ?? "none"} stop_tracks={plan.Served.Length} reason=\"{plan.Error ?? "none"}\"");
        YardTracks(railway.Map, plan.Served.Concat(plan.Unserved));
    }

    // What new track would change in freight yards.
    private static void InYards(Railway railway, params ReadOnlySpan<Proposal> plan)
    {
        var (served, hint, map) = railway.PreviewYards(plan);
        YardTracks(map, served);
        if (hint != null) Console.WriteLine($"yard_hint=\"{hint}\"");
    }

    internal static void Contracts(Session s)
    {
        foreach (var c in s.Railway.Industry.Contracts)
            Console.WriteLine($"contract={c.Id} stage={c.Stage.ToString().ToLowerInvariant()} actor={c.Actor} kind=\"{s.Railway.Industry.Find(c.Actor)!.Kind.Title()}\" wants={c.Resource.Word()} delivered_t={c.Delivered}/{c.Amount} offered_s={c.At / GameTime.TicksPerSecond}");
        if (s.Railway.Industry.Contracts.IsEmpty) Console.WriteLine("contracts=0");
    }

    internal static void Cards(Session s)
    {
        var i = s.Railway.Industry;
        for (int n = 0; n < i.Hand.Length; n++) Console.WriteLine($"card={n + 1} name=\"{i.Hand[n].Title()}\" effect=\"{i.Hand[n].Effect()}\" target={(Industry.GoesOnPlace(i.Hand[n]) ? i.Hand[n] == CardKind.People ? "actor,rift" : "actor" : "depot")}");
        if (i.Hand.IsEmpty) Console.WriteLine("cards=0");
        if (i.Offers.IsEmpty) { Console.WriteLine("offers=0"); return; }
        Console.WriteLine($"offers={i.Offers.Length} choose={string.Join(' ', i.Offers[0].Cards.Select((c, n) => $"{n + 1}:\"{c.Title()}, {c.Effect()}\""))}");
    }

    internal static void Removal(Session s, Removal r) => Console.WriteLine($"valid={r.Error == null} length_m={Metres(r.LengthMm)}" +
        $" parts={(r.Parts.IsEmpty ? "none" : string.Join(' ', r.Parts.Select(p => $"track{p.Track + 1}:{Metres(p.FromMm)}-{Metres(p.ToMm)}")))}{(s.Railway.Rules.Industry ? $" steel_back_t={r.Steel}" : "")} reason=\"{r.Error ?? "none"}\"");

    internal static void Rules(Session s)
    {
        var r = s.Railway.Rules;
        Console.WriteLine($"width_m={r.Width?.ToString() ?? "open"} height_m={r.Height?.ToString() ?? "open"} pine_forest={r.PineForest} ticks_per_second={GameTime.TicksPerSecond}");
        Console.WriteLine($"snap_m={r.Snap} min_track_m={r.MinTrack} min_radius_m={r.MinRadius} clearance_m={r.Clearance} step_m={r.Step} step_angle_deg={r.StepAngle} beside_m={r.Beside}");
        Console.WriteLine($"mountains={r.Mountains.ToString().ToLowerInvariant()} rock_height_m={r.RockHeight} rock_slope_percent={r.RockSlope} max_slope_percent={r.MaxSlope} max_digging_m={r.MaxDigging} lakes={r.Lakes.ToString().ToLowerInvariant()} craters={r.Craters.ToString().ToLowerInvariant()} hills={r.Hills.ToString().ToLowerInvariant()} ravines={r.Ravines.ToString().ToLowerInvariant()}");
        if (r.Industry) Console.WriteLine($"people_goal={r.PeopleGoal} start_food_t={r.StartFood} start_coal_t={r.StartCoal} start_steel_t={r.StartSteel} start_scrap_t={r.StartScrap} start_track_m={r.StartTrack} start_locomotives={r.StartLocomotives} start_wagons={r.StartWagons} wagon_limit={r.WagonLimit?.ToString() ?? "none"} stop_time_s={r.StopTime} rifts={r.Rifts.ToString().ToLowerInvariant()}");
        Console.WriteLine($"vehicle_length_m={r.VehicleLength} speed_mps={r.Speed} acceleration_cmps2={r.Acceleration} braking_cmps2={r.Braking}");
    }

    internal static void Land(Railway railway, BuildPoint point)
    {
        var land = railway.Land.At(point.X, point.Y);
        Console.WriteLine($"at={point.X},{point.Y} height_m={land.Height:F3} natural_height_m={railway.Natural.At(point.X, point.Y).Height:F3} made_level={(railway.Natural.Works.Any(w => w.From(point.X, point.Y).Away < w.Reach) ? "yes" : "no")} rock={land.Rock} water={land.Water} buildable_percent={railway.Land.Buildable(point.X, point.Y) * 100:F0} ground_of={railway.Industry.At(point.X, point.Y)?.Id.ToString() ?? "none"} cell={(railway.Cells.At(point.X, point.Y) is >= 0 and var cell ? $"{cell + 1}" : "none")} rift={railway.RiftAt(point.X, point.Y)?.Id.ToString() ?? "none"} ground=\"{railway.Industry.GroundAt(point.X, point.Y)}\"");
    }

    internal static void LandPlan(Railway railway, LandPlan plan)
    {
        Console.WriteLine($"valid={plan.Valid} corners={plan.Moves.Length} dug_m3={plan.Dug} raised_m3={plan.Raised} deepest_m={Metres(plan.DeepestMm)} highest_m={Metres(plan.HighestMm)}{(railway.Rules.Industry ? $" steel_t={plan.Steel} steel_at_hand_t={plan.SteelAtHand}" : "")} reason=\"{plan.Error ?? "none"}\"");
    }

    private static string Metres(long mm) => $"{mm / 1000m:F3}";
    private static string Kmh(long um) => $"{um * GameTime.TicksPerSecond * 36 / 10_000_000m:F1}";
    private static string Point(RailPose p) => $"{p.X:F3},{p.Y:F3}";
    private static string Joint(TrackPoint? at) => at is { } j ? $"track{j.Track + 1}@{Metres(j.AtMm)}" : "none";

    internal static void Proposal(Railway railway, Proposal p)
    {
        Console.WriteLine($"valid={p.Valid} length_m={Metres(p.Path?.LengthMm ?? 0)} joins_start={Joint(p.Start)} joins_end={Joint(p.End)} climb_m={Metres(p.EndHeightMm - p.StartHeightMm)} slope_percent={p.Slope:F1} full_train_kmh={Kmh(railway.FullTrainUm(p))} cut_m={Metres(p.CutMm)} fill_m={Metres(p.FillMm)}{(railway.Rules.Industry ? $" steel_t={p.Steel} earthworks_t={p.EarthworksMm / (decimal)Railway.TrackPerSteel:F2} steel_at_hand_t={p.SteelAtHand}" : "")}{Shape(p)} mirrored={p.Mirrored} reason=\"{p.Error ?? "none"}\"");
        InYards(railway, p);
    }

    // Free track from this place that would repeat the shape of a track that joins there.
    internal static void Mirrored(Railway railway, BuildPoint from)
    {
        foreach (var p in railway.Mirrored(from)) Console.WriteLine($"mirrored_track length_m={Metres(p.Path!.LengthMm)} joins_end={Joint(p.End)}{Shape(p)}");
    }

    // The whole plan in one line, then each of its tracks.
    internal static void Plan(Railway railway, Plan plan)
    {
        Console.WriteLine($"valid={plan.Valid} tracks={plan.Parts.Length} length_m={Metres(plan.LengthMm)} climb_m={Metres(plan.ClimbMm)} slope_percent={plan.Slope:F1} full_train_kmh={Kmh(railway.FullTrainUm(plan))} cut_m={Metres(plan.CutMm)} fill_m={Metres(plan.FillMm)}{(railway.Rules.Industry ? $" steel_t={plan.Steel} earthworks_t={plan.EarthworksMm / (decimal)Railway.TrackPerSteel:F2} steel_at_hand_t={plan.SteelAtHand}" : "")} reason=\"{plan.Error ?? "none"}\"");
        foreach (var p in plan.Parts) Console.WriteLine($"new_track length_m={Metres(p.Path!.LengthMm)} joins_start={Joint(p.Start)} joins_end={Joint(p.End)}{Shape(p)}");
        InYards(railway, [.. plan.Parts]);
    }

    // Tightest and widest radius, and where the track begins and ends.
    private static string Shape(Proposal p) => p.Path == null ? "" :
        $" start={Point(p.Path.PointAt(0))} end={Point(p.Path.PointAt(p.Path.LengthMm))} radius_m={(p.Radii is { } r ? $"{r.Least:F1}-{r.Most:F1}" : "straight")}";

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
                { WaitingBlock: not null } or { WaitingRift: not null } => "waiting",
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
            string wait = t.WaitingRift is { } closed ? $" waiting_for_rift={closed} waiting_s={t.WaitTicks / (decimal)GameTime.TicksPerSecond:F1}" : t.WaitingBlock is not { } block ? "" : $" waiting_for_block={block + 1} held_by_train={Holders(trains, block)}" +
                $" waiting_s={t.WaitTicks / (decimal)GameTime.TicksPerSecond:F1}";
            string route = t.Route.IsEmpty && t.Cargo.Sum() == 0 && !s.Railway.Rules.Industry ? "" : $" route={Listed(t.Route.Select(Session.TextOf))} next_yard={t.NextYard?.ToString() ?? "none"} cargo_t={Goods(t.Cargo)} capacity_t={t.Capacity}" +
                (s.Railway.Rules.Industry ? $" coal_t={t.Coal:F2}/{Railway.TankTonnes}" : "");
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
            Console.WriteLine($"train={t.Id} state={state} at={at}{height} destination={(t.Destination is { } goal ? $"depot{goal}" : "none")} locomotive={(t.Engine?.ToString().ToLowerInvariant() ?? "none")}{(t.Rifts.IsEmpty ? "" : $" in_rifts={string.Join(',', t.Rifts)}")} wagons={Wagons(t.Cars)}" +
                $" length_m={Metres(t.LengthMm)} speed_kmh={Kmh(t.SpeedUm)} slope_percent={t.Slope:F1}" +
                $" blocks={(t.Blocks.IsEmpty ? "none" : string.Join(',', t.Blocks.Select(b => b + 1)))}{route}{leaves}{wait}{reason}");
        }
        if (trains.IsEmpty) Console.WriteLine("trains=0");
    }

    // Each vehicle of one train from front to back, with what is in it.
    internal static void Train(Session s, int id)
    {
        var t = s.Railway.Trains.FirstOrDefault(t => t.Id == id) ?? throw new InvalidDataException($"There is no train {id}.");
        int number = 1;
        if (t.Locomotive)
            Console.WriteLine($"vehicle={number++} kind=locomotive engine={t.Engine!.Value.ToString().ToLowerInvariant()} speed_kmh={Kmh(t.SpeedUm)}{(s.Railway.Rules.Industry ? $" coal_t={t.Coal:F2}/{Railway.TankTonnes} range_km={t.Coal * Railway.KilometresPerTonne:F1}" : "")}");
        foreach (var w in t.Contents)
            Console.WriteLine($"vehicle={number++} kind={w.Kind.ToString().ToLowerInvariant()} carries={string.Join(',', Industry.Resources.Where(r => Industry.WagonFor(r) == w.Kind).Select(r => r.Word()))}" +
                $" goods_t={Listed(w.Goods.Select(g => $"{g.Resource.Word()}:{g.Tonnes}"))} room_t={w.Room}");
        if (number == 1) Console.WriteLine("vehicles=0");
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
            if (s.Railway.RiftAt(x + ((col + 0.5) / cols - 0.5) * width, y + (row + 0.5 - rows / 2d) * width * 2 / cols) is { } rift && (row + col) % 2 == 0) { grid[row, col] = "scltp"[(int)rift.Kind]; continue; }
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
            var scene = Preview.World(s.Seed, s.Railway.Rules.PineForest, [.. s.Railway.Tracks.Select(t => new BuiltTrack(t.Path)), .. s.Railway.Yards.SelectMany(y => y.Ground).Select(line => new BuiltTrack(line, Rails: false))], s.Railway.Rules.Land,
                Surroundings.Of(s.Seed, s.Railway.Land, s.Railway.Industry.Actors.Where(a => Math.Abs((long)a.X - x) < half + PlaceGround.Farthest && Math.Abs((long)a.Y - y) < half + PlaceGround.Farthest)
                    .Select(a => new Place(a.Kind.ToString(), a.Id, a.X, a.Y, a.Size, s.Railway.Industry.GroundOf(a))), Industry.Footprint, OldRoads.Pieces(s.Roads)));
            foreach (var tree in ForestGenerator.Sample(scene, window, s.Railway.Land))
                Put(tree.X, tree.Y, '^');
            foreach (var plot in scene.Places.Standing(scene.Built)) if (!plot.Between) Put(plot.X, plot.Y, 'h');
        }
        foreach (var road in s.Roads) Draw(road.Path, '-');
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
        foreach (var yard in s.Railway.Yards) Put(yard.X, yard.Y, 'G');
        foreach (var actor in s.Railway.Industry.Actors) Put(actor.X, actor.Y, "CIWTFYPKOESXLUVZ"[(int)actor.Kind]);
        if (s.Railway.Rules.Industry) Console.WriteLine("C coal mine  I iron mine  W steelworks  T city  F farm  Y your homestead  P scrap pile  K wreck  O oil well  E engine works  h buildings around them  \" ground of a place  G freight yard");
        if (!s.Railway.Rifts.IsEmpty) Console.WriteLine("Rifts  s swift  c changing  l leaden  t silent  p twin   Stations  S swift  X changing  L leaden  U titan wreck  V portal   Z wanderer");
        Console.WriteLine($"tick={s.Tick}  ^ forest  . above 2 m  : above 10 m  , craters  # rock  ~ water  = rail  ! signal  1 one-way signal  D depot  @ locomotive  o wagon");
        for (int row = rows - 1; row >= 0; row--)
        {
            for (int col = 0; col < cols; col++) Console.Write(grid[row, col] == 0 ? ' ' : grid[row, col]);
            Console.WriteLine();
        }
    }
}
