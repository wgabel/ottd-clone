using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Transport.Persistence;
using Transport.Simulation;
using Transport.World;
using Resource = Transport.Simulation.Resource;

// Shows the chosen depot, train, route, place or yard and sends the player's orders. Every order is a command of the game.
internal partial class Inspector : PopupWindow
{
    public Func<string[], bool> Order = _ => false;
    public int? Depot { get; private set; }
    public int? Train { get; private set; }
    public int? Actor { get; private set; }
    public int? Yard { get; private set; }
    // What is open, in words, or null.
    public string? Subject => Route is { } r ? $"route {r}" : Train is { } t ? $"train {t}" : Depot is { } d ? $"depot {d}"
        : Actor is { } a ? $"actor {a}" : Yard is { } y ? $"yard {y}" : null;
    // The stops that the player edits, until the route gets them. One of its stops is open and shows its cargo, and one can
    // be held by the mouse.
    private readonly List<Stop> plan = [];
    private int? open, held;
    // While one of these is on, a click on the map goes to this window.
    public bool PicksYards { get; private set; }
    public bool PicksDepot { get; private set; }
    // What follows a place while its window is open.
    private readonly List<Action<ActorState>> live = [];
    private Railway railway = null!;
    private CityFields? cityFields;

    private Label status = new(), doing = new(), detail = new();
    private PanelContainer strip = new();
    // The stops scroll, so that the buttons below them always show.
    private ScrollContainer? route;
    private RouteList? line;
    private readonly List<Control> blocks = [];
    private int scrolled, settling;
    // What the controls were built for. They stay in place while only the text changes, so that a click never misses.
    private string built = "";
    // The train as a picture. It stays when the other controls are built anew, so that it never flickers or scrolls back.
    private readonly TrainStrip vehicles = new();
    public TrainModels Models { set => vehicles.Models = value; }
    private bool sure;

    public override void _Ready() => Closed += () => Choose(null, null);
    public override void _ExitTree() { if (!vehicles.IsInsideTree()) vehicles.Free(); }

    // What the window shows. At most one of them has a number.
    public readonly record struct Chosen(int? Train = null, int? Depot = null, int? Actor = null, int? Yard = null, int? Route = null);

    public void Choose(int? train, int? depot, int? actor = null, int? yard = null)
    {
        var chosen = new Chosen(train, depot, actor, yard);
        Choose(chosen);
        if (chosen == new Chosen()) Close();
    }

    public void Choose(Chosen chosen)
    {
        (Train, Depot, Actor, Yard, Route) = chosen;
        (sure, built, scrolled) = (false, "", 0);
        vehicles.Reset();
        Forget();
    }

    private void Forget()
    {
        (PicksYards, PicksDepot, open, held, drafting, draftFor, naming) = (false, false, null, null, false, null, null);
        plan.Clear();
    }

    // Goes back from editing stops, naming a route or choosing a depot, without an order. A new route is forgotten. Returns whether there was anything to leave.
    public bool StopPicking()
    {
        bool picked = PicksYards || PicksDepot || naming != null, drafted = drafting;
        int? back = draftFor;
        Forget();
        if (drafted) Choose(back, null);
        return picked;
    }

    // Adds a yard with its usual orders to the end of the route.
    public void AddYard(int yard)
    {
        plan.Add(railway.UsualStop(yard));
        (open, scrolled) = (null, int.MaxValue / 2);
    }

    public void SendTo(int depot)
    {
        if (Order(["train", "send", $"{Train}", $"{depot}"])) StopPicking();
    }

    public void Display(Railway railway, CityFields? cityFields, IReadOnlyList<TrainView> trains, bool paused)
    {
        (this.railway, this.cityFields) = (railway, cityFields);
        if (Route != null || drafting) { DisplayRoute(trains); return; }
        if (Train is { } id)
        {
            if (trains.FirstOrDefault(t => t.Id == id) is not { } train) { Choose(null, null); return; }
            if (train.Mode == TrainMode.Crashed) StopPicking();
            bool parked = train.Depot != null && train.Mode != TrainMode.Running;
            int[] others = [.. railway.Depots.Where(d => d.Id != train.Depot || !parked).Select(d => d.Id)];
            var stops = StopNames();
            string shop = !parked ? "" : string.Join(',', Railway.EngineKinds.Select(k => railway.Unlocked(k) && railway.Energy >= Railway.EngineOf(k).Price));
            Rebuild($"train {id} {train.Mode} {train.Depot} {train.Destination} {train.Next} {train.Engine} {string.Join(',', train.Cars)} {sure} {string.Join(',', others)} {string.Join(',', train.Route.Select(Session.TextOf))} {PicksDepot} {train.RouteId} {string.Join(',', railway.Routes.Select(railway.NameOf))} {string.Join(',', stops)} {shop}",
                () => BuildTrain(train, parked, others, stops));
            var (now, more) = Doing(train, trains, stops, paused);
            Write(doing, now);
            Write(detail, more);
            detail.Visible = more != "";
            Write(status, Describe(train));
            status.Visible = status.Text != "" && !PicksDepot;
            vehicles.Display(train, railway.Rules.Industry);
        }
        else if (Depot is { } number)
        {
            if (railway.Depots.All(d => d.Id != number)) { Choose(null, null); return; }
            TrainView[] inside = [.. trains.Where(t => t.Depot == number)];
            Rebuild($"depot {number} {string.Join(';', inside.Select(Row))}", () => BuildDepot(number, inside));
            status.Text = inside.Length == 0 ? "Empty. Create a train here." : $"{inside.Length} {(inside.Length == 1 ? "train" : "trains")} inside";
        }
        else if (Actor is { } place)
        {
            if (railway.Industry.Find(place) is not { } actor) { Choose(null, null); return; }
            Rebuild($"actor {place} {railway.Industry.City?.Stage} {actor.Second} {actor.Deeper}", () => BuildActor(actor));
            foreach (var follow in live) follow(actor);
        }
        else if (Yard is { } here)
        {
            if (railway.YardWith(here) is not { } yard) { Choose(null, null); return; }
            var goods = railway.GoodsAt(yard);
            var owner = railway.PlaceOf(yard);
            string name = owner?.Kind.Title() ?? "Storage";
            int stops = railway.Map.YardTracks.Count(t => t.Yard == here);
            string tracks = stops > 0 ? $"Trains stop on {stops} {(stops == 1 ? "track" : "tracks")}" :
                $"Trains cannot stop here. {railway.Map.UnservedTracks.FirstOrDefault(t => t.Yard == here)?.Problem ?? "Lay track from one end of the yard to the other"}";
            Rebuild($"yard {here} {yard.Bigger} {yard.Farther} {name} {tracks} {string.Join(',', goods)}", () => BuildYard(yard, owner, tracks, goods));
        }
    }

    private string NameOf(Yard yard) => $"{railway.PlaceOf(yard)?.Kind.Title() ?? "Storage"} {yard.Id}";

    // What stands there and what it does. The city tells about its people and its needs instead.
    private void BuildActor(ActorState a)
    {
        if (Industry.RecipeOf(a.Kind) is not { } recipe) { BuildCity(); return; }
        (Title, Subtitle, Image) = (a.Kind.Title(), "", "miner");
        if (railway.Industry.ReasonFor(a) is { } reason) Body.AddChild(Ui.Label(Ui.Note, reason));
        var state = Ui.Label(Ui.Strong, "");
        Body.AddChild(state);
        live.Add(now => Write(state, Industry.WorkOf(now) switch
        {
            PlaceWork.Full => "Stopped. No room is left",
            PlaceWork.Missing => $"Waits for {string.Join(" and ", Industry.Lacking(now).Select(r => r.Name()))}",
            _ => "Working"
        }));
        foreach (var good in Industry.GivesOf(a)) StockLine(good, now => Industry.PerDay(now), "What trains can load here. The place stops when it is full");
        Body.AddChild(Ui.Label(Ui.Note, recipe.Raw ? $"Take it away and the place grows, up to {Industry.MostOf(a)} t/day{(a.Second ? " of each" : "")}" : "Take it away and the place grows"));
        if (recipe.Raw) return;
        Body.AddChild(Ui.Rule());
        Body.AddChild(Ui.Label(Ui.Kind, "Needs"));
        foreach (var (resource, tonnes) in recipe.Takes)
            StockLine(resource, now => Industry.PerDay(now) * tonnes, $"{tonnes} t of {resource.Name()} go into 1 t of {recipe.Gives.Name()}. Trains bring it through a freight yard on this ground");
    }

    private void BuildCity()
    {
        CityState City() => railway.Industry.City!;
        var stage = Transport.Simulation.City.Stages[City().Stage];
        (Title, Image) = (stage.Title, "city");
        Live("People", () => $"{City().People / 1000:N0}");
        Live("Change in a day", () => $"{Transport.Simulation.City.ChangePerDay(City()):+0.0;\u22120.0;0}%");
        if (cityFields is { } fields)
            Live("Fields", () => $"{Math.Min(Transport.Simulation.City.FieldsOf(City()), fields.Homes.Length)}");
        Live("Gets of all it needs", () => $"{Transport.Simulation.City.Supplied(City()) * 100:F0}%");
        Body.AddChild(Ui.Rule());
        foreach (var (resource, percent) in stage.Needs)
        {
            string hint = $"The city takes it from storages in reach, usually {railway.StorageRange} m from its middle. The bar shows the last {Transport.Simulation.City.Days} days";
            Gauge(resource, 100, hint, _ => $"{Transport.Simulation.City.CoverOf(City(), resource) * 100:F0}%", _ => $"{Transport.Simulation.City.TonnesPerDay(City(), percent):0.#} t/day",
                _ => Transport.Simulation.City.CoverOf(City(), resource) * 100);
        }
        Body.AddChild(Ui.Rule());
        string floor = $"It never falls below {stage.People:N0} people again.";
        if (City().Stage + 1 < Transport.Simulation.City.Stages.Length)
        {
            var next = Transport.Simulation.City.Stages[City().Stage + 1];
            string more = string.Join(" and ", next.Needs.Where(n => stage.Needs.All(o => o.Resource != n.Resource)).Select(n => n.Resource.Name()));
            floor = $"Checkpoint {City().Stage + 1} of {Transport.Simulation.City.Checkpoints} comes at {next.People:N0} people and gives a card, if the city gets {Transport.Simulation.City.Passing}% of everything.{(more == "" ? "" : $" Then it needs {more} too.")} {floor}";
        }
        var note = Ui.Label(Ui.Note, floor);
        (note.AutowrapMode, note.CustomMinimumSize) = (TextServer.AutowrapMode.WordSmart, new(300, 0));
        Body.AddChild(note);

        void Live(string name, Func<string> value) => Pair(name, _ => value());
    }

    // What a place holds of a resource and how much of it goes through in a day.
    private void StockLine(Resource r, Func<ActorState, decimal> perDay, string hint) => Gauge(r, 1, hint,
        now => $"{now.Stock[(int)r] / Industry.Tonne} / {Industry.Holds(now, r) / Industry.Tonne} t", now => $"{perDay(now):0.#} t/day", now => now.Stock[(int)r] / (double)Industry.Holds(now, r));

    // A resource with two numbers and a bar.
    private void Gauge(Resource r, double most, string hint, Func<ActorState, string> amount, Func<ActorState, string> daily, Func<ActorState, double> value)
    {
        var row = Row();
        row.AddThemeConstantOverride("separation", 10);
        row.AddChild(new PictureView(Pictures.Of(r), hint, 24));
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = hint };
        column.AddThemeConstantOverride("separation", 2);
        var words = new HBoxContainer { TooltipText = hint };
        words.AddChild(new Label { Text = r.Title(), SizeFlagsHorizontal = SizeFlags.ExpandFill });
        Label held = new() { HorizontalAlignment = HorizontalAlignment.Right }, rate = new() { HorizontalAlignment = HorizontalAlignment.Right, CustomMinimumSize = new(84, 0) };
        words.AddChild(held);
        words.AddChild(rate);
        column.AddChild(words);
        row.AddChild(column);
        var bar = new ProgressBar { MaxValue = most, Step = 0.001, CustomMinimumSize = new(0, 12), ShowPercentage = false, TooltipText = hint };
        bar.AddThemeStyleboxOverride("fill", Ui.Box(Pictures.Tint(Pictures.Of(r)), 2, 2, edge: Ui.Ink));
        column.AddChild(bar);
        live.Add(now =>
        {
            Write(held, amount(now));
            Write(rate, daily(now));
            bar.Value = value(now);
        });
    }

    // A name at the left and a number at the right that follows the game.
    private void Pair(string name, Func<ActorState, string> value)
    {
        var number = new Label();
        Line(name).AddChild(number);
        live.Add(now => Write(number, value(now)));
    }

    private static void Write(Label label, string text) { if (label.Text != text) label.Text = text; }

    private void BuildYard(Yard yard, ActorState? place, string tracks, ImmutableArray<int> goods)
    {
        Header(place?.Kind.Title() ?? "Storage");
        Subtitle = $"Freight yard {yard.Id}";
        Body.AddChild(Ui.Label(Ui.Note, tracks));
        if (place != null) Button(Row(), $"Open the {place.Kind.Title().ToLowerInvariant()}", "Show what the place makes and needs", () => Choose(null, null, place.Id));
        else if (railway.Rules.Industry)
            Body.AddChild(Ui.Label(Ui.Note, railway.InRange(yard) ? $"The city takes what it needs from here{(yard.Farther > 0 ? $", within {railway.ReachOf(yard):N0} m" : "")}" : $"Too far from the city, which takes goods from here only within {railway.ReachOf(yard):N0} m"));
        if (goods.All(t => t == 0)) { status.Text = "Empty"; return; }
        status.Hide();
        foreach (var r in Industry.Resources)
        {
            if (goods[(int)r] == 0) continue;
            var row = Row();
            row.AddChild(new PictureView(r));
            string energy = place == null && Railway.EnergyPercent(r) is > 0 and var share ? $", {goods[(int)r] * share / 100m:0.#} energy" : "";
            row.AddChild(new Label { Text = $"{goods[(int)r]}{(place == null ? $" / {yard.Capacity:N0}" : "")} t of {r.Name()}{energy}" });
        }
    }

    private void Rebuild(string wanted, Action build)
    {
        if (built == wanted) return;
        built = wanted;
        foreach (var child in Body.GetChildren()) { Body.RemoveChild(child); if (child != vehicles) child.QueueFree(); }
        (route, line, graph) = (null, null, null);
        blocks.Clear();
        live.Clear();
        Subtitle = "";
        Body.CustomMinimumSize = new(Train == null && Route == null && !drafting ? 340 : 430, 0);
        build();
        ShowsPicture = !PicksYards && !PicksDepot;
        settling = 3;
        FitRoute();
        Open();
    }

    // The stops take the room that the rest of the window leaves.
    private void FitRoute()
    {
        if (route == null || line == null) return;
        float wanted = line.GetCombinedMinimumSize().Y, others = Body.GetCombinedMinimumSize().Y - route.CustomMinimumSize.Y;
        var size = new Vector2(0, Mathf.Min(wanted, Mathf.Max(130, PicksYards ? Tallest - others : 230)));
        if (route.CustomMinimumSize != size) route.CustomMinimumSize = size;
    }

    public override void _Process(double delta)
    {
        FitRoute();
        if (route != null && settling == 0)
        {
            // Stops outside the window come closer while one is held at its edge.
            float y = GetViewport().GetMousePosition().Y;
            var seen = route.GetGlobalRect();
            if (held != null) route.ScrollVertical += y < seen.Position.Y + 16 ? -6 : y > seen.End.Y - 16 ? 6 : 0;
            scrolled = route.ScrollVertical;
        }
        else if (route != null)
        {
            // New controls get their size a little later, and only then they can be scrolled to where the old ones were.
            settling--;
            route.ScrollVertical = scrolled;
        }
        base._Process(delta);
    }

    // The held stop changes places with its neighbour as soon as the mouse is past the middle of it. Works here and not in
    // the blocks, because those are built anew after every change.
    public override void _Input(InputEvent input)
    {
        if (held is not { } from) return;
        if (input is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left }) { held = null; return; }
        if (input is not InputEventMouseMotion move || blocks.Count != plan.Count) return;
        int to = from + 1 < blocks.Count && move.Position.Y > Middle(from + 1) ? from + 1 : from > 0 && move.Position.Y < Middle(from - 1) ? from - 1 : from;
        if (to == from) return;
        (plan[from], plan[to]) = (plan[to], plan[from]);
        open = open == from ? to : open == to ? from : open;
        held = to;
        // They are in the wrong places until they are built again.
        blocks.Clear();

        float Middle(int index) => blocks[index].GetGlobalRect().GetCenter().Y;
    }

    private void BuildDepot(int number, TrainView[] inside)
    {
        Header($"Depot {number}");
        var list = new VBoxContainer();
        foreach (var train in inside) Button(list, Row(train), "Open this train", () => Choose(train.Id, null)).Alignment = HorizontalAlignment.Left;
        // Any number of trains fits inside, but not on the screen.
        var scroll = new ScrollContainer { CustomMinimumSize = new(0, Math.Min(inside.Length, 6) * 40), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(list);
        if (inside.Length > 0) Body.AddChild(scroll);
        Button(Body, "New train", "Create an empty train in this depot", () =>
        {
            if (Order(["train", "create", $"{number}"])) Created?.Invoke();
        });
    }

    // Raised after a new train exists, so that the owner can open it.
    public event Action? Created;

    private void BuildTrain(TrainView t, bool parked, int[] others, (int Id, string Name)[] stops)
    {
        string id = $"{t.Id}";
        (Title, Image) = ($"Train {id}", "train");
        (doing, detail, status) = (Ui.Label(Ui.Strong, ""), new(), new());
        strip = new();
        strip.AddThemeStyleboxOverride("panel", Ui.Strip(t.Destination != null));
        var words = new VBoxContainer();
        words.AddThemeConstantOverride("separation", 0);
        words.AddChild(doing);
        words.AddChild(detail);
        strip.AddChild(words);
        Body.AddChild(strip);
        // The list needs the room of everything else.
        status.Visible = !PicksDepot;
        if (PicksDepot) { Body.AddChild(status); BuildDepots(others); return; }
        if (t.Locomotive || t.Wagons > 0) Body.AddChild(vehicles);
        BuildOrders(t, id, parked, others);
        Body.AddChild(status);
        if (stops.Length > 0 && t.Mode != TrainMode.Crashed) BuildRoute(t, id, stops);
        if (parked)
        {
            Body.AddChild(Ui.Rule());
            foreach (var kind in Railway.EngineKinds)
            {
                var engine = Railway.EngineOf(kind);
                bool own = t.Engine == kind, open = railway.Unlocked(kind);
                var row = Line(engine.Title);
                if (own)
                {
                    Button(row, "Sell", railway.Rules.Industry ? $"Gives back {engine.Price} energy" : "Take the locomotive off", () => Order(["train", "engine", id, "none"])).Name = $"Sell{kind}";
                    continue;
                }
                if (!open) row.AddChild(Ui.Label(Ui.Note, $"at {engine.People:N0} people"));
                else if (railway.Rules.Industry)
                {
                    row.AddChild(new PictureView(Picture.Energy));
                    row.AddChild(new Label { Text = $"{engine.Price}" });
                }
                // The old one is sold for its full price, so only the difference has to be there.
                int back = t.Engine is { } now ? Railway.EngineOf(now).Price : 0;
                bool dear = railway.Rules.Industry && railway.Energy + back < engine.Price;
                var buy = Button(row, t.Locomotive ? "Replace" : "Buy", $"{railway.PowerOf(kind)} kW, pulls {engine.Wagons} full wagons at {Goods.Kmh(railway.SpeedUm(kind, engine.Wagons, true, 0))} km/h, uses {engine.UseTenths / 10m} energy a day" +
                    (!open ? $"\nThe city must have {engine.People:N0} people first" : dear ? "\nYou do not have enough energy" : ""), () => Order(["train", "engine", id, kind.Word()]));
                (buy.Name, buy.Disabled) = ($"Buy{kind}", !open || dear);
            }
            Body.AddChild(Ui.Rule());
            foreach (var kind in Industry.Resources)
            {
                int count = t.Cars[(int)kind];
                var cars = new HBoxContainer();
                cars.AddThemeConstantOverride("separation", 6);
                cars.AddChild(new PictureView(kind));
                cars.AddChild(new Label { Text = $"{kind.Title()} wagons   {count}", SizeFlagsHorizontal = SizeFlags.ExpandFill });
                Body.AddChild(cars);
                var less = Button(cars, "-1", $"Take off one wagon for {kind.Name()}", () => Order(["train", "detach", id, kind.Word()]));
                var more = Button(cars, "+1", $"Add one wagon for {kind.Name()}. Wagons are free, but heavy trains are slow", () => Order(["train", "attach", id, kind.Word()]));
                (less.Name, more.Name, less.Disabled) = ($"Less{kind}", $"More{kind}", count == 0);
            }
        }
        var last = Row();
        // Asked twice, because a removed train cannot be brought back.
        Button(last, sure ? "Remove for good?" : "Remove train", railway.Rules.Industry ? "Take the train off the map wherever it is. The price of its locomotive comes back" : "Take the train off the map wherever it is", () =>
        {
            if (sure) Order(["train", "remove", id]); else sure = true;
        });
        if (t.Depot is { } depot) Button(last, $"Back to depot {depot}", "Show all trains in this depot", () => Choose(null, depot));
    }

    // The orders that a train always has. The last one wins.
    private void BuildOrders(TrainView t, string id, bool parked, int[] others)
    {
        if (t.Mode == TrainMode.Crashed) return;
        var row = Row();
        bool runs = t.Mode == TrainMode.Running, onHold = t.Destination != null;
        if (runs) Large("Stop train", "Brake to a stop. The train keeps its blocks", () => Order(["train", "stop", id]));
        if (!t.Route.IsEmpty && (!runs || onHold))
            Large(parked ? "Run route" : "Resume route", t.Locomotive ? onHold ? "Forget the depot and go on along the route" : "Go on along the route" : "Add a locomotive first", () => Order(["train", "start", id])).Disabled = !t.Locomotive;
        else if (!runs && onHold) Large($"Go on to depot {t.Destination}", "Go on to the depot", () => Order(["train", "start", id]));
        Large("Go to depot\u2026", others.Length == 0 ? "Build another depot first" : !t.Locomotive ? "Add a locomotive first" : "Choose a depot. The route waits until you resume it", () => PicksDepot = true)
            .Disabled = others.Length == 0 || !t.Locomotive;

        Button Large(string text, string hint, Action action)
        {
            var button = Button(row, text, hint, action);
            (button.CustomMinimumSize, button.SizeFlagsHorizontal) = (new(44, 42), SizeFlags.ExpandFill);
            return button;
        }
    }

    private void BuildDepots(int[] others)
    {
        Body.AddChild(Ui.Label(Ui.Note, "Click a depot on the map, or choose one here."));
        var row = Row();
        Choices(row, "Choose a depot\u2026", others.Select(o => (o, $"Depot {o}")), SendTo);
        Button(row, "Cancel", "Give no order (Esc)", () => StopPicking());
    }

    // A list that acts as soon as something is chosen.
    private static void Choices(HBoxContainer row, string title, IEnumerable<(int Id, string Name)> all, Action<int> chosen)
    {
        var list = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new(100, 34), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddItem(title, 0);
        // Numbers of yards and depots start at 1.
        foreach (var (number, name) in all) list.AddItem(name, number);
        list.ItemSelected += index => { if (index > 0) chosen(list.GetItemId((int)index)); };
        row.AddChild(list);
    }

    private void ShowStops(int? next)
    {
        route = new() { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        route.AddChild(line = new(next));
        Body.AddChild(route);
    }

    private void Repeats(int count) => Body.AddChild(Ui.Label(Ui.Note, $"After stop {count} the train goes back to stop 1 and repeats."));

    private static string? Wait(Stop s) => s.Leave switch { Departure.Full => "full load", Departure.Timed => $"{s.Seconds} s", _ => null };

    // The name of a stop and what the train leaves and takes there.
    private static HBoxContainer StopRow(Stop s, (int Id, string Name)[] stops)
    {
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass };
        row.AddThemeConstantOverride("separation", 5);
        row.AddChild(new Label { Text = stops.First(o => o.Id == s.Yard).Name, SizeFlagsHorizontal = SizeFlags.ExpandFill, ClipText = true });
        foreach (var (sign, verb, goods) in new[] { ("\u2212", "Unloads", s.Unload), ("+", "Loads", s.Load) })
        {
            if (goods.IsEmpty) continue;
            row.AddChild(new Label { Text = sign });
            foreach (var r in goods) row.AddChild(new PictureView(Pictures.Of(r), $"{verb} {r.Name()}") { MouseFilter = MouseFilterEnum.Pass });
        }
        return row;
    }

    // The player clicks yards on the map, puts the stops in order, says what each one does and then gives them all to the route.
    private void BuildEditor((int Id, string Name)[] stops, string saving, string hint, Action<string[]> saved)
    {
        Body.AddChild(Ui.Label(Ui.Note, "Click yards on the map to add stops. Drag a stop to move it."));
        if (plan.Count > 0) ShowStops(null);
        for (int i = 0; i < plan.Count; i++) AddStop(i, plan[i], stops);
        string? wrong = Railway.WhyNotRoute(plan);
        if (wrong != null) Body.AddChild(Ui.Label(Ui.Note, wrong));
        else if (plan.Count > 1) Repeats(plan.Count);
        Choices(Row(), "Add a stop from the list\u2026", stops, AddYard);
        var last = Row();
        Button(last, "Cancel", drafting ? "Create no route (Esc)" : "Keep the old stops (Esc)", () => StopPicking());
        Button(last, "Clear stops", "Start again without stops", () => { plan.Clear(); open = null; }).Disabled = plan.Count == 0;
        var save = Button(last, saving, hint, () => saved([.. plan.Select(Session.TextOf)]));
        (save.Disabled, save.SizeFlagsHorizontal) = (wrong != null, SizeFlags.ExpandFill);
    }

    private void AddStop(int index, Stop s, (int Id, string Name)[] stops)
    {
        var block = new StopBlock(held == index, () => held = index);
        var rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Pass };
        rows.AddThemeConstantOverride("separation", 4);
        block.AddChild(rows);
        var top = StopRow(s, stops);
        var grip = new PictureView(Picture.Grip, "Drag to change the order of the stops") { MouseFilter = MouseFilterEnum.Pass };
        top.AddChild(grip);
        top.MoveChild(grip, 0);
        top.AddChild(Ui.Choice(open == index ? "Done" : "Cargo", "Choose what the train unloads and loads here", open == index, () => open = open == index ? null : index));
        top.AddChild(new IconButton(Picture.Close, "Remove this stop", () => { plan.RemoveAt(index); open = null; }, Shape.Square, 28) { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        rows.AddChild(top);
        if (open == index)
            foreach (var (verb, goods) in new[] { ("Unload", s.Unload), ("Load", s.Load) })
            {
                var choices = Named(verb);
                foreach (var r in Industry.Resources)
                    choices.AddChild(new IconButton(Pictures.Of(r), $"{verb} {r.Name()}: {(goods.Contains(r) ? "yes" : "no")}", () =>
                    {
                        var now = goods.Contains(r) ? goods.Remove(r) : goods.Add(r);
                        var changed = verb == "Unload" ? s with { Unload = now } : s with { Load = now };
                        // Nothing to load can never fill the train.
                        plan[index] = changed is { Leave: Departure.Full, Load.IsEmpty: true } ? changed with { Leave = Departure.Loaded } : changed;
                    }) { Name = $"{verb}{r}", Lit = goods.Contains(r) });
            }
        var leave = Named("Leave");
        Choice("When loaded", "Take what is there and go on", Departure.Loaded, 0);
        Choice("Full load", s.Load.IsEmpty ? "The train loads nothing here" : "Wait until all wagons for these goods are full. This can take forever and blocks the track", Departure.Full, 0).Disabled = s.Load.IsEmpty;
        Choice("Set time", "Go on loading for some time and then leave with what there is", Departure.Timed, 30);
        if (s.Leave == Departure.Timed)
        {
            var time = Named("Wait");
            Button(time, "\u2212", "10 seconds less", () => plan[index] = s with { Seconds = Math.Max(Stop.LeastSeconds, s.Seconds - 10) }).Disabled = s.Seconds <= Stop.LeastSeconds;
            time.AddChild(new Label { Text = $"{s.Seconds} s", CustomMinimumSize = new(56, 0), HorizontalAlignment = HorizontalAlignment.Center });
            Button(time, "+", "10 seconds more", () => plan[index] = s with { Seconds = Math.Min(Stop.MostSeconds, s.Seconds + 10) }).Disabled = s.Seconds >= Stop.MostSeconds;
        }
        line!.Add(block);
        blocks.Add(block);

        HBoxContainer Named(string name)
        {
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass };
            row.AddThemeConstantOverride("separation", 4);
            row.AddChild(new Label { Text = name, CustomMinimumSize = new(54, 0) });
            rows.AddChild(row);
            return row;
        }

        Button Choice(string text, string hint, Departure when, int seconds)
        {
            var button = Ui.Choice(text, hint, s.Leave == when, () => { if (s.Leave != when) plan[index] = s with { Leave = when, Seconds = seconds }; });
            leave.AddChild(button);
            return button;
        }
    }

    private static string Row(TrainView t) =>
        $"Train {t.Id}   {(t.Engine is { } e ? Railway.EngineOf(e).Title.ToLowerInvariant() : "no locomotive")}, {t.Wagons} {(t.Wagons == 1 ? "wagon" : "wagons")}";

    // What the train does now in a few words, and what follows from that.
    private static (string Now, string More) Doing(TrainView t, IReadOnlyList<TrainView> trains, (int Id, string Name)[] stops, bool paused)
    {
        string? next = t.NextYard is { } n ? stops.First(s => s.Id == n).Name : null;
        string goal = t.Destination is { } to ? $"depot {to}" : next ?? "nowhere";
        string trip = t.Destination == null ? "" : $"{(t.Route.IsEmpty ? "" : "The route is on hold. ")}The train parks when it arrives.";
        if (t.WaitingBlock is { } block)
        {
            string holders = string.Join(", ", trains.Where(o => o.Id != t.Id && o.Blocks.Contains(block)).Select(o => o.Id));
            return ($"Waiting on the way to {goal}", $"{t.WaitTicks / GameTime.TicksPerSecond} s for {(t.WaitsForPath ? "a path through " : "")}block {block + 1}. {(holders == "" ? "This train occupies it itself" : $"Train {holders} occupies it")}.");
        }
        return t switch
        {
            { Mode: TrainMode.Crashed } => ("Crashed", "Remove it to clear the track."),
            { Mode: TrainMode.Lost } => ($"No way to {goal}", "Start it again once there is one."),
            { Mode: TrainMode.Running, AtYard: true } => ($"Waiting at {next}", t.Route[t.Next].Leave switch
            {
                Departure.Full => $"Loading, {(t.Load.Most == 0 ? 100 : 100 * t.Load.Filled / t.Load.Most)}% full. Leaves with a full load.",
                Departure.Timed => $"Leaves in {(t.LeavesIn + GameTime.TicksPerSecond - 1) / GameTime.TicksPerSecond} s.",
                _ => "Unloading and loading."
            }),
            { Mode: TrainMode.Running, Destination: not null } => ($"Going to {goal}", trip),
            { Mode: TrainMode.Running } => ($"Running route to {goal}", paused ? "Time is paused." : ""),
            { Depot: { } depot } => ($"Parked in depot {depot}", t.Locomotive ? "" : "It needs a locomotive."),
            { SpeedUm: > 0 } => ("Stopping", ""),
            _ => ("Stopped", t.Destination == null ? "" : $"It was on the way to {goal}.")
        };
    }

    private static string Describe(TrainView t)
    {
        string coal = t.Crawls ? "Without energy it crawls. Bring coal to a storage\n" : "";
        string parts = t.Depot != null && t.Mode != TrainMode.Running ? "" : $"{t.Wagons} {(t.Wagons == 1 ? "wagon" : "wagons")}, {t.LengthMm / 1000.0:F0} m, {t.Weight} t{(t.SpeedUm > 0 ? $", {Goods.Speed(t)}" : "")}\n";
        string occupied = t.Blocks.IsEmpty ? "" : $"This train occupies block {string.Join(", ", t.Blocks.Select(b => b + 1))}";
        return (parts + coal + occupied).TrimEnd('\n');
    }

    private void Header(string title)
    {
        (Title, Image) = (title, "train");
        Body.AddChild(status = new());
    }

    private HBoxContainer Row()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        Body.AddChild(row);
        return row;
    }

    private HBoxContainer Line(string text)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        row.AddChild(new Label { Text = text, SizeFlagsHorizontal = SizeFlags.ExpandFill });
        Body.AddChild(row);
        return row;
    }

    private static Button Button(Container parent, string text, string hint, Action action)
    {
        var button = Ui.Button(text, hint, 44, action);
        parent.AddChild(button);
        return button;
    }
}
