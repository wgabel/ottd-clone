using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Saved records hold only facts that cannot be derived from the others. Adding gameplay state means adding it here.
// Blocks and connections follow from track and signals.
public sealed record RailState(RailScenario Rules, ImmutableArray<RailTrack> Tracks, ImmutableArray<RailSignal> Signals,
    ImmutableArray<Depot> Depots, int NextDepot, ImmutableArray<Station> Stations, int NextStation, ImmutableArray<TrainState> Trains, int NextTrain,
    IndustryState Industry);

// FrontUm runs along Way. A train inside a depot has no way. WaitSince and LeavesAt are ticks. Next is a position in Route.
// Cars counts wagons by kind. RangeUm is how far the coal in the locomotive lasts.
public sealed record TrainState(int Id, bool Locomotive, ImmutableArray<int> Cars, long RangeUm, TrainMode Mode, int? Depot, int? Destination,
    long SpeedUm, long FrontUm, long? WaitSince, ImmutableArray<TrainLeg> Way,
    ImmutableArray<Stop> Route, int Next, long? LeavesAt, ImmutableArray<int> Cargo);

public sealed partial class Railway
{
    public RailState Capture() => new(Rules, Tracks, Signals, Depots, nextDepot, Stations, nextStation, [.. trains.Select(t => new TrainState(t.Id, t.Locomotive,
        [.. t.Cars], t.Range, t.Mode, t.Depot, t.Destination, t.Speed, t.Front, t.WaitSince, [.. t.Way.Select(l => l.Part)],
        t.Route, t.Next, t.LeavesAt, [.. t.Cargo]))], nextTrain, Industry.Capture());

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
        var railway = new Railway(state.Rules, seed, _ => new(state.Rules, seed, state.Industry!, tick));
        for (int i = 0; i < state.Tracks.Length; i++)
        {
            string name = $"track {i + 1}";
            Require(state.Tracks[i]?.Path != null, name);
            var (path, start, end, startHeight, endHeight) = state.Tracks[i];
            // Leaves room for arithmetic with heights anywhere.
            Require(Math.Abs(startHeight) <= int.MaxValue && Math.Abs(endHeight) <= int.MaxValue, name);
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
                    Require(!state.Tracks.Take(i).Any(t => t.Path.Within(pose.X, pose.Y, RailCurve.JoinTolerance)), name);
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
                !joints.Contains(signal.At) && taken.Add(signal.At), $"signal {i + 1}");
        }
        railway.now = tick;
        Require(!state.Stations.IsDefault, "station list");
        int last = 0;
        foreach (var station in state.Stations)
        {
            Require(station != null && station.Id > last && station.At.Track >= 0 && station.At.Track < state.Tracks.Length &&
                station.At.AtMm > 0 && station.At.AtMm < state.Tracks[station.At.Track].Path.LengthMm && !joints.Contains(station.At) &&
                taken.Add(station.At) &&
                !station.Stock.IsDefault && station.Stock.Length == Industry.Resources.Length && station.Stock.All(s => s is >= 0 and < int.MaxValue / 2), $"station after {last}");
            last = station!.Id;
        }
        Require(state.NextStation > last, "station number");
        (railway.Stations, railway.nextStation) = (state.Stations, state.NextStation);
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

        last = 0;
        foreach (var saved in state.Trains)
        {
            Require(saved != null && saved.Id > last && !saved.Way.IsDefault && !saved.Cars.IsDefault && saved.Cars.Length == Industry.WagonKinds.Length &&
                saved.Cars.All(c => c is >= 0 and <= MaxWagons) && saved.Cars.Sum() <= MaxWagons && saved.RangeUm is >= 0 and <= FullTank, $"train after {last}");
            last = saved!.Id;
            string name = $"train {last}";
            var train = new Train
            {
                Id = last, Locomotive = saved.Locomotive, Range = saved.RangeUm, Mode = saved.Mode, Depot = saved.Depot,
                Destination = saved.Destination, Speed = saved.SpeedUm, Front = saved.FrontUm, WaitSince = saved.WaitSince
            };
            saved.Cars.CopyTo(train.Cars);
            Require(!saved.Route.IsDefault && saved.Route.Length != 1 && saved.Route.All(s => s != null && railway.StationWith(s.Station) != null &&
                    new[] { s.Unload, s.Load }.All(g => !g.IsDefault && g.All(Enum.IsDefined) && g.Distinct().Count() == g.Length) && Enum.IsDefined(s.Leave)) &&
                saved.Next >= 0 && saved.Next < Math.Max(1, saved.Route.Length) &&
                WhyNotRoute(saved.Route) == null &&
                !saved.Cargo.IsDefault && saved.Cargo.Length == train.Cargo.Length && saved.Cargo.All(c => c is >= 0 and <= MaxWagons * Industry.WagonLoad), name);
            (train.Route, train.Next, train.LeavesAt) = (saved.Route, saved.Next, saved.LeavesAt);
            saved.Cargo.CopyTo(train.Cargo);
            Require(Industry.WagonKinds.All(k => train.Room(k) >= 0), name);
            bool running = saved.Mode == TrainMode.Running, inside = saved.Depot != null;
            Require(Enum.IsDefined(saved.Mode) && inside == saved.Way.IsEmpty &&
                saved.SpeedUm >= 0 && saved.SpeedUm <= railway.TopSpeedUm && saved.FrontUm >= 0 &&
                (saved.Locomotive || inside && !running) && (!running || saved.Destination != null || !saved.Route.IsEmpty) &&
                (saved.WaitSince is not { } since || running && saved.SpeedUm == 0 && since >= 0 && since <= tick), name);
            if (inside) Require(railway.DepotWith(saved.Depot) != null && saved.SpeedUm == 0 && saved.FrontUm == 0 && saved.LeavesAt == null &&
                saved.Mode != TrainMode.Crashed && saved.Destination != saved.Depot, name);
            else
            {
                // Whole pieces that follow each other, up to a decision.
                foreach (var part in saved.Way)
                {
                    int? piece = map.StateOf(part);
                    Require(piece != null && (train.Way.Count == 0 || map.Exits(train.Way[^1].State).Contains(piece.Value)), name);
                    train.Way.Add(railway.LegOf(piece!.Value));
                }
                Require(map.AheadOf(train.Way[^1].State) != Ahead.Through || railway.Stations.Any(s => s.At == railway.EndOf(train)), name);
                railway.Hold(train);
                long tail = train.Front - railway.LengthOf(train);
                Require(tail < train.Way[0].Length && (train.Front <= train.WayLength || train.EndsInDepot), name);
                Require(saved.LeavesAt is not { } leaves || saved.SpeedUm == 0 && train.Front == train.WayLength && railway.StopsAhead(train) &&
                    leaves > 0 && leaves <= tick + StandsFor(saved.Route[saved.Next], state.Rules), name);
                // Only a depot can hide the end of a train.
                var origin = railway.Place(saved.Way[0].Track, saved.Way[0].FromMm);
                Require(tail >= 0 || railway.Depots.Any(d => d.At == origin), name);
            }
            railway.trains.Add(train);
        }
        Require(state.NextTrain > last, "train number");
        railway.nextTrain = state.NextTrain;
        return railway;
    }
}
