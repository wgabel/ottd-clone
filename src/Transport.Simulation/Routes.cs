using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Routes are pairs of open ends that a train can run between. New trains and orders use the selected one.
public sealed partial class TrackBuilder
{
    private ImmutableArray<(TrackEnd From, TrackEnd To)>? routes;
    private (TrackEnd From, TrackEnd To)? selected;

    public ImmutableArray<(TrackEnd From, TrackEnd To)> Routes => routes ??= [.. network.Routes()];
    public int RouteCount => Routes.Length;
    // Counts from 1. Zero without a selection.
    public int RouteNumber => selected is { } route ? Routes.IndexOf(route) + 1 : 0;
    public RailPath? SelectedRoute { get; private set; }
    public long LatestLengthMm => SelectedRoute?.LengthMm ?? 0;

    public RailPath RoutePath(int number) => PathOf(Routes[number - 1]);

    private RailPath PathOf((TrackEnd From, TrackEnd To) route) =>
        RailPath.Join(network.Route(route.From, route.To, 0)!.Value.SelectMany(l => network.Segment(l.Track).Path.Slice(l.FromMm, l.ToMm)));

    private void Select((TrackEnd From, TrackEnd To)? route) => (selected, SelectedRoute) = (route, route is { } r ? PathOf(r) : null);

    public bool ChooseRoute(int number)
    {
        if (number < 1 || number > RouteCount) return false;
        Select(Routes[number - 1]);
        return true;
    }

    public bool CycleRoute() => RouteCount >= 2 && ChooseRoute(RouteNumber % RouteCount + 1);

    // After an edit, selects a route over the given track, or any route in its network. Keeps the selection if it fits.
    private void SelectThrough(int track)
    {
        if (!network.Has(track)) { Select(null); return; }
        var near = network.Routes(network.Component(track)).ToArray();
        bool Uses((TrackEnd From, TrackEnd To) r) => network.Route(r.From, r.To, 0)!.Value.Any(l => l.Track == track) ||
            network.Route(r.To, r.From, 0)!.Value.Any(l => l.Track == track);
        if (selected is { } old && near.Contains(old) && Uses(old)) { Select(old); return; }
        foreach (var route in near)
            if (Uses(route)) { Select(route); return; }
        Select(near.Length > 0 ? near[0] : null);
    }

    // Returns an explanation if the train was not added.
    public string? AddTrain(bool atEnd, int delay = 0) => selected is not { } route ? "Build and select a line first." :
        atEnd ? Traffic.Add(route.To, route.From, delay) : Traffic.Add(route.From, route.To, delay);

    public string? AssignTrain(int id) => selected is not { } route ? "Build and select a line first." : Traffic.Assign(id, route.From, route.To);

    // Removes every train on track that connects to the selected route. Returns their number.
    public int ClearSelected() => selected is not { } route ? 0 : Traffic.RemoveNear(route.From.Track);
}
