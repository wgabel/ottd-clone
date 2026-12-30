using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Transport.Persistence;
using Transport.Simulation;

// The window of a route: its numbers, the graph of its slopes and its stops, one below the other.
internal partial class Inspector
{
    public int? Route { get; private set; }
    // A route that does not exist before the player saves its stops, and the train that will get it.
    private bool drafting;
    private int? draftFor;
    // The new name, as long as the player writes it.
    private string? naming;
    private RouteGraph? graph;
    // The way of the route. It is found again only after track, depots or stops have changed. Found counts how often.
    private (RailMap Map, ImmutableArray<Depot> Depots, ImmutableArray<Stop> Stops, RouteProfile Profile)? round;
    private int found;

    // The place on the map that the player points at in the graph.
    public TrackPoint? Pointed => graph != null && IsInstanceValid(graph) && Visible ? graph.Pointed : null;
    // Raised by a click on the graph.
    public event Action<TrackPoint>? PlaceWanted;

    // Lets the player choose the stops of a new route.
    public void Draft(int? train = null)
    {
        Choose(new Chosen());
        (drafting, draftFor, PicksYards) = (true, train, true);
    }

    private void DisplayRoute(IReadOnlyList<TrainView> trains)
    {
        var shown = Route is { } id ? railway.RouteWith(id) : null;
        if (shown == null && !drafting) { Choose(null, null); return; }
        var stops = StopNames();
        plan.RemoveAll(s => stops.All(o => o.Id != s.Yard));
        if (shown != null && (round is not { } known || !ReferenceEquals(known.Map, railway.Map) || known.Depots != railway.Depots || known.Stops != shown.Stops))
        {
            round = (railway.Map, railway.Depots, shown.Stops, railway.ProfileOf(shown));
            found++;
        }
        TrainView[] on = [.. trains.Where(t => shown != null && t.RouteId == shown.Id)];
        string name = shown == null ? "New route" : railway.NameOf(shown);
        Rebuild($"route {Route} {name} {found} {naming != null} {sure} {PicksYards} {string.Join(',', plan.Select(Session.TextOf))} {open} {held} {string.Join(',', stops)} {string.Join(';', on.Select(t => $"{t.Id} {t.Engine} {t.Wagons}"))}",
            () => BuildRouteWindow(shown, name, on, stops));
    }

    private (int Id, string Name)[] StopNames() => [.. railway.Yards.Select(s => (s.Id, NameOf(s)))];

    private void BuildRouteWindow(TrainRoute? shown, string name, TrainView[] on, (int Id, string Name)[] stops)
    {
        (Title, Image) = (name, "train");
        if (PicksYards)
        {
            BuildEditor(stops, shown == null ? draftFor is { } waiting ? $"Save for train {waiting}" : "Save route" : "Save stops",
                on.Length > 0 ? "All trains on this route follow the new stops" : "Keep these stops", words =>
                {
                    if (shown != null) { if (Order(["route", "stops", $"{shown.Id}", .. words])) StopPicking(); return; }
                    if (!Order(["route", "create", .. words])) return;
                    int created = railway.Routes[^1].Id;
                    if (draftFor is { } train) Order(["train", "route", $"{train}", $"{created}"]);
                    Choose(new Chosen(Route: created));
                });
            return;
        }
        string id = $"{shown!.Id}";
        var profile = round!.Value.Profile;
        if (naming != null) BuildName(id);
        // The numbers.
        if (profile.Problem is { } problem)
            Body.AddChild(new Label { Text = problem, ThemeTypeVariation = Ui.Strong, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new(430, 0) });
        else
        {
            Number("Whole round", FormattableString.Invariant($"{profile.LengthMm / 1e6:F2} km"));
            Number("Climbs", FormattableString.Invariant($"{profile.ClimbMm / 1000.0:F0} m"));
            Number("Steepest climb", profile.Steepest is { } steepest && steepest.Slope >= BuildOverlay.Level ? FormattableString.Invariant($"{steepest.Slope:F1}%") : "level");
        }
        Number("Trains", $"{on.Length}");
        foreach (var t in on)
        {
            var row = Line(profile.Problem != null ? "" : railway.FullSpeedUm(t, profile) is { } speed ? $"{Goods.Kmh(speed)} km/h at its slowest climb when full" : "It needs a locomotive");
            var button = Button(row, $"Train {t.Id}", "Open this train", () => Choose(t.Id, null));
            row.MoveChild(button, 0);
        }
        // The slopes.
        if (profile.Problem == null)
        {
            Body.AddChild(Ui.Rule());
            graph = new(profile, [.. profile.Stops.Select(s => railway.PlaceName(shown.Stops[s.Stop].Yard))], railway.Rules.MaxSlope, () => { if (Pointed is { } at) PlaceWanted?.Invoke(at); });
            Body.AddChild(graph);
        }
        // The stops.
        Body.AddChild(Ui.Rule());
        var head = Line("Stops");
        Button(head, "Edit stops", "Choose yards and what trains do there", () =>
        {
            plan.AddRange(shown.Stops);
            (PicksYards, scrolled) = (true, 0);
        });
        ListStops(shown.Stops, null, stops);
        var last = Row();
        if (naming == null) Button(last, "Rename", "Give the route a name of its own", () => naming = shown.Name ?? name);
        Button(last, sure ? "Remove for good?" : "Remove route", "Its trains become unspecified and stop", () =>
        {
            if (sure) { if (Order(["route", "remove", id])) Choose(null, null); } else sure = true;
        });

        void Number(string what, string value) => Line(what).AddChild(Ui.Label(Ui.Strong, value));
    }

    private void BuildName(string id)
    {
        var row = Row();
        var field = new LineEdit { Text = naming!, MaxLength = Railway.LongestName, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        field.TextChanged += text => naming = text;
        field.TextSubmitted += _ => Save();
        row.AddChild(field);
        Button(row, "Save", "Use this name (Enter)", Save);
        Button(row, "Use stops", "Call the route after its first and last stop again", () => { if (Order(["route", "name", id])) naming = null; });
        Button(row, "Cancel", "Keep the old name (Esc)", () => naming = null);
        field.CallDeferred(Control.MethodName.GrabFocus);
        field.CallDeferred(LineEdit.MethodName.SelectAll);

        void Save() { if (naming is { } text && Order(["route", "name", id, text])) naming = null; }
    }

    // In the window of a train: which route it follows.
    private void BuildRoute(TrainView t, string id, (int Id, string Name)[] stops)
    {
        // Numbers of routes start at 1, and an item without a number of its own is the title.
        const int unspecified = int.MaxValue;
        Body.AddChild(Ui.Rule());
        var now = railway.RouteWith(t.RouteId);
        var head = Line(now == null ? "Unspecified route" : railway.NameOf(now));
        if (now != null) Button(head, "Open route", "Show the numbers, slopes and stops of this route", () => Choose(new Chosen(Route: now.Id)));
        var row = Row();
        var others = railway.Routes.Where(r => r != now).Select(r => (r.Id, railway.NameOf(r)));
        Choices(row, now == null ? "Choose a route\u2026" : "Change route\u2026", now == null ? others : others.Append((unspecified, "Unspecified")),
            chosen => { if (!Order(["train", "route", id, chosen == unspecified ? "none" : $"{chosen}"])) built = ""; });
        Button(row, "New route", "Choose the stops of a new route for this train", () => Draft(t.Id));
        if (now != null) ListStops(t.Route, t.Next, stops);
    }

    private void ListStops(ImmutableArray<Stop> all, int? next, (int Id, string Name)[] stops)
    {
        ShowStops(next);
        foreach (var stop in all)
        {
            var row = StopRow(stop, stops);
            row.CustomMinimumSize = new(0, 42);
            if (Wait(stop) is { } wait) row.AddChild(Ui.Label(Ui.Note, wait));
            line!.Add(row);
        }
        Repeats(all.Length);
    }
}
