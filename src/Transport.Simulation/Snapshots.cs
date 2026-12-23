using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Saved records hold only facts that cannot be derived from the others. Adding gameplay state means adding it here.
// Track numbers are zero-based positions in Paths.
public sealed record RailState(RailScenario Rules, ImmutableArray<RailPath> Paths, ImmutableArray<LinkState> Links,
    ImmutableArray<JunctionState> Junctions, int SelectedRoute);

// Chain is the first segment of a connected line. Reverse marks segments that extend its initial end.
public readonly record struct LinkState(int Chain, bool Reverse);

// Track is the first segment of a branch or a whole loop that leaves Host at OffsetMm. Loops also rejoin it.
public readonly record struct JunctionState(int Track, int Host, long OffsetMm, bool Backward, long? RejoinMm);

public sealed record TrafficState(int LastId, ImmutableArray<TrainRecord> Trains);

// Track is the first segment of the train's main line or branch. Since is the due tick or the start of a wait, depending on State.
// Reserved track follows from position, direction and next stop.
public readonly record struct TrainRecord(int Id, int Track, TrainState State, bool ToEnd, int Stop, long CentreMm,
    long Since, int Delay, int Trips);

public sealed partial class TrackBuilder
{
    public (RailState Tracks, TrafficState Traffic) Capture() =>
        (new(Rules, Paths, [.. links.Select(l => new LinkState(l.Chain, l.Reverse))],
            [.. junctions.OrderBy(j => j.Key).Select(j => new JunctionState(j.Key, j.Value.Host, j.Value.OffsetMm, j.Value.Backward, j.Value.RejoinMm))],
            RouteNumber),
         Traffic.Capture());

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
        int count = state.Paths.Length;
        Require(state.Links.Length == count, "track links");
        Require(state.Junctions.Select(j => j.Track).Distinct().Count() == state.Junctions.Length, "junction list");
        foreach (var j in state.Junctions)
            Require(j.Track > 0 && j.Track < count, $"junction on track {j.Track + 1L}");
        var saves = state.Junctions.ToDictionary(j => j.Track);
        for (int i = 0; i < count; i++)
        {
            string name = $"track {i + 1}";
            var (path, link) = (state.Paths[i], state.Links[i]);
            Require(path != null && link.Chain >= 0 && link.Chain <= i, name);
            var start = path!.PointAt(0);
            bool junction = saves.TryGetValue(i, out var j);
            Require(path.Spans.Length == (junction && j.RejoinMm.HasValue ? 5 : 1), name);
            if (link.Chain != i)
            {
                // An extension starts at an open end of an earlier segment of its line.
                Require(!junction && state.Links[link.Chain].Chain == link.Chain &&
                    !(saves.TryGetValue(link.Chain, out var loop) && loop.RejoinMm.HasValue), name);
                Require(Enumerable.Range(link.Chain, i - link.Chain).Any(k => state.Links[k].Chain == link.Chain &&
                    (Near(state.Paths[k].PointAt(0), start) || Near(state.Paths[k].PointAt(state.Paths[k].LengthMm), start))), name);
            }
            else if (junction)
            {
                Require(j.Host >= 0 && j.Host < i && !saves.ContainsKey(state.Links[j.Host].Chain), name);
                var host = state.Paths[j.Host];
                Require(host.Spans[0].Curvature == 0 && j.OffsetMm > 0 && j.OffsetMm < host.LengthMm && Near(host.PointAt(j.OffsetMm), start), name);
                if (j.RejoinMm is long rejoin)
                    Require(rejoin > j.OffsetMm && rejoin < host.LengthMm && rejoin - j.OffsetMm > path.Spans[2].LengthMm && !j.Backward &&
                        Near(host.PointAt(rejoin), path.PointAt(path.LengthMm)) &&
                        !state.Junctions.Any(o => o.Track < i && o.Host == j.Host && o.RejoinMm.HasValue), name);
                builder.junctions.Add(i, new(j.Host, j.OffsetMm, j.Backward, j.RejoinMm));
            }
            else
            {
                // A separate line never touches earlier track, so this one has lost its turnout.
                Require(!state.Paths.Take(i).Any(p => p.Within(start.X, start.Y, 0.01)), name);
            }
            if (link.Chain == i)
            {
                Require(!link.Reverse, name);
                builder.roots.Add(i);
            }
            builder.links.Add((link.Chain, link.Reverse));
        }
        builder.Paths = state.Paths;
        Require(count == 0 ? state.SelectedRoute == 0 : state.SelectedRoute >= 1 && state.SelectedRoute <= builder.RouteCount, "selected route");
        if (count > 0) builder.SelectRoute(builder.roots[state.SelectedRoute - 1]);
        builder.Traffic.Restore(traffic, tick, Require);
        return builder;

        static bool Near(RailPose a, RailPose b) => double.Hypot(a.X - b.X, a.Y - b.Y) < 0.01;
    }
}

public sealed partial class TrackBuilder
{
    // Main line of a track that trains can be assigned to, or null for loops, extensions and unknown numbers.
    internal int? TrainChain(int track)
    {
        if (!roots.Contains(track) || junctions.TryGetValue(track, out var j) && j.RejoinMm.HasValue) return null;
        return MainChain(track);
    }
}

public sealed partial class RailTraffic
{
    internal TrafficState Capture() => new(lastId, [.. trains.Select(t => new TrainRecord(
        t.Id, t.Route.Root, t.State, t.ToEnd, t.Stop, t.Centre, t.Since, t.Delay, t.Trips))]);

    internal void Restore(TrafficState state, long tick, Action<bool, string> require)
    {
        Tick = tick;
        foreach (var saved in state.Trains)
        {
            string name = $"train {saved.Id}";
            require(saved.Id > lastId && saved.Id <= state.LastId && saved.Delay >= 0 && saved.Trips >= 0 && tick <= long.MaxValue / 2, name);
            lastId = saved.Id;
            require(builder.TrainChain(saved.Track) is int, name);
            int chain = builder.TrainChain(saved.Track)!.Value;
            var network = networks.Find(n => n.Chain == chain);
            if (network == null) networks.Add(network = builder.CompileNetwork(chain));
            var route = network.Routes.First(r => r.Root == saved.Track);
            require(route.Outward.Path.LengthMm >= builder.Rules.MinimumRouteMm && Refusal(network, route) == null &&
                saved.Stop >= 0 && saved.Stop <= route.LastStop, name);
            var train = new Train
            {
                Id = saved.Id, Network = network, Route = route, Delay = saved.Delay, ToEnd = saved.ToEnd,
                State = saved.State, Stop = saved.Stop, Centre = saved.CentreMm, Since = saved.Since, Trips = saved.Trips
            };
            var stops = train.Passage.Stops;
            bool atTerminal = saved.Stop == (saved.ToEnd ? route.LastStop : 0);
            long due = saved.State == TrainState.Stopped ? tick + builder.Rules.DwellTicks + saved.Delay : tick;
            int previous = saved.Stop - (saved.ToEnd ? 1 : -1);
            require(saved.State switch
            {
                TrainState.Queued => atTerminal && saved.CentreMm == 0 && saved.Since <= due,
                TrainState.Stopped => atTerminal && saved.CentreMm == stops[saved.Stop] && saved.Since > tick && saved.Since <= due,
                TrainState.Waiting => !atTerminal && saved.CentreMm == stops[saved.Stop] && saved.Since <= due,
                TrainState.Moving => previous >= 0 && previous <= route.LastStop && saved.CentreMm != stops[saved.Stop] &&
                    saved.CentreMm >= Math.Min(stops[previous], stops[saved.Stop]) && saved.CentreMm <= Math.Max(stops[previous], stops[saved.Stop]),
                _ => false
            }, name);
            trains.Add(train);
            if (train.State == TrainState.Queued) continue;
            train.Target = stops[train.Stop];
            train.Origin = train.State == TrainState.Moving ? stops[previous] : train.Centre;
            int other = Obstacle(train, train.Centre, train.Target);
            require(other < 0, $"trains, {(other < 0 ? 0 : network.Holders[other])} and {train.Id} hold the same track");
            Hold(train);
        }
        require(state.LastId >= lastId, "last train number");
        lastId = state.LastId;
    }
}
