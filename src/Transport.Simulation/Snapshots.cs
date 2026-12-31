using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Saved records hold only facts that cannot be derived from the others. Adding gameplay state means adding it here.
// Blocks and connections follow from track and signals. Works are part of the natural land, and Land has only the corners that the player moved.
public sealed record RailState(RailScenario Rules, ImmutableArray<RailTrack> Tracks, ImmutableArray<RailSignal> Signals,
    ImmutableArray<Depot> Depots, int NextDepot, ImmutableArray<Yard> Yards, int NextYard, ImmutableArray<TrainRoute> Routes, int NextRoute, ImmutableArray<TrainState> Trains, int NextTrain,
    IndustryState Industry, ImmutableArray<Groundwork> Works, ImmutableArray<MovedCorner> Land, ImmutableArray<Cell> Cells, bool Crawling, long Brought, long BroughtBefore, CardState Cards);

// FrontUm runs along Way. A train inside a depot has no way. WaitSince and LeavesAt are ticks. Route is the number of a route and Next a position in it.
// Cars counts wagons by resource.
public sealed record TrainState(int Id, EngineKind? Engine, ImmutableArray<int> Cars, TrainMode Mode, int? Depot, int? Destination,
    long SpeedUm, long FrontUm, long? WaitSince, ImmutableArray<TrainLeg> Way,
    int? Route, int Next, long? LeavesAt, ImmutableArray<int> Cargo);

public sealed partial class Railway
{
    public RailState Capture() => new(Rules, Tracks, Signals, Depots, nextDepot, Yards, nextYard, Routes, nextRoute, [.. trains.Select(t => new TrainState(t.Id, t.Engine,
        [.. t.Cars], t.Mode, t.Depot, t.Destination, t.Speed, t.Front, t.WaitSince, [.. t.Way.Select(l => l.Part)],
        t.RouteId, t.Next, t.LeavesAt, [.. t.Cargo]))], nextTrain, Industry.Capture(), Land.Works, [.. Land.Moved], Cells.All, Crawling, brought, broughtBefore, Cards);

    // Rebuilds the exact railway. Placement rules are not applied again, so changing them never invalidates a saved line.
    // Checks only what the simulation relies on and reports the damaged part.
    public static Railway Restore(RailState state, long tick, uint seed = 0)
    {
        static void Require(bool valid, string part)
        {
            if (!valid) throw new InvalidDataException($"The save is damaged. Invalid {part}.");
        }
        Require(!state.Tracks.IsDefault && !state.Signals.IsDefault, "track or signal list");
        Require(state.Industry != null, "industry");
        Require(!state.Works.IsDefault && state.Works.All(w => w is { Radius: > 0 and <= 1000, Reach: > 0 and <= 1000, Line.IsDefaultOrEmpty: false } &&
            w.Line.All(p => Math.Abs((long)p.X) <= int.MaxValue / 2 && Math.Abs((long)p.Y) <= int.MaxValue / 2 && Math.Abs((long)p.HeightMm) <= int.MaxValue / 2) &&
            // A line of any length would need any amount of memory.
            w.Line.Zip(w.Line.Skip(1)).All(p => double.Hypot(p.First.X - p.Second.X, p.First.Y - p.Second.Y) <= 1000)), "ground works");
        var railway = new Railway(state.Rules, seed, land => new(state.Rules, seed, land, state.Industry!), works: state.Works);
        Require(!state.Land.IsDefault, "land");
        for (int i = 0; i < state.Land.Length; i++)
        {
            var c = state.Land[i];
            // Row by row, each corner once. Leaves room for arithmetic with heights anywhere.
            Require((i == 0 || (state.Land[i - 1].J, state.Land[i - 1].I).CompareTo((c.J, c.I)) < 0) && Math.Abs((long)c.HeightMm) <= int.MaxValue / 2 &&
                Math.Abs((long)c.I) <= int.MaxValue / Relief.Cell && Math.Abs((long)c.J) <= int.MaxValue / Relief.Cell, $"corner {i + 1} of the land");
        }
        railway.SetLand(railway.Land.With(state.Land));
        for (int i = 0; i < state.Tracks.Length; i++)
        {
            string name = $"track {i + 1}";
            Require(state.Tracks[i]?.Path != null, name);
            var (path, start, end, startHeight, endHeight) = state.Tracks[i];
            // Leaves room for arithmetic with heights anywhere.
            Require(Math.Abs(startHeight) <= int.MaxValue && Math.Abs(endHeight) <= int.MaxValue, name);
            long before = 0;
            foreach (var bend in state.Tracks[i].Bends)
            {
                Require(bend.AtMm > before && bend.AtMm < path.LengthMm && Math.Abs(bend.HeightMm) <= int.MaxValue, name);
                before = bend.AtMm;
            }
            foreach (var (pose, joint, height) in new[] { (path.PointAt(0), start, startHeight), (path.PointAt(path.LengthMm), end, endHeight) })
            {
                if (joint is { } at)
                {
                    // A joint names the earlier track that owns the place and continues it smoothly.
                    Require(at.Track >= 0 && at.Track < i && at.AtMm >= 0 && at.AtMm <= state.Tracks[at.Track].Path.LengthMm &&
                        RailMap.Resolve(state.Tracks, at) == at, name);
                    var host = state.Tracks[at.Track].Path.PointAt(at.AtMm);
                    Require(state.Tracks[at.Track].HeightMm(at.AtMm) == height, name);
                    Require(RailCurve.Meets(pose, host) || RailCurve.Meets(pose, host.Reversed), name);
                }
                else
                {
                    // Later track never touches an open end of earlier track without joining it.
                    Require(!state.Tracks.Take(i).Any(t => t.Path.Within(pose.X, pose.Y, RailCurve.JoinTolerance) && !railway.Clear(t.HeightMm(t.Path.Nearest(pose.X, pose.Y).Mm), height)), name);
                }
            }
        }
        var joints = state.Tracks.SelectMany(t => new[] { t.Start, t.End }).OfType<TrackPoint>().ToHashSet();
        var taken = new HashSet<TrackPoint>();
        for (int i = 0; i < state.Signals.Length; i++)
        {
            var signal = state.Signals[i];
            Require(signal != null && signal.At.Track >= 0 && signal.At.Track < state.Tracks.Length && signal.At.AtMm > 0 &&
                signal.At.AtMm < state.Tracks[signal.At.Track].Path.LengthMm && Enum.IsDefined(signal.Way) &&
                Enum.IsDefined(signal.Kind) && !(signal.IsPath && signal.Way == SignalWay.Both) &&
                !joints.Contains(signal.At) && taken.Add(signal.At), $"signal {i + 1}");
        }
        railway.now = tick;
        var cells = state.Cells;
        Require(!cells.IsDefault && (state.Rules.Industry || cells.IsEmpty) && cells.Select(c => (c.X, c.Y)).Distinct().Count() == cells.Length && cells.All(c => Enum.IsDefined(c.Use) &&
            new[] { c.SpotX, c.SpotY, c.X, c.Y }.All(n => Math.Abs((long)n) <= int.MaxValue / 2)), "cells");
        railway.Cells = new(cells);
        Require(state.Brought is >= 0 and <= Industry.MostStock && state.BroughtBefore is >= 0 and <= Industry.MostStock, "energy");
        (railway.Crawling, railway.brought, railway.broughtBefore) = (state.Crawling, state.Brought, state.BroughtBefore);
        // Every checkpoint gives one card.
        int most = City.Checkpoints;
        Require(state.Cards is { Hand.IsDefault: false } cards && cards.Chosen >= 0 && cards.Chosen <= (state.Industry!.City?.Stage ?? 0) && cards.Hand.All(Enum.IsDefined) &&
            cards.Hand.Length <= most && cards.Boilers >= 0 && cards.Boilers <= most && cards.Wagons >= 0 && cards.Wagons <= most, "cards");
        railway.Cards = state.Cards!;
        Require(!state.Yards.IsDefault, "yard list");
        int last = 0;
        foreach (var yard in state.Yards)
        {
            Require(yard != null && yard.Id > last && Math.Abs(yard.X) <= int.MaxValue && Math.Abs(yard.Y) <= int.MaxValue &&
                double.IsFinite(yard.Angle) && Math.Abs(yard.HeightMm) <= int.MaxValue &&
                !yard.Stock.IsDefault && yard.Stock.Length == Industry.Resources.Length && yard.Stock.All(s => s is >= 0 and <= Industry.MostStock) &&
                yard.Bigger >= 0 && yard.Bigger <= most && yard.Farther >= 0 && yard.Farther <= most, $"yard after {last}");
            last = yard!.Id;
        }
        Require(state.NextYard > last, "yard number");
        (railway.Yards, railway.nextYard) = (state.Yards, state.NextYard);
        railway.Change(state.Tracks, state.Signals);
        var map = railway.Map;

        Require(!state.Depots.IsDefault && !state.Trains.IsDefault, "depot or train list");
        last = 0;
        foreach (var depot in state.Depots)
        {
            Require(depot != null && depot.Id > last && depot.At.Track >= 0 && depot.At.Track < state.Tracks.Length, $"depot after {last}");
            last = depot!.Id;
            Require((depot.At.AtMm == 0 || depot.At.AtMm == state.Tracks[depot.At.Track].Path.LengthMm) &&
                RailMap.Resolve(state.Tracks, depot.At) == depot.At && railway.IsOpenEnd(depot.At) &&
                railway.Depots.All(d => d.At != depot.At), $"depot {last}");
            railway.Depots = railway.Depots.Add(depot);
        }
        Require(state.NextDepot > last, "depot number");
        railway.nextDepot = state.NextDepot;

        Require(!state.Routes.IsDefault, "route list");
        last = 0;
        foreach (var route in state.Routes)
        {
            Require(route != null && route.Id > last, $"route after {last}");
            last = route!.Id;
            Require(!route.Stops.IsDefault && route.Stops.All(s => s != null && railway.YardWith(s.Yard) != null &&
                    new[] { s.Unload, s.Load }.All(g => !g.IsDefault && g.All(Enum.IsDefined) && g.Distinct().Count() == g.Length) && Enum.IsDefined(s.Leave)) &&
                WhyNotRoute(route.Stops) == null && route.Name is not { Length: 0 or > LongestName } && route.Name?.Any(char.IsControl) != true, $"route {last}");
        }
        Require(state.NextRoute > last, "route number");
        (railway.Routes, railway.nextRoute) = (state.Routes, state.NextRoute);

        last = 0;
        foreach (var saved in state.Trains)
        {
            Require(saved != null && saved.Id > last && !saved.Way.IsDefault && !saved.Cars.IsDefault && saved.Cars.Length == Industry.Resources.Length &&
                saved.Cars.All(c => c is >= 0 and <= MaxWagons) && saved.Cars.Sum() <= MaxWagons, $"train after {last}");
            last = saved!.Id;
            string name = $"train {last}";
            var train = new Train
            {
                Id = last, Engine = saved.Engine, Mode = saved.Mode, Depot = saved.Depot,
                Destination = saved.Destination, Speed = saved.SpeedUm, Front = saved.FrontUm, WaitSince = saved.WaitSince
            };
            saved.Cars.CopyTo(train.Cars);
            var route = railway.RouteWith(saved.Route);
            Require((saved.Route == null) == (route == null) && saved.Next >= 0 && saved.Next < (route?.Stops.Length ?? 1) &&
                !saved.Cargo.IsDefault && saved.Cargo.Length == train.Cargo.Length && saved.Cargo.All(c => c >= 0 && c <= MaxWagons * railway.WagonLoad), name);
            (train.RouteId, train.Route, train.Next, train.LeavesAt) = (saved.Route, route?.Stops ?? [], saved.Next, saved.LeavesAt);
            saved.Cargo.CopyTo(train.Cargo);
            Require(Industry.Resources.All(k => railway.Room(train, k) >= 0), name);
            bool running = saved.Mode == TrainMode.Running, inside = saved.Depot != null;
            Require(Enum.IsDefined(saved.Mode) && inside == saved.Way.IsEmpty &&
                saved.SpeedUm >= 0 && saved.SpeedUm <= railway.FastestUm && (saved.Engine is not { } engine || Enum.IsDefined(engine)) && saved.FrontUm >= 0 &&
                (saved.Engine != null || inside && !running) && (!running || saved.Destination != null || route != null) &&
                (saved.WaitSince is not { } since || running && saved.SpeedUm == 0 && since >= 0 && since <= tick), name);
            if (inside) Require(railway.DepotWith(saved.Depot) != null && saved.SpeedUm == 0 && saved.FrontUm == 0 && saved.LeavesAt == null &&
                saved.Mode != TrainMode.Crashed && saved.Destination != saved.Depot, name);
            else
            {
                // Whole pieces that follow each other. The last one usually ends at a decision, unless new track has joined it there.
                foreach (var part in saved.Way)
                {
                    var states = map.StatesOf(part);
                    Require(states != null, name);
                    foreach (int piece in states!)
                    {
                        Require(train.Way.Count == 0 || map.Exits(train.Way[^1].State).Contains(piece), name);
                        train.Way.Add(railway.LegOf(piece, part.Whole));
                    }
                }
                // A crossing can divide the first stretch, so that the last wagon has already left its beginning.
                long tail = train.Front - railway.LengthOf(train);
                while (train.Way.Count > 1 && train.Way[0].Length <= tail)
                {
                    (tail, train.Front) = (tail - train.Way[0].Length, train.Front - train.Way[0].Length);
                    train.Way.RemoveAt(0);
                }
                railway.Hold(train);
                Require(tail < train.Way[0].Length && (train.Front <= train.WayLength || train.EndsInDepot), name);
                Require(saved.LeavesAt is not { } leaves || saved.SpeedUm == 0 && train.Front == train.WayLength && route != null &&
                    leaves > 0 && leaves <= tick + StandsFor(route.Stops[saved.Next], state.Rules), name);
                // Only a depot can hide the end of a train.
                var origin = railway.Place(train.Way[0].Part.Track, train.Way[0].Part.FromMm);
                Require(tail >= 0 || railway.Depots.Any(d => d.At == origin), name);
            }
            railway.trains.Add(train);
        }
        Require(state.NextTrain > last, "train number");
        railway.nextTrain = state.NextTrain;
        return railway;
    }
}
