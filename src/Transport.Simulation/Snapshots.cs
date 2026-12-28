using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Saved records hold only facts that cannot be derived from the others. Adding gameplay state means adding it here.
// Blocks and connections follow from track and signals. Works are part of the natural land, and Land has only the corners that the player moved.
public sealed record RailState(RailScenario Rules, ImmutableArray<RailTrack> Tracks, ImmutableArray<RailSignal> Signals,
    ImmutableArray<Depot> Depots, int NextDepot, ImmutableArray<Yard> Yards, int NextYard, ImmutableArray<TrainState> Trains, int NextTrain,
    IndustryState Industry, ImmutableArray<Groundwork> Works, ImmutableArray<MovedCorner> Land, RiftState Rifts);

// FrontUm runs along Way. A train inside a depot has no way. WaitSince and LeavesAt are ticks. Next is a position in Route.
// Cars counts wagons by kind. RangeUm is how far the coal in the locomotive lasts.
public sealed record TrainState(int Id, EngineKind? Engine, ImmutableArray<int> Cars, long RangeUm, TrainMode Mode, int? Depot, int? Destination,
    long SpeedUm, long FrontUm, long? WaitSince, ImmutableArray<TrainLeg> Way,
    ImmutableArray<Stop> Route, int Next, long? LeavesAt, ImmutableArray<int> Cargo);

public sealed partial class Railway
{
    public RailState Capture() => new(Rules, Tracks, Signals, Depots, nextDepot, Yards, nextYard, [.. trains.Select(t => new TrainState(t.Id, t.Engine,
        [.. t.Cars], t.Range, t.Mode, t.Depot, t.Destination, t.Speed, t.Front, t.WaitSince, [.. t.Way.Select(l => l.Part)],
        t.Route, t.Next, t.LeavesAt, [.. t.Cargo]))], nextTrain, Industry.Capture(), Land.Works, [.. Land.Moved], new(Cells.All, Rifts));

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
        var railway = new Railway(state.Rules, seed, land => new(state.Rules, seed, land, state.Industry!, tick), works: state.Works);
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
        Require(state.Rifts != null && !state.Rifts.Cells.IsDefault && !state.Rifts.Rifts.IsDefault && (state.Rules.Industry || state.Rifts.Cells.IsEmpty && state.Rifts.Rifts.IsEmpty), "Rift list");
        var cells = state.Rifts!.Cells;
        Require(cells.Select(c => (c.X, c.Y)).Distinct().Count() == cells.Length && cells.All(c => Enum.IsDefined(c.Use) && Math.Abs((long)c.SpotX) <= int.MaxValue / 2 && Math.Abs((long)c.SpotY) <= int.MaxValue / 2 && Math.Abs((long)c.X) <= int.MaxValue / 2 && Math.Abs((long)c.Y) <= int.MaxValue / 2), "cells");
        foreach (var (rift, i) in state.Rifts.Rifts.Select((r, i) => (r, i)))
            Require(rift != null && rift.Id == i + 1 && Enum.IsDefined(rift.Kind) && rift.Cell >= 0 && rift.Cell < cells.Length && cells[rift.Cell].Empty &&
                state.Rifts.Rifts.Count(r => r?.Cell == rift.Cell) == 1 && (rift.Twin != null) == (rift.Kind == RiftKind.Twin) &&
                (rift.Twin is not { } twin || twin != rift.Id && state.Rifts.Rifts.FirstOrDefault(r => r?.Id == twin) is { } other && other.Twin == rift.Id && other.Station == rift.Station) &&
                (rift.Station is not { } station || state.Industry!.Actors.FirstOrDefault(a => a.Id == station)?.Kind == StationOf(rift.Kind)), $"Rift {i + 1}");
        Require(state.Rifts.Rifts.Count(r => r.Kind == RiftKind.Twin) is 0 or 2, "pair of Rifts");
        railway.SetRifts(state.Rifts);
        Require(railway.Industry.WandererFits, "Wanderer");
        Require(!state.Yards.IsDefault, "yard list");
        int last = 0;
        foreach (var yard in state.Yards)
        {
            Require(yard != null && yard.Id > last && Math.Abs(yard.X) <= int.MaxValue && Math.Abs(yard.Y) <= int.MaxValue &&
                double.IsFinite(yard.Angle) && Math.Abs(yard.HeightMm) <= int.MaxValue &&
                !yard.Stock.IsDefault && yard.Stock.Length == Industry.Resources.Length && yard.Stock.All(s => s is >= 0 and < int.MaxValue / 2), $"yard after {last}");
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

        last = 0;
        foreach (var saved in state.Trains)
        {
            Require(saved != null && saved.Id > last && !saved.Way.IsDefault && !saved.Cars.IsDefault && saved.Cars.Length == Industry.WagonKinds.Length &&
                saved.Cars.All(c => c is >= 0 and <= MaxWagons) && saved.Cars.Sum() <= MaxWagons && saved.RangeUm is >= 0 and <= FullTank, $"train after {last}");
            last = saved!.Id;
            string name = $"train {last}";
            var train = new Train
            {
                Id = last, Engine = saved.Engine, Range = saved.RangeUm, Mode = saved.Mode, Depot = saved.Depot,
                Destination = saved.Destination, Speed = saved.SpeedUm, Front = saved.FrontUm, WaitSince = saved.WaitSince
            };
            saved.Cars.CopyTo(train.Cars);
            Require(!saved.Route.IsDefault && saved.Route.Length != 1 && saved.Route.All(s => s != null && railway.YardWith(s.Yard) != null &&
                    new[] { s.Unload, s.Load }.All(g => !g.IsDefault && g.All(Enum.IsDefined) && g.Distinct().Count() == g.Length) && Enum.IsDefined(s.Leave)) &&
                saved.Next >= 0 && saved.Next < Math.Max(1, saved.Route.Length) &&
                WhyNotRoute(saved.Route) == null &&
                !saved.Cargo.IsDefault && saved.Cargo.Length == train.Cargo.Length && saved.Cargo.All(c => c is >= 0 and <= MaxWagons * Industry.WagonLoad), name);
            (train.Route, train.Next, train.LeavesAt) = (saved.Route, saved.Next, saved.LeavesAt);
            saved.Cargo.CopyTo(train.Cargo);
            Require(Industry.WagonKinds.All(k => train.Room(k) >= 0), name);
            bool running = saved.Mode == TrainMode.Running, inside = saved.Depot != null;
            Require(Enum.IsDefined(saved.Mode) && inside == saved.Way.IsEmpty &&
                saved.SpeedUm >= 0 && saved.SpeedUm <= railway.FastestUm && (saved.Engine is not { } engine || Enum.IsDefined(engine)) && saved.FrontUm >= 0 &&
                (saved.Engine != null || inside && !running) && (!running || saved.Destination != null || !saved.Route.IsEmpty) &&
                (saved.WaitSince is not { } since || running && saved.SpeedUm == 0 && since >= 0 && since <= tick), name);
            if (inside) Require(railway.DepotWith(saved.Depot) != null && saved.SpeedUm == 0 && saved.FrontUm == 0 && saved.LeavesAt == null &&
                saved.Mode != TrainMode.Crashed && saved.Destination != saved.Depot, name);
            else
            {
                // Whole pieces that follow each other. The last one usually ends at a decision, unless new track has joined it there.
                foreach (var part in saved.Way)
                {
                    int? piece = map.StateOf(part);
                    Require(piece != null && (train.Way.Count == 0 || map.Exits(train.Way[^1].State).Contains(piece.Value)), name);
                    train.Way.Add(railway.LegOf(piece!.Value));
                }
                railway.Hold(train);
                long tail = train.Front - railway.LengthOf(train);
                Require(tail < train.Way[0].Length && (train.Front <= train.WayLength || train.EndsInDepot), name);
                Require(saved.LeavesAt is not { } leaves || saved.SpeedUm == 0 && train.Front == train.WayLength && !saved.Route.IsEmpty &&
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
