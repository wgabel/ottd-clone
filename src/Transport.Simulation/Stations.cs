using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Transport.World;

namespace Transport.Simulation;

// Stands anywhere along track and holds goods of the player, in tonnes by resource. A train stops with its front here.
// It trades with the actor in reach, if there is one. Numbers are never used again.
public sealed record Station(int Id, TrackPoint At, ImmutableArray<int> Stock);

// Track between two distances along it.
public readonly record struct TrackPart(int Track, long FromMm, long ToMm);

// Steel is what the player gets back, in tonnes.
public sealed record Removal(ImmutableArray<TrackPart> Parts, string? Error, int Steel = 0)
{
    public long LengthMm => Parts.Sum(p => p.ToMm - p.FromMm);
}

public static class Names
{
    public static string Title(this ActorKind kind) => kind switch
    {
        ActorKind.CoalMine => "Coal mine", ActorKind.IronMine => "Iron mine", ActorKind.OwnFarm => "Your farm", ActorKind.ScrapPile => "Scrap pile", _ => kind.ToString()
    };
    public static string Title(this CardKind kind) => kind switch { CardKind.Equipment => "Better equipment", CardKind.Faster => "Faster trains", CardKind.Longer => "Longer trains", _ => kind.ToString() };
    public static string Effect(this CardKind kind) => kind switch
    {
        CardKind.Track => $"{Industry.TrackCard / 1000} km of track without steel", CardKind.Locomotive => "+1 locomotive",
        CardKind.Wagons => $"+{Industry.WagonCard} wagons of one kind", CardKind.Equipment => $"A place works {Industry.EquipmentPercent}% better",
        CardKind.Faster => $"All trains {Industry.FasterPercent}% faster", CardKind.Longer => "+1 wagon for every train", _ => $"A place works {Industry.PeoplePercent}% better"
    };
    public static string Name(this Resource resource) => resource.ToString().ToLowerInvariant();
}

// Stations, the removal of track, contracts and playing cards.
public sealed partial class Railway
{
    public ImmutableArray<Station> Stations { get; private set; } = [];
    private int nextStation = 1;

    private Station? StationWith(int id) => Stations.FirstOrDefault(s => s.Id == id);
    private static string NoStation(int id) => $"There is no station {id}.";

    public Station? StationNear(BuildPoint point) => Stations
        .Select(s => (Station: s, Pose: PoseAt(s.At)))
        .Select(s => (s.Station, Distance: double.Hypot(s.Pose.X - point.X, s.Pose.Y - point.Y)))
        .Where(s => s.Distance <= Rules.Snap).OrderBy(s => s.Distance).Select(s => s.Station).FirstOrDefault();

    // Where a station would stand and which actor it would serve, or why it cannot.
    public (TrackPoint? At, ActorState? Actor, string? Error) PreviewStation(BuildPoint point)
    {
        if (Nearest(point) is not { } at) return (null, null, $"No track within {Rules.Snap} m.");
        var pose = PoseAt(at);
        string? error = Stations.Any(s => s.At == at) ? "There is already a station here." :
            Signals.Any(s => s.At == at) ? "A signal stands here." :
            Map.Sides(at) != null ? "Place the station beside the junction or end of track, not on it." : Occupied(at) ? Busy : null;
        return (at, Industry.Near(pose.X, pose.Y), error);
    }

    public string? AddStation(BuildPoint point)
    {
        var (at, _, error) = PreviewStation(point);
        if (error != null) return error;
        Stations = Stations.Add(new(nextStation++, at!.Value, [.. Industry.Resources.Select(_ => 0)]));
        Change(Tracks, Signals);
        return null;
    }

    public string? RemoveStation(int id)
    {
        if (StationWith(id) is not { } station) return NoStation(id);
        if (trains.Find(t => t.Route.Any(s => s.Station == id)) is { } user) return $"Train {user.Id} stops here. Change its route first.";
        if (station.Stock.Any(t => t > 0)) return "Your goods lie here. Take them away or use them first.";
        if (Occupied(station.At)) return Busy;
        Stations = Stations.Remove(station);
        Change(Tracks, Signals);
        return null;
    }

    // Places where a track ends or other track joins it. They divide it into parts.
    private SortedSet<long> Joints(int track)
    {
        var joints = new SortedSet<long> { 0, Tracks[track].Path.LengthMm };
        foreach (var t in Tracks)
        {
            if (t.Start is { } a && a.Track == track) joints.Add(a.AtMm);
            if (t.End is { } b && b.Track == track) joints.Add(b.AtMm);
        }
        return joints;
    }

    // What would be removed and why it cannot be. One point means the part of track there, up to the nearest junction or
    // end on each side. Two points mean the stretch between them, which may run over several tracks.
    public Removal PreviewRemoval(BuildPoint point, BuildPoint? to = null)
    {
        var (parts, error, _) = to is { } end ? StretchBetween(point, end) : PartAt(point);
        bool On(TrackPoint at) => parts.Any(p => p.Track == at.Track && p.FromMm <= at.AtMm && at.AtMm <= p.ToMm);
        return new(parts, error ?? (Signals.Any(s => On(s.At)) ? "Remove the signals on this track first." :
            Stations.Any(s => On(s.At)) ? "Remove the station on this track first." :
            Depots.Any(d => On(d.At)) ? "Remove the depot on this track first." :
            Map.Pieces.Any(p => !IsFree(p.Block) && parts.Any(q => q.Track == p.Track && q.FromMm < p.ToMm && p.FromMm < q.ToMm)) ? Busy : null), parts.IsEmpty ? 0 : SteelFor(parts[0].Track, parts.Sum(p => p.ToMm - p.FromMm)));
    }

    private Removal PartAt(BuildPoint point)
    {
        TrackPoint? found = null;
        double limit = Rules.Snap;
        for (int i = 0; i < Tracks.Length; i++)
        {
            var (mm, distance) = Tracks[i].Path.Nearest(point.X, point.Y);
            if (distance > limit || found != null && distance >= limit) continue;
            (found, limit) = (new(i, mm), distance);
        }
        if (found is not { } at) return new([], $"No track within {Rules.Snap} m.");
        var joints = Joints(at.Track);
        long to = joints.First(j => j > 0 && j >= at.AtMm);
        return new([new(at.Track, joints.Last(j => j < to), to)], null);
    }

    private Removal StretchBetween(BuildPoint from, BuildPoint to)
    {
        if (Locate(from) is not { } a || Locate(to) is not { } b) return new([], $"No track within {Rules.Snap} m.");
        // A one-way signal must not send the stretch on a detour.
        var way = new[] { Map.FindRoute(a, b), Map.FindRoute(b, a) }.OfType<RailRoute>().MinBy(r => r.LengthMm);
        if (way == null) return new([], "Drag along one line of track.");
        if (way.Legs.IsEmpty) return new([], "Choose two places on the track.");
        var parts = new List<TrackPart>();
        foreach (var (track, start, end) in way.Legs.Select(l => (l.Track, Math.Min(l.FromMm, l.ToMm), Math.Max(l.FromMm, l.ToMm))).Order())
        {
            if (parts.Count > 0 && parts[^1] is var last && last.Track == track && start <= last.ToMm) parts[^1] = last with { ToMm = Math.Max(last.ToMm, end) };
            else parts.Add(new(track, start, end));
        }
        long least = Rules.MinTrack * 1000L;
        string? error = null;
        foreach (var part in parts)
        {
            var joints = Joints(part.Track);
            foreach (long cut in new[] { part.FromMm, part.ToMm })
            {
                if (joints.Contains(cut)) continue;
                long rest = cut == part.FromMm ? cut - joints.Last(j => j < cut) : joints.First(j => j > cut) - cut;
                var p = PoseAt(new(part.Track, cut));
                error ??= way.LengthMm < least ? $"Remove at least {Rules.MinTrack} m" :
                    rest < least ? $"At least {Rules.MinTrack} m of track must remain up to the next junction or end" :
                    Tracks.Where((_, i) => i != part.Track).Any(t => t.Path.Within(p.X, p.Y, 1)) ? "Other track lies here. Cut farther from the junction" : null;
            }
        }
        return new([.. parts], error);
    }

    // What remains of a cut track stays in its place in the list, so joints still name earlier track.
    public string? RemoveTrack(BuildPoint point, BuildPoint? to = null)
    {
        var (parts, error, _) = PreviewRemoval(point, to);
        if (error != null) return error;
        ReturnTrack(parts[0].Track, parts.Sum(p => p.ToMm - p.FromMm));
        var (tracks, signals) = (Tracks, Signals);
        // The last part goes first. The numbers and distances of the others stay valid.
        foreach (var part in parts.Reverse()) (tracks, signals) = Cut(tracks, signals, part);
        Change(tracks, signals);
        return null;
    }

    private (ImmutableArray<RailTrack>, ImmutableArray<RailSignal>) Cut(ImmutableArray<RailTrack> old, ImmutableArray<RailSignal> signals, TrackPart gone)
    {
        var (cut, from, to) = gone;
        bool before = from > 0, after = to < old[cut].Path.LengthMm;
        int second = cut + (before ? 1 : 0), shift = second + (after ? 1 : 0) - cut - 1;
        // Where a place is now, or null if its track is gone.
        TrackPoint? Moved(TrackPoint at) => at.Track < cut ? at : at.Track > cut ? at with { Track = at.Track + shift } :
            before && at.AtMm <= from ? at : after && at.AtMm >= to ? new(second, at.AtMm - to) : null;
        TrackPoint Kept(TrackPoint at) => Moved(at) ?? throw new InvalidOperationException("Something stands on removed track.");

        var tracks = ImmutableArray.CreateBuilder<RailTrack>();
        // The first later track at a place takes it over. The others join that one.
        var heirs = new Dictionary<TrackPoint, TrackPoint>();
        TrackPoint? Joint(TrackPoint? joint, long self)
        {
            if (joint is not { } at) return null;
            if ((Moved(at) ?? (heirs.TryGetValue(at, out var heir) ? heir : null)) is { } place) return place;
            heirs.Add(at, new(tracks.Count, self));
            return null;
        }
        // Joined ends follow the height of their host, which rounding can move by a millimetre.
        void Add(RailTrack t)
        {
            var (start, end) = (Joint(t.Start, 0), Joint(t.End, t.Path.LengthMm));
            tracks.Add(t with
            {
                Start = start, End = end, StartHeightMm = start is { } a ? tracks[a.Track].HeightMm(a.AtMm) : t.StartHeightMm,
                EndHeightMm = end is { } b ? tracks[b.Track].HeightMm(b.AtMm) : t.EndHeightMm
            });
        }
        for (int i = 0; i < old.Length; i++)
        {
            var t = old[i];
            if (i != cut) { Add(t); continue; }
            if (before) Add(t with { Path = t.Path.Part(0, from), End = null, EndHeightMm = t.HeightMm(from) });
            if (after) Add(t with { Path = t.Path.Part(to, t.Path.LengthMm), Start = null, StartHeightMm = t.HeightMm(to) });
        }
        Depots = [.. Depots.Select(d => d with { At = Kept(d.At) })];
        Stations = [.. Stations.Select(s => s with { At = Kept(s.At) })];
        foreach (var t in trains)
            foreach (ref var leg in CollectionsMarshal.AsSpan(t.Way))
            {
                var (track, start, end) = leg.Part;
                leg = leg with { Part = new(Kept(new(track, start)).Track, Kept(new(track, start)).AtMm, Kept(new(track, end)).AtMm) };
            }
        return (tracks.ToImmutable(), [.. signals.Select(s => s with { At = Kept(s.At) })]);
    }

    public string? TakeCard(int card) => Industry.Take(card);
    public string? AcceptContract(int id) => Industry.Accept(id);
    public string? PlayCardOnDepot(int card, int depot, WagonKind? wagons = null) => DepotWith(depot) == null ? NoDepot(depot) : Industry.PlayOnDepot(card, wagons);
    public string? PlayCardOnActor(int card, int actor) => Industry.PlayOnActor(card, actor);
}
