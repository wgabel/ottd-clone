using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Transport.Persistence;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;

// Shows the chosen depot, train, place or yard and sends the player's orders. Every order is a command of the game.
internal partial class Inspector : PopupWindow
{
    public Func<string[], bool> Order = _ => false;
    public int? Depot { get; private set; }
    public int? Train { get; private set; }
    public int? Actor { get; private set; }
    public int? Yard { get; private set; }
    // Stops that the player has chosen and not yet given to the train. One of them is open and shows what it does.
    private readonly List<Stop> plan = [];
    private int? stop, open;
    // What follows a place while its window is open.
    private readonly List<Action<ActorState>> live = [];
    private Railway railway = null!;

    private Label status = new();
    private OptionButton? goals;
    // What the controls were built for. They stay in place while only the text changes, so that a click never misses.
    private string built = "";
    private int? goal;
    private bool sure;

    public override void _Ready()
    {
        Body.CustomMinimumSize = new(340, 0);
        Closed += () => Choose(null, null);
    }

    public void Choose(int? train, int? depot, int? actor = null, int? yard = null)
    {
        (Train, Depot, Actor, Yard, goal, stop, open, sure, built) = (train, depot, actor, yard, null, null, null, false, "");
        plan.Clear();
        if (train == null && depot == null && actor == null && yard == null) Close();
    }

    public void Display(Railway railway, IReadOnlyList<TrainView> trains, bool paused)
    {
        this.railway = railway;
        if (Train is { } id)
        {
            if (trains.FirstOrDefault(t => t.Id == id) is not { } train) { Choose(null, null); return; }
            bool parked = train.Depot != null && train.Mode != TrainMode.Running;
            int[] others = [.. railway.Depots.Where(d => d.Id != train.Depot || !parked).Select(d => d.Id)];
            var stops = railway.Yards.Select(s => (s.Id, Name: $"Yard {s.Id} {railway.ActorAt(s)?.Kind.Title() ?? "Stockpile"}")).ToArray();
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
            foreach (var follow in live) follow(actor);
        }
        else if (Yard is { } here)
        {
            if (railway.YardWith(here) is not { } yard) { Choose(null, null); return; }
            var goods = railway.GoodsAt(yard);
            string name = railway.ActorAt(yard)?.Kind.Title() ?? "Stockpile";
            int stops = railway.Map.YardTracks.Count(t => t.Yard == here);
            string tracks = stops > 0 ? $"Trains stop on {stops} {(stops == 1 ? "track" : "tracks")}" :
                $"Trains cannot stop here. {railway.Map.UnservedTracks.FirstOrDefault(t => t.Yard == here)?.Problem ?? "Lay track from one end of the yard to the other"}";
            Rebuild($"yard {here} {name} {tracks} {string.Join(',', goods)}", () => BuildYard(yard, name, tracks, goods));
        }
    }

    // What it makes or needs, then what it swaps, then its contracts.
    private void BuildActor(ActorState a, Contract[] contracts)
    {
        var recipe = Industry.RecipeOf(a.Kind);
        (Title, Subtitle, Image) = (a.Kind.Title(), recipe.Grows ? $"Growth step {a.Size}" : $"Place {a.Id}", recipe.Grows ? "city" : "miner");
        foreach (var need in Industry.NeedsOf(a))
            Bar(need.Resource.ToString(), need.Resource, need.Tonnes, now => now.Fed[(int)need.Resource] / 100.0,
                $"The city needs {need.Tonnes} t of {need.Resource.Name()} to grow. It grows when every bar is full, and that makes a People card");
        if (recipe.Grows)
        {
            var missing = Ui.Label(Ui.Strong, "");
            Body.AddChild(missing);
            live.Add(now => Write(missing, string.Join(" and ", Industry.NeedsOf(now).Select(n => (n, Left: n.Tonnes - now.Fed[(int)n.Resource] / 100.0)).Where(m => m.Left > 0)
                .Select(m => $"{m.Left:0.#} t of {m.n.Resource.Name()}")) + " to grow"));
        }
        else if (recipe.Gives is { } gives)
        {
            if (recipe.Lasts)
            {
                Bar($"{gives} ready", gives, Industry.Storage, now => now.Stock[(int)gives] / Industry.Tonne, "What the place has for you. It stops when it is full");
                Pair("Production", now => $"{recipe.PerDay * Industry.WorkPercent(now) / 100.0:0.#} t/day");
                if (recipe.FromSupplies > 0) Pair("From supplies", now => $"+{recipe.FromSupplies * Industry.WorkPercent(now) / 100.0:0.#} t/day");
            }
            else Pair($"{gives} left", now => $"{now.Stock[(int)gives] / Industry.Tonne} t");
        }
        status = new();
        Body.AddChild(status);

        if (recipe.Deals.Any()) Body.AddChild(Ui.Rule());
        foreach (var deal in recipe.Deals)
        {
            var row = Row();
            Amount(row, deal.Pay, deal.Takes);
            if (deal.Get == 0) continue;
            row.AddChild(new Label { Text = "\u2192" });
            Amount(row, deal.Get, recipe.Gives!.Value);
        }
        if (recipe.Deals.Any(d => d.Get > 0)) Body.AddChild(Ui.Label(Ui.Note, "Paid into your freight yard"));
        if (recipe.Grows)
        {
            var row = Row();
            row.AddChild(new PictureView(Picture.People, "", 30));
            row.AddChild(Ui.Label(Ui.Note, "Reward"));
            row.AddChild(new Label { Text = "1 People card" });
            if (Industry.NextNeedsOf(a).ToArray() is { Length: > 0 } later)
                Body.AddChild(Ui.Label(Ui.Note, $"The next step adds {string.Join(" and ", later.Select(n => $"{n.Tonnes} t of {n.Resource.Name()}"))}"));
        }
        foreach (var c in contracts)
        {
            Body.AddChild(Ui.Rule());
            var row = Row();
            var words = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            words.AddThemeConstantOverride("separation", 0);
            bool offered = c.Stage == ContractStage.Offered;
            var name = Ui.Label(Ui.Note, offered ? "New contract" : "Contract");
            name.AddThemeFontSizeOverride("font_size", 21);
            words.AddChild(name);
            words.AddChild(Ui.Label(Ui.Strong, offered ? $"Deliver {c.Amount} t of {c.Resource.Name()}" : $"{c.Delivered} of {c.Amount} t of {c.Resource.Name()}"));
            words.AddChild(Ui.Label(Ui.Note, "Choose 1 of 3 cards"));
            row.AddChild(words);
            if (!offered) continue;
            var accept = Button(row, "Accept", "Only what arrives from now on counts", () => Order(["contract", "accept", $"{c.Id}"]));
            (accept.CustomMinimumSize, accept.SizeFlagsVertical) = (new(96, 34), SizeFlags.ShrinkCenter);
        }

        static void Amount(HBoxContainer row, int tonnes, Resource r)
        {
            row.AddChild(new PictureView(Pictures.Of(r), r.ToString(), 30));
            row.AddChild(new Label { Text = $"{tonnes} t {r.Name()}" });
        }
    }

    // A name at the left and a number at the right that follows the game.
    private void Pair(string name, Func<ActorState, string> value)
    {
        var number = new Label();
        Line(name).AddChild(number);
        live.Add(now => Write(number, value(now)));
    }

    private void Bar(string name, Resource r, int most, Func<ActorState, double> value, string hint)
    {
        Pair(name, now => $"{value(now):0.#} / {most} t");
        var bar = new ProgressBar { MaxValue = most, Step = 0.01, CustomMinimumSize = new(0, 12), ShowPercentage = false, TooltipText = hint };
        bar.AddThemeStyleboxOverride("fill", Ui.Box(Pictures.Tint(Pictures.Of(r)), 2, 2, edge: Ui.Ink));
        Body.AddChild(bar);
        live.Add(now => bar.Value = value(now));
    }

    private static void Write(Label label, string text) { if (label.Text != text) label.Text = text; }

    private void BuildYard(Yard yard, string name, string tracks, ImmutableArray<int> goods)
    {
        Header(name);
        Subtitle = $"Freight yard {yard.Id}";
        Body.AddChild(Ui.Label(Ui.Note, tracks));
        if (goods.All(t => t == 0)) { status.Text = "Empty. Trains leave goods here for later."; return; }
        status.Hide();
        foreach (var r in Industry.Resources)
        {
            if (goods[(int)r] == 0) continue;
            var row = Row();
            row.AddChild(new PictureView(r));
            row.AddChild(new Label { Text = $"{goods[(int)r]} t of {r.Name()}" });
        }
    }

    private static string Describe(ActorState a)
    {
        var recipe = Industry.RecipeOf(a.Kind);
        var lines = new List<string>();
        foreach (var deal in recipe.Deals) if (recipe.FromSupplies > 0 && a.Stock[(int)deal.Takes] >= Industry.Tonne) lines.Add($"Supplies: {a.Stock[(int)deal.Takes] / Industry.Tonne} t of {deal.Takes.Name()}");
        if (a.Equipment > 0) lines.Add($"Better equipment: {a.Equipment}");
        if (a.People > 0) lines.Add($"People: {a.People}");
        return string.Join('\n', lines);
    }

    private void Rebuild(string wanted, Action build)
    {
        if (built == wanted) return;
        built = wanted;
        foreach (var child in Body.GetChildren()) { Body.RemoveChild(child); child.QueueFree(); }
        goals = null;
        live.Clear();
        Subtitle = "";
        build();
        Open();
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

    private void BuildTrain(TrainView t, bool parked, int[] others, (int Id, string Name)[] stops, int steel)
    {
        string id = $"{t.Id}";
        Header($"Train {id}");
        // A new route needs the room of everything else.
        if (plan.Count > 0 && stops.Length > 0) { BuildRoute(t, id, stops); return; }
        if (parked)
        {
            var engine = Line("Locomotive");
            string cost = !railway.Rules.Industry || t.Locomotive ? "" : railway.Industry.SpareLocomotives > 0 ? "\nUses a spare one" : $"\nCosts {Railway.LocomotiveSteel} t of steel. Connected yards have {steel} t";
            var add = Button(engine, t.Locomotive ? "Remove" : "Add", "A train has one locomotive" + cost, () => Order(["train", t.Locomotive ? "detach" : "attach", id, "locomotive"]));
            add.Name = "Engine";
            add.Disabled = !t.Locomotive && railway.Rules.Industry && railway.Industry.SpareLocomotives == 0 && steel < Railway.LocomotiveSteel;
            foreach (var kind in Industry.WagonKinds)
            {
                string word = kind.ToString().ToLowerInvariant();
                int spare = railway.Industry.SpareWagons[(int)kind], count = t.Cars[(int)kind];
                var cars = Line($"{kind} wagons   {count}{(spare > 0 ? $"   ({spare} spare)" : "")}");
                foreach (var r in Industry.Resources) if (Industry.WagonFor(r) == kind) cars.AddChild(new PictureView(r));
                string price = !railway.Rules.Industry ? "" : spare > 0 ? "\nUses a spare one" : $"\nCosts {Railway.WagonSteel} t of steel. Connected yards have {steel} t";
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
            if (others.Length == 0) Body.AddChild(new Label { Text = "Build another depot to send the train to." });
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
        if (t.Mode == TrainMode.Running) Button(Body, "Stop", "Brake to a stop. The train keeps its blocks", () => Order(["train", "stop", id]));
        else if (t.Mode != TrainMode.Crashed && (!parked || !t.Route.IsEmpty)) Button(Body, "Start", "Continue to the destination or along the route", () => Order(["train", "start", id])).Disabled = !t.Locomotive;
        // Asked twice, because a removed train cannot be brought back.
        Button(Body, sure ? "Remove for good?" : "Remove train", "Take the train off the map wherever it is", () =>
        {
            if (sure) Order(["train", "remove", id]); else sure = true;
        });
        if (t.Depot is { } depot) Button(Body, $"Back to depot {depot}", "Show all trains in this depot", () => Choose(null, depot));
    }

    private static OptionButton List(string hint)
    {
        return new() { FocusMode = FocusModeEnum.None, CustomMinimumSize = new(100, 34), TooltipText = hint };
    }

    // The player puts stops together one by one, says what each one does and then gives them all to the train.
    private void BuildRoute(TrainView t, string id, (int Id, string Name)[] stops)
    {
        plan.RemoveAll(s => stops.All(o => o.Id != s.Yard));
        var head = Line(plan.Count > 0 ? "New route" : t.Route.IsEmpty ? "Route   none" : "Route");
        if (plan.Count == 0 && !t.Route.IsEmpty) Button(head, "Change", "Change this route", () => { plan.AddRange(t.Route); open = null; });
        var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 4);
        IReadOnlyList<Stop> shown = plan.Count > 0 ? plan : t.Route;
        for (int i = 0; i < shown.Count; i++) AddStop(list, i, shown[i], stops.First(o => o.Id == shown[i].Yard).Name);
        // A long route still leaves room for the rest.
        var scroll = new ScrollContainer { CustomMinimumSize = new(320, Math.Min(230, shown.Count * 38 + (plan.Count > 0 && open < plan.Count ? 118 : 0))), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        scroll.AddChild(list);
        if (shown.Count > 0) Body.AddChild(scroll);
        var row = Line("Next stop");
        var next = List("The train visits the stops one after another, again and again");
        foreach (var (number, name) in stops) next.AddItem(name, number);
        stop = stops.Any(s => s.Id == stop) ? stop : stops.OrderBy(s => plan.Any(p => p.Yard == s.Id)).FirstOrDefault(s => plan.Count == 0 || s.Id != plan[^1].Yard, stops[0]).Id;
        next.Select(next.GetItemIndex(stop!.Value));
        next.ItemSelected += index => stop = next.GetItemId((int)index);
        row.AddChild(next);
        Button(row, "Add stop", "Add this yard with its usual orders", () => { plan.Add(railway.UsualStop(stop!.Value)); (open, stop) = (plan.Count - 1, null); });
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
            foreach (var r in goods) row.AddChild(new PictureView(r));
        }
        list.AddChild(row);
        if (!change || open != index) return;
        foreach (var (verb, goods) in new[] { ("Unload", s.Unload), ("Load", s.Load) })
        {
            var line = new HBoxContainer();
            line.AddThemeConstantOverride("separation", 4);
            line.AddChild(new Label { Text = "   " + verb, SizeFlagsHorizontal = SizeFlags.ExpandFill });
            foreach (var r in Industry.Resources)
                line.AddChild(new IconButton(Pictures.Of(r), $"{verb} {r.Name()}: {(goods.Contains(r) ? "yes" : "no")}", () =>
                {
                    var now = goods.Contains(r) ? goods.Remove(r) : goods.Add(r);
                    plan[index] = verb == "Unload" ? s with { Unload = now } : s with { Load = now };
                }) { Name = $"{verb}{r}", Lit = goods.Contains(r) });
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
        string trip = t.Destination is { } to ? $"To depot {to}\n" : t.NextYard is { } next && t.Mode == TrainMode.Running && !t.AtYard ? $"To {stops.First(s => s.Id == next).Name}\n" : "";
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
            { Mode: TrainMode.Running, AtYard: true } => $"Loading at {stops.First(s => s.Id == t.NextYard).Name}",
            { Mode: TrainMode.Running, Depot: not null } => paused ? "Leaves when time runs" : "Leaving",
            { Depot: { } depot } => $"Parked in depot {depot}",
            { Mode: TrainMode.Running } => $"Running   {Speed(t)}",
            { SpeedUm: > 0 } => $"Stopping   {Speed(t)}",
            _ => "Stopped"
        } + blocks;
    }

    private static string Speed(TrainView t) => $"{t.SpeedUm * GameTime.TicksPerSecond * 36 / 10_000_000.0:F0} km/h{(Math.Abs(t.Slope) < 0.05 ? "" : $", {(t.Slope > 0 ? "up" : "down")} {Math.Abs(t.Slope):F1}%")}";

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
