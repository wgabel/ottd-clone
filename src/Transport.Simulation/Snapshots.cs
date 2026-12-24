using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Saved records hold only facts that cannot be derived from the others. Adding gameplay state means adding it here.
// The selected route names its two ends.
public sealed record RailState(RailScenario Rules, int LastTrack, ImmutableArray<TrackSegment> Tracks, TrackEnd? RouteFrom, TrackEnd? RouteTo);

public sealed record TrafficState(int LastId, ImmutableArray<TrainRecord> Trains);

// Legs are the current journey. Centre and Target are distances along it. Since is the end of a pause or the start of a
// wait, depending on State. Reserved track and stopping places follow from the journey.
public readonly record struct TrainRecord(int Id, TrackEnd A, TrackEnd B, bool ToB, bool Backward, TrainState State,
    ImmutableArray<Leg> Legs, long CentreMm, long TargetMm, long Since, int Delay, int Trips);

public sealed partial class TrackBuilder
{
    public (RailState Tracks, TrafficState Traffic) Capture() =>
        (new(Rules, lastTrack, Segments, selected?.From, selected?.To), Traffic.Capture());

    // Rebuilds the exact network. Placement rules are not applied again, so changing them never invalidates a saved line.
    // Checks only what the simulation relies on and reports the damaged part.
    public static TrackBuilder Restore((RailState Tracks, TrafficState Traffic) saved, long tick)
    {
        var (state, traffic) = saved;
        static void Require(bool valid, string part)
        {
            if (!valid) throw new InvalidDataException($"The save is damaged. Invalid {part}.");
        }
        Require(tick >= 0, "clock");
        var builder = new TrackBuilder(state.Rules);
        var earlier = new Dictionary<int, TrackSegment>();
        var joined = new HashSet<TrackEnd>();
        var switches = new HashSet<(int, long)>();
        foreach (var track in state.Tracks)
        {
            string name = $"track {track?.Id}";
            Require(track != null && track.Path != null && track.Id > builder.lastTrack && track.Id <= state.LastTrack, name);
            builder.lastTrack = track!.Id;
            foreach (bool atEnd in new[] { false, true })
            {
                if (track.Link(atEnd) is not { } link) continue;
                Require(earlier.TryGetValue(link.Track, out var hostTrack) && link.LeadMm >= 0 && link.HostLeadMm >= 0, name);
                var host = hostTrack!.Path;
                var tip = track.Path!.PointAt(atEnd ? track.Path.LengthMm : 0);
                if (link.IsSwitch)
                    Require(host.Spans.Length == 1 && host.Spans[0].Curvature == 0 && link.AtMm > 0 && link.AtMm < host.LengthMm && switches.Add((link.Track, link.AtMm)), name);
                else
                    Require((link.AtMm == 0 || link.AtMm == host.LengthMm) && joined.Add(new(link.Track, link.AtMm > 0)) &&
                        hostTrack.Link(link.AtMm > 0) == null, name);
                var at = host.PointAt(link.AtMm);
                Require(double.Hypot(at.X - tip.X, at.Y - tip.Y) < 0.01, name);
            }
            earlier.Add(track.Id, track);
        }
        builder.lastTrack = state.LastTrack;
        Require(state.LastTrack >= 0, "last track number");
        builder.Commit(state.Tracks);
        if (state.RouteFrom is { } from && state.RouteTo is { } to)
        {
            Require(builder.Routes.Contains((from, to)), "selected route");
            builder.Select((from, to));
        }
        else Require(state.RouteFrom == null && state.RouteTo == null, "selected route");
        builder.Traffic.Restore(traffic, tick, Require);
        return builder;
    }
}

public sealed partial class RailTraffic
{
    internal TrafficState Capture() => new(lastId, [.. trains.Select(t => new TrainRecord(t.Id, t.A, t.B, t.ToB, t.Backward, t.State,
        t.Plan.Legs, t.Centre, t.Target, t.Since, t.Delay, t.Trips))]);

    internal void Restore(TrafficState state, long tick, Action<bool, string> require)
    {
        Tick = tick;
        foreach (var saved in state.Trains)
        {
            string name = $"train {saved.Id}";
            require(saved.Id > lastId && saved.Id <= state.LastId && saved.Delay >= 0 && saved.Trips >= 0 && tick <= long.MaxValue / 2, name);
            lastId = saved.Id;
            require(!saved.Legs.IsDefaultOrEmpty && saved.Legs.All(l => network.Has(l.Track) && l.FromMm != l.ToMm &&
                Math.Min(l.FromMm, l.ToMm) >= 0 && Math.Max(l.FromMm, l.ToMm) <= network.Segment(l.Track).Path.LengthMm), name);
            for (int i = 1; i < saved.Legs.Length; i++) require(network.Connected(saved.Legs[i - 1], saved.Legs[i]), name);
            var plan = new TrainPlan(network, saved.Legs, saved.ToB ? saved.B : saved.A, Half);
            require(saved.CentreMm >= Half && saved.CentreMm <= saved.TargetMm && saved.TargetMm <= plan.LengthMm - Half &&
                (saved.State == TrainState.Moving || saved.CentreMm == saved.TargetMm), name);
            require(saved.State switch
            {
                TrainState.Stopped => saved.Since > tick && saved.Since <= tick + rules.DwellTicks + saved.Delay,
                _ => saved.Since <= tick
            }, name);
            var train = new Train
            {
                Id = saved.Id, A = saved.A, B = saved.B, ToB = saved.ToB, Backward = saved.Backward, State = saved.State, Plan = plan,
                Centre = saved.CentreMm, Target = saved.TargetMm, Since = saved.Since, Delay = saved.Delay, Trips = saved.Trips
            };
            Settle(train);
            int other = Obstacle(train, train.Centre, train.Target);
            require(other < 0, $"trains, {(other < 0 ? 0 : holders[other])} and {train.Id} hold the same track");
            trains.Add(train);
            Hold(train);
        }
        require(state.LastId >= lastId, "last train number");
        lastId = state.LastId;
    }
}
