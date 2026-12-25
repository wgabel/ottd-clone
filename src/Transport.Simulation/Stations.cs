using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Transport.World;

namespace Transport.Simulation;

// Stands anywhere along track within reach of an actor. A train stops with its front here. Numbers are never used again.
public sealed record Station(int Id, TrackPoint At, int Actor);

public static class Names
{
    public static string Title(this ActorKind kind) => kind switch
    {
        ActorKind.CoalMine => "Coal mine", ActorKind.IronMine => "Iron mine", ActorKind.Steelworks => "Steelworks", _ => "City"
    };
    public static string Title(this CardKind kind) => kind switch
    {
        CardKind.Track => "Track", CardKind.Locomotive => "Locomotive", CardKind.Wagons => "Wagons", _ => "Better equipment"
    };
    public static string Effect(this CardKind kind) => kind switch
    {
        CardKind.Track => $"+{Industry.TrackCard / 1000} km of track", CardKind.Locomotive => "+1 locomotive",
        CardKind.Wagons => $"+{Industry.WagonCard} wagons", _ => $"An actor makes {Industry.UpgradePercent}% more"
    };
}

// Stations, the player's supplies, the removal of any track and playing cards.
public sealed partial class Railway
{
    public ImmutableArray<Station> Stations { get; private set; } = [];
    private int nextStation = 1;

    private Station? StationWith(int id) => Stations.FirstOrDefault(s => s.Id == id);
    private static string NoStation(int id) => $"There is no station {id}.";

    // What is left of the player's supplies. Null means that there is no limit.
    public long? TrackLeftMm => Industry.TrackMetres * 1000L - Tracks.Sum(t => t.Path.LengthMm);
    public int? LocomotivesLeft => Industry.Locomotives - trains.Count(t => t.Locomotive);
    public int? WagonsLeft => Industry.Wagons - trains.Sum(t => t.Wagons);

    public Station? StationNear(BuildPoint point) => Stations
        .Select(s => (Station: s, Pose: PoseAt(s.At)))
        .Select(s => (s.Station, Distance: double.Hypot(s.Pose.X - point.X, s.Pose.Y - point.Y)))
        .Where(s => s.Distance <= Rules.Snap).OrderBy(s => s.Distance).Select(s => s.Station).FirstOrDefault();

    // Where a station would stand and which actor it would serve, or why it cannot.
    public (TrackPoint? At, ActorState? Actor, string? Error) PreviewStation(BuildPoint point)
    {
        if (Nearest(point) is not { } at) return (null, null, $"No track within {Rules.Snap} m.");
        var pose = PoseAt(at);
        var actor = Industry.Near(pose.X, pose.Y);
        string? error = Stations.Any(s => s.At == at) ? "There is already a station here." :
            Signals.Any(s => s.At == at) ? "A signal stands here." :
            Map.Sides(at) != null ? "Place the station beside the junction or end of track, not on it." :
            actor == null ? $"No actor within {Industry.Reach} m." : Occupied(at) ? Busy : null;
        return (at, actor, error);
    }

    public string? AddStation(BuildPoint point)
    {
        var (at, actor, error) = PreviewStation(point);
        if (error != null) return error;
        Stations = Stations.Add(new(nextStation++, at!.Value, actor!.Id));
        Change(Tracks, Signals);
        return null;
    }

    public string? RemoveStation(int id)
    {
        if (StationWith(id) is not { } station) return NoStation(id);
        if (trains.Find(t => t.Route.Contains(id)) is { } user) return $"Train {user.Id} stops here. Change its route first.";
        if (Occupied(station.At)) return Busy;
        Stations = Stations.Remove(station);
        Change(Tracks, Signals);
        return null;
    }

    // The track that a chosen point refers to, or why it cannot be removed.
    public (int? Track, string? Error) PreviewRemoval(BuildPoint point)
    {
        int? found = null;
        double limit = Rules.Snap;
        for (int i = 0; i < Tracks.Length; i++)
        {
            double distance = Tracks[i].Path.Nearest(point.X, point.Y).Distance;
            if (distance > limit || found != null && distance >= limit) continue;
            (found, limit) = (i, distance);
        }
        if (found is not { } track) return (null, $"No track within {Rules.Snap} m.");
        return (track, Signals.Any(s => s.At.Track == track) ? "Remove the signals on this track first." :
            Stations.Any(s => s.At.Track == track) ? "Remove the station on this track first." :
            Depots.Any(d => d.At.Track == track) ? "Remove the depot on this track first." :
            Map.Pieces.Any(p => p.Track == track && !IsFree(p.Block)) ? Busy : null);
    }

    // Removes one track wherever it lies. Track that joined it stays, and what met at one place still meets there.
    public string? RemoveTrack(BuildPoint point)
    {
        var (found, error) = PreviewRemoval(point);
        if (error != null) return error;
        int gone = found!.Value;
        int Shift(int track) => track > gone ? track - 1 : track;
        TrackPoint Move(TrackPoint at) => at with { Track = Shift(at.Track) };
        // The first later track at a place takes it over. The others join that one.
        var heirs = new Dictionary<TrackPoint, TrackPoint>();
        TrackPoint? Joint(TrackPoint? joint, TrackPoint self)
        {
            if (joint is not { } at) return null;
            if (at.Track != gone) return Move(at);
            if (heirs.TryGetValue(at, out var heir)) return heir;
            heirs.Add(at, self);
            return null;
        }
        var tracks = ImmutableArray.CreateBuilder<RailTrack>();
        for (int i = 0; i < Tracks.Length; i++)
            if (i != gone)
            {
                var track = Tracks[i];
                tracks.Add(track with { Start = Joint(track.Start, new(tracks.Count, 0)), End = Joint(track.End, new(tracks.Count, track.Path.LengthMm)) });
            }
        Depots = [.. Depots.Select(d => d with { At = Move(d.At) })];
        Stations = [.. Stations.Select(s => s with { At = Move(s.At) })];
        foreach (var t in trains)
            foreach (ref var leg in CollectionsMarshal.AsSpan(t.Way)) leg = leg with { Part = leg.Part with { Track = Shift(leg.Part.Track) } };
        Change(tracks.ToImmutable(), [.. Signals.Select(s => s with { At = Move(s.At) })]);
        return null;
    }

    public string? TakeCard(int card) => Industry.Take(card);
    public string? PlayCardOnDepot(int card, int depot) => DepotWith(depot) == null ? NoDepot(depot) : Industry.PlayOnDepot(card);
    public string? PlayCardOnActor(int card, int actor) => Industry.PlayOnActor(card, actor);
}
