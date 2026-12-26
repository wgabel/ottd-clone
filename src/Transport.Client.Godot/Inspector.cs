using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Transport.Persistence;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;

// Shows the chosen depot, train, place or station and sends the player's orders. Every order is a command of the game.
internal partial class Inspector : PanelContainer
{
    public Func<string[], bool> Order = _ => false;
    public int? Depot { get; private set; }
    public int? Train { get; private set; }
    public int? Actor { get; private set; }
    public int? Station { get; private set; }
    // Stops that the player has chosen and not yet given to the train. One of them is open and shows what it does.
    private readonly List<Stop> plan = [];
    private int? stop, open;
    // One bar for each thing that a city needs.
    private readonly List<(Resource Resource, ProgressBar Bar)> fed = [];
    private Railway railway = null!;
    public string Text => status.Text;

    private readonly VBoxContainer body = new();
    private Label status = new();
    private OptionButton? goals;
    // What the controls were built for. They stay in place while only the text changes, so that a click never misses.
    private string built = "";
    private int? goal;
    private bool sure;

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", GameBar.Panel("142638ed", 16, 12));
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight, LayoutPresetMode.Minsize, 18);
        GrowHorizontal = GrowDirection.Begin;
        CustomMinimumSize = new(300, 0);
        body.AddThemeConstantOverride("separation", 8);
        AddChild(body);
        Hide();
    }

    public void Choose(int? train, int? depot, int? actor = null, int? station = null)
    {
        (Train, Depot, Actor, Station, goal, stop, open, sure, built) = (train, depot, actor, station, null, null, null, false, "");
        plan.Clear();
        if (train == null && depot == null && actor == null && station == null) Hide();
    }

    public void Display(Railway railway, IReadOnlyList<TrainView> trains, bool paused)
    {
        this.railway = railway;
        if (Train is { } id)
        {
            if (trains.FirstOrDefault(t => t.Id == id) is not { } train) { Choose(null, null); return; }
            bool parked = train.Depot != null && train.Mode != TrainMode.Running;
            int[] others = [.. railway.Depots.Where(d => d.Id != train.Depot || !parked).Select(d => d.Id)];
            var stops = railway.Stations.Select(s => (s.Id, Name: $"S{s.Id} {railway.ActorAt(s)?.Kind.Title() ?? "Stockpile"}")).ToArray();
            int steel = parked ? railway.SteelFrom(railway.Depots.First(d => d.Id == train.Depot).At.Track) : 0;
            string spare = $"{railway.Industry.SpareLocomotives} {string.Join(',', railway.Industry.SpareWagons)} {steel / Railway.WagonSteel}";
            Rebuild($"train {id} {train.Mode} {train.Depot} {train.Destination} {train.Locomotive} {string.Join(',', train.Cars)} {sure} {string.Join(',', others)} {string.Join(',', train.Route.Select(Session.TextOf))} {string.Join(',', plan.Select(Session.TextOf))} {open} {string.Join(',', stops)} {(parked ? spare : "")}",
                () => BuildTrain(train, parked, others, stops, steel));
            status.Text = Describe(train, trains, stops, paused, railway.Rules.Industry);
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
            Contract[] contracts = [.. railway.Industry.Contracts.Where(c => c.Actor == place && c.Stage != ContractStage.Completed)];
            Rebuild($"actor {place} {actor.Size} {string.Join(',', contracts.AsEnumerable())}", () => BuildActor(actor, contracts));
            status.Text = Describe(actor);
            status.Visible = status.Text != "";
            foreach (var (r, bar) in fed) bar.Value = actor.Fed[(int)r] / 100.0;
        }
        else if (Station is { } here)
        {
            if (railway.StationWith(here) is not { } station) { Choose(null, null); return; }
            var goods = railway.GoodsAt(station);
            string name = railway.ActorAt(station)?.Kind.Title() ?? "Stockpile";
            Rebuild($"station {here} {name} {string.Join(',', goods)}", () => BuildStation(station, name, goods));
        }
    }

    // One line for everything that the place swaps, then what it makes and its contracts.
    private void BuildActor(ActorState a, Contract[] contracts)
    {
        Header(a.Kind.Title());
        var recipe = Industry.RecipeOf(a.Kind);
        foreach (var deal in recipe.Deals)
        {
            var row = Row();
            Amount(row, deal.Pay, deal.Takes);
            if (deal.Get == 0) continue;
            row.AddChild(new Label { Text = "\u2192" });
            Amount(row, deal.Get, recipe.Gives!.Value);
        }
        foreach (var need in Industry.NeedsOf(a))
        {
            var row = Row();
            row.AddChild(new GoodsIcon(need.Resource));
            var bar = new ProgressBar
            {
                MaxValue = need.Tonnes, Step = 0.01, CustomMinimumSize = new(270, 26), SizeFlagsVertical = SizeFlags.ShrinkCenter, ShowPercentage = false,
                TooltipText = $"The city needs {need.Tonnes} t of {need.Resource.Name()} to grow. It grows when every bar is full, and that makes a People card"
            };
            bar.AddThemeStyleboxOverride("background", GameBar.Panel("26405a", 4, 4, 6));
            bar.AddThemeStyleboxOverride("fill", GameBar.Panel("a8527a", 4, 4, 6));
            row.AddChild(bar);
            fed.Add((need.Resource, bar));
        }
        if (Industry.NextNeedsOf(a).ToArray() is { Length: > 0 } later)
        {
            var row = Row();
            row.AddChild(new Label { Text = "Next step also needs" });
            foreach (var need in later) { row.AddChild(new Label { Text = $"{need.Tonnes} t" }); row.AddChild(new GoodsIcon(need.Resource)); }
        }
        foreach (var c in contracts)
        {
            var row = Row();
            row.AddChild(new Label { Text = c.Stage == ContractStage.Offered ? "New contract" : "Contract" });
            row.AddChild(new GoodsIcon(c.Resource));
            row.AddChild(new Label { Text = c.Stage == ContractStage.Offered ? $"{c.Amount} t" : $"{c.Delivered} / {c.Amount} t", SizeFlagsHorizontal = SizeFlags.ExpandFill });
            if (c.Stage == ContractStage.Offered) Button(row, "Accept", "Only what arrives from now on counts. The reward is one of three cards", () => Order(["contract", "accept", $"{c.Id}"]));
        }

        static void Amount(HBoxContainer row, int tonnes, Resource r) { row.AddChild(new Label { Text = $"{tonnes}" }); row.AddChild(new GoodsIcon(r)); }
    }

    private void BuildStation(Station station, string name, ImmutableArray<int> goods)
    {
        Header($"Station {station.Id}   {name}");
        if (goods.All(t => t == 0)) { status.Text = "Empty. Trains leave goods here for later."; return; }
        status.Hide();
        foreach (var r in Industry.Resources)
        {
            if (goods[(int)r] == 0) continue;
            var row = Row();
            row.AddChild(new GoodsIcon(r));
            row.AddChild(new Label { Text = $"{goods[(int)r]} t of {r.Name()}" });
        }
    }

    private static string Describe(ActorState a)
    {
        var recipe = Industry.RecipeOf(a.Kind);
        string Stock(Resource r) => $"{a.Stock[(int)r] / Industry.Tonne} t of {r.Name()}";
        var lines = new List<string>();
        if (recipe.Grows)
        {
            lines.Add(a.Size == 0 ? "Has not grown yet" : $"Has grown {a.Size} {(a.Size == 1 ? "time" : "times")}");
            foreach (var n in Industry.NeedsOf(a)) lines.Add($"{a.Fed[(int)n.Resource] / 100.0:0.#} of {n.Tonnes} t of {n.Resource.Name()}");
        }
        else if (!recipe.Lasts) lines.Add($"{Stock(recipe.Gives!.Value)} left");
        else
        {
            string more = recipe.FromSupplies > 0 ? $", and {recipe.FromSupplies * Industry.WorkPercent(a) / 100.0:0.#} t from supplies" : "";
            lines.Add($"Makes {recipe.PerDay * Industry.WorkPercent(a) / 100.0:0.#} t of {recipe.Gives!.Value.Name()} a minute{more}");
            lines.Add($"Ready: {Stock(recipe.Gives!.Value)}, at most {Industry.Storage} t");
            foreach (var deal in recipe.Deals) if (recipe.FromSupplies > 0 && a.Stock[(int)deal.Takes] >= Industry.Tonne) lines.Add($"Supplies: {Stock(deal.Takes)}");
        }
        if (a.Equipment > 0) lines.Add($"Better equipment: {a.Equipment}");
        if (a.People > 0) lines.Add($"People: {a.People}");
        return string.Join('\n', lines);
    }

    private void Rebuild(string wanted, Action build)
    {
        if (built == wanted) return;
        built = wanted;
        foreach (var child in body.GetChildren()) { body.RemoveChild(child); child.QueueFree(); }
        goals = null;
        fed.Clear();
        build();
        Show();
        // Text that wraps gets its height on the next frame.
        Callable.From(ResetSize).CallDeferred();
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
        if (inside.Length > 0) body.AddChild(scroll);
        Button(body, "New train", "Create an empty train in this depot", () =>
        {
            if (Order(["train", "create", $"{number}"])) Created?.Invoke();
        });
    }

    // Raised after a new train exists, so that the owner can open it.
    public event Action? Created;

    private void BuildTrain(TrainView t, bool parked, int[] others, (int Id, string Name)[] stops, int steel)
    {
        string id = $"{t.Id}";
        Header($"Train {id}");
        // A new route needs the room of everything else.
        if (plan.Count > 0 && stops.Length > 0) { BuildRoute(t, id, stops); return; }
        if (parked)
        {
            var engine = Line("Locomotive");
            string cost = !railway.Rules.Industry || t.Locomotive ? "" : railway.Industry.SpareLocomotives > 0 ? "\nUses a spare one" : $"\nCosts {Railway.LocomotiveSteel} t of steel. Connected stations have {steel} t";
            var add = Button(engine, t.Locomotive ? "Remove" : "Add", "A train has one locomotive" + cost, () => Order(["train", t.Locomotive ? "detach" : "attach", id, "locomotive"]));
            add.Name = "Engine";
            add.Disabled = !t.Locomotive && railway.Rules.Industry && railway.Industry.SpareLocomotives == 0 && steel < Railway.LocomotiveSteel;
            foreach (var kind in Industry.WagonKinds)
            {
                string word = kind.ToString().ToLowerInvariant();
                int spare = railway.Industry.SpareWagons[(int)kind], count = t.Cars[(int)kind];
                var cars = Line($"{kind} wagons   {count}{(spare > 0 ? $"   ({spare} spare)" : "")}");
                foreach (var r in Industry.Resources) if (Industry.WagonFor(r) == kind) cars.AddChild(new GoodsIcon(r));
                string price = !railway.Rules.Industry ? "" : spare > 0 ? "\nUses a spare one" : $"\nCosts {Railway.WagonSteel} t of steel. Connected stations have {steel} t";
                var less = Button(cars, "-1", $"Take off one {word} wagon", () => Order(["train", "detach", id, word]));
                var more = Button(cars, "+1", $"Add one {word} wagon for {Goods.Carries(kind)}{price}", () => Order(["train", "attach", id, word]));
                (less.Name, more.Name) = ($"Less{kind}", $"More{kind}");
                less.Disabled = count == 0;
                more.Disabled = t.Wagons >= railway.WagonLimit || railway.Rules.Industry && spare == 0 && steel < Railway.WagonSteel;
            }
        }
        if (stops.Length > 0 && t.Mode != TrainMode.Crashed) BuildRoute(t, id, stops);
        if (t.Mode != TrainMode.Crashed && (parked || t.Destination == null))
        {
            if (others.Length == 0) body.AddChild(new Label { Text = "Build another depot to send the train to." });
            else
            {
                var trip = Line("Send to");
                goals = List("Depots are numbered on the map");
                foreach (int other in others) goals.AddItem($"Depot {other}", other);
                goal = others.Contains(goal ?? 0) ? goal : others.Contains(t.Destination ?? 0) ? t.Destination : others[0];
                goals.Select(goals.GetItemIndex(goal!.Value));
                goals.ItemSelected += index => goal = goals.GetItemId((int)index);
                trip.AddChild(goals);
                var go = Button(trip, "Go", t.Locomotive ? "Leave when the first block is free" : "Add a locomotive first",
                    () => Order(["train", "send", id, $"{goal}"]));
                go.Disabled = !t.Locomotive;
            }
        }
        if (t.Mode == TrainMode.Running) Button(body, "Stop", "Brake to a stop. The train keeps its blocks", () => Order(["train", "stop", id]));
        else if (t.Mode != TrainMode.Crashed && (!parked || !t.Route.IsEmpty)) Button(body, "Start", "Continue to the destination or along the route", () => Order(["train", "start", id])).Disabled = !t.Locomotive;
        // Asked twice, because a removed train cannot be brought back.
        Button(body, sure ? "Remove for good?" : "Remove train", "Take the train off the map wherever it is", () =>
        {
            if (sure) Order(["train", "remove", id]); else sure = true;
        });
        if (t.Depot is { } depot) Button(body, $"Back to depot {depot}", "Show all trains in this depot", () => Choose(null, depot));
    }

    private static OptionButton List(string hint)
    {
        var list = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new(100, 34), TooltipText = hint };
        list.AddThemeStyleboxOverride("normal", GameBar.Panel("26405a", 10, 5, 6));
        list.AddThemeStyleboxOverride("hover", GameBar.Panel("35587a", 10, 5, 6));
        return list;
    }

    // The player puts stops together one by one, says what each one does and then gives them all to the train.
    private void BuildRoute(TrainView t, string id, (int Id, string Name)[] stops)
    {
        plan.RemoveAll(s => stops.All(o => o.Id != s.Station));
        var head = Line(plan.Count > 0 ? "New route" : t.Route.IsEmpty ? "Route   none" : "Route");
        if (plan.Count == 0 && !t.Route.IsEmpty) Button(head, "Change", "Change this route", () => { plan.AddRange(t.Route); open = null; });
        var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 4);
        IReadOnlyList<Stop> shown = plan.Count > 0 ? plan : t.Route;
        for (int i = 0; i < shown.Count; i++) AddStop(list, i, shown[i], stops.First(o => o.Id == shown[i].Station).Name);
        // A long route still leaves room for the rest.
        var scroll = new ScrollContainer { CustomMinimumSize = new(320, Math.Min(270, shown.Count * 38 + (plan.Count > 0 && open < plan.Count ? 118 : 0))), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        scroll.AddChild(list);
        if (shown.Count > 0) body.AddChild(scroll);
        var row = Line("Next stop");
        var next = List("The train visits the stops one after another, again and again");
        foreach (var (number, name) in stops) next.AddItem(name, number);
        stop = stops.Any(s => s.Id == stop) ? stop : stops.OrderBy(s => plan.Any(p => p.Station == s.Id)).FirstOrDefault(s => plan.Count == 0 || s.Id != plan[^1].Station, stops[0]).Id;
        next.Select(next.GetItemIndex(stop!.Value));
        next.ItemSelected += index => stop = next.GetItemId((int)index);
        row.AddChild(next);
        Button(row, "Add stop", "Add this station with its usual orders", () => { plan.Add(railway.UsualStop(stop!.Value)); (open, stop) = (plan.Count - 1, null); });
        if (plan.Count == 0) return;
        var last = Line("");
        Button(last, "Discard", "Forget the new route", () => { plan.Clear(); open = null; });
        Button(last, "Use route", "Give this route to the train", () =>
        {
            if (Order(["train", "route", id, .. plan.Select(Session.TextOf)])) { plan.Clear(); open = null; }
        }).Disabled = plan.Count < 2;
    }

    // A click on a stop of the new route opens it, and then every resource can be switched.
    private void AddStop(VBoxContainer list, int index, Stop s, string name)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 4);
        bool change = plan.Count > 0;
        var title = Button(row, name, change ? "Choose what the train unloads and loads here" : "Press Change to edit the route", () => { if (change) open = open == index ? null : index; });
        (title.Alignment, title.SizeFlagsHorizontal) = (HorizontalAlignment.Left, SizeFlags.ExpandFill);
        foreach (var (sign, goods) in new[] { ("\u2212", s.Unload), ("+", s.Load) })
        {
            if (goods.IsEmpty) continue;
            row.AddChild(new Label { Text = sign });
            foreach (var r in goods) row.AddChild(new GoodsIcon(r));
        }
        list.AddChild(row);
        if (!change || open != index) return;
        foreach (var (verb, goods) in new[] { ("Unload", s.Unload), ("Load", s.Load) })
        {
            var line = new HBoxContainer();
            line.AddThemeConstantOverride("separation", 4);
            line.AddChild(new Label { Text = "   " + verb, SizeFlagsHorizontal = SizeFlags.ExpandFill });
            foreach (var r in Industry.Resources)
                line.AddChild(new GoodsButton(r, verb, goods.Contains(r), () =>
                {
                    var now = goods.Contains(r) ? goods.Remove(r) : goods.Add(r);
                    plan[index] = verb == "Unload" ? s with { Unload = now } : s with { Load = now };
                }));
            list.AddChild(line);
        }
        var end = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        Button(end, "Remove stop", "Take this stop out of the new route", () => { plan.RemoveAt(index); open = null; });
        list.AddChild(end);
    }

    private static string Row(TrainView t) =>
        $"Train {t.Id}   {(t.Locomotive ? "locomotive" : "no locomotive")}, {t.Wagons} {(t.Wagons == 1 ? "wagon" : "wagons")}";

    private static string Describe(TrainView t, IReadOnlyList<TrainView> trains, (int Id, string Name)[] stops, bool paused, bool game)
    {
        string wait = "";
        if (t.WaitingBlock is { } block)
        {
            string holders = string.Join(", ", trains.Where(o => o.Id != t.Id && o.Blocks.Contains(block)).Select(o => o.Id));
            wait = $"Waiting {t.WaitTicks / GameTime.TicksPerSecond} s for block {block + 1}\n" +
                (holders == "" ? "This train occupies it itself" : $"Train {holders} occupies it");
        }
        string trip = t.Destination is { } to ? $"To depot {to}\n" : t.NextStation is { } next && t.Mode == TrainMode.Running && !t.AtStation ? $"To {stops.First(s => s.Id == next).Name}\n" : "";
        string cargo = t.Cargo.Sum() == 0 ? stops.Length > 0 && t.Wagons > 0 ? $"Empty, room for {t.Capacity} t\n" : "" :
            $"{string.Join(", ", t.Cargo.Select((c, r) => (c, r)).Where(c => c.c > 0).Select(c => $"{c.c} t of {((Resource)c.r).Name()}"))}, room for {t.Capacity} t\n";
        if (game) cargo += t.Coal > 0 ? $"Coal for {t.Coal * Railway.KilometresPerTonne:0.#} km\n" : "Out of coal, so it crawls. It takes coal at any stop that has some\n";
        string blocks = t.Blocks.IsEmpty ? "" : $"\nThis train occupies block {string.Join(", ", t.Blocks.Select(b => b + 1))}";
        string parts = t.Depot != null && t.Mode != TrainMode.Running ? "" : $"{t.Wagons} {(t.Wagons == 1 ? "wagon" : "wagons")}, {t.LengthMm / 1000.0:F0} m\n";
        return parts + cargo + trip + t switch
        {
            { Mode: TrainMode.Crashed } => "Crashed. Remove it to clear the track.",
            { Mode: TrainMode.Lost } => "No way to the destination.\nPress Start once there is one.",
            { WaitingBlock: not null } => wait,
            { Mode: TrainMode.Running, AtStation: true } => $"Loading at {stops.First(s => s.Id == t.NextStation).Name}",
            { Mode: TrainMode.Running, Depot: not null } => paused ? "Leaves when time runs" : "Leaving",
            { Depot: { } depot } => $"Parked in depot {depot}",
            { Mode: TrainMode.Running } => $"Running   {Speed(t)}",
            { SpeedUm: > 0 } => $"Stopping   {Speed(t)}",
            _ => "Stopped"
        } + blocks;
    }

    private static string Speed(TrainView t) => $"{t.SpeedUm * GameTime.TicksPerSecond * 36 / 10_000_000.0:F0} km/h";

    private void Header(string title)
    {
        var row = Line(title);
        row.GetChild<Label>(0).AddThemeFontSizeOverride("font_size", 20);
        Button(row, "Close", "Close this panel (Esc)", () => Choose(null, null));
        body.AddChild(status = new());
    }

    private HBoxContainer Row()
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        body.AddChild(row);
        return row;
    }

    private HBoxContainer Line(string text)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        row.AddChild(new Label { Text = text, SizeFlagsHorizontal = SizeFlags.ExpandFill });
        body.AddChild(row);
        return row;
    }

    private static Button Button(Container parent, string text, string hint, Action action)
    {
        var button = GameBar.Button(text, hint, 44, action);
        parent.AddChild(button);
        return button;
    }

    // For checks. Presses the button with this text or name as a player would.
    public bool Press(string text)
    {
        if (body.FindChildren("*", "Button", true, false).OfType<Button>().FirstOrDefault(b => (b.Text == text || b.Name == text) && !b.Disabled) is not { } button) return false;
        button.EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }
}
