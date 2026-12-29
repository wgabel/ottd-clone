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
    public int? Rift { get; private set; }
    // The position of an empty cell.
    public int? Cell { get; private set; }
    // The route that the player edits, until the train gets it. One of its stops is open and shows its cargo, and one can
    // be held by the mouse.
    private readonly List<Stop> plan = [];
    private int? open, held;
    // While one of these is on, a click on the map goes to this window.
    public bool PicksYards { get; private set; }
    public bool PicksDepot { get; private set; }
    // What follows a place while its window is open.
    private readonly List<Action<ActorState>> live = [];
    private Railway railway = null!;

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

    public void Choose(int? train, int? depot, int? actor = null, int? yard = null, int? rift = null, int? cell = null)
    {
        (Train, Depot, Actor, Yard, Rift, Cell, sure, built, scrolled) = (train, depot, actor, yard, rift, cell, false, "", 0);
        vehicles.Reset();
        StopPicking();
        if (train == null && depot == null && actor == null && yard == null && rift == null && cell == null) Close();
    }

    // Goes back from editing the route or choosing a depot, without an order. Returns whether there was anything to leave.
    public bool StopPicking()
    {
        bool picked = PicksYards || PicksDepot;
        (PicksYards, PicksDepot, open, held) = (false, false, null, null);
        plan.Clear();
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

    public void Display(Railway railway, IReadOnlyList<TrainView> trains, bool paused)
    {
        this.railway = railway;
        if (Train is { } id)
        {
            if (trains.FirstOrDefault(t => t.Id == id) is not { } train) { Choose(null, null); return; }
            if (train.Mode == TrainMode.Crashed) StopPicking();
            bool parked = train.Depot != null && train.Mode != TrainMode.Running;
            int[] others = [.. railway.Depots.Where(d => d.Id != train.Depot || !parked).Select(d => d.Id)];
            var stops = railway.Yards.Select(s => (s.Id, Name: $"Yard {s.Id} {railway.ActorAt(s)?.Kind.Title() ?? "Storage"}")).ToArray();
            plan.RemoveAll(s => stops.All(o => o.Id != s.Yard));
            int steel = parked ? railway.SteelAtHand : 0;
            string spare = $"{string.Join(',', railway.Industry.SpareEngines)} {string.Join(',', railway.Industry.SpareWagons)} {steel / Railway.WagonSteel}";
            Rebuild($"train {id} {train.Mode} {train.Depot} {train.Destination} {train.Next} {train.Engine} {string.Join(',', train.Cars)} {sure} {string.Join(',', others)} {string.Join(',', train.Route.Select(Session.TextOf))} {PicksDepot} {PicksYards} {string.Join(',', plan.Select(Session.TextOf))} {open} {held} {string.Join(',', stops)} {(parked ? spare : "")}",
                () => BuildTrain(train, parked, others, stops, steel));
            var (now, more) = Doing(train, trains, stops, paused);
            Write(doing, now);
            Write(detail, more);
            detail.Visible = more != "";
            Write(status, string.Concat(train.Rifts.Select(id => railway.RiftWith(id)!).Select(r => $"In {r.Kind.Title()} {r.Id}. {(railway.StageOf(r) == RiftStage.Controlled ? r.Kind.Gain() : r.Kind.Harm())}\n")) + Describe(train, railway.Rules.Industry));
            status.Visible = status.Text != "" && !PicksYards && !PicksDepot;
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
            Contract[] contracts = [.. railway.Industry.Contracts.Where(c => c.Actor == place && c.Stage != ContractStage.Completed)];
            string orders = Industry.RecipeOf(actor.Kind).Builds ? string.Join(',', Industry.EngineKinds.Select(k => $"{railway.Industry.WhyNotEngine(k)} {railway.Industry.SpareEngines[(int)k]}")) : "";
            string strange = Industry.RecipeOf(actor.Kind).Stores ? string.Join(',', actor.Stock.Select(s => s > 0)) : "";
            Rebuild($"actor {place} {actor.Size} {orders} {strange} {string.Join(',', contracts.AsEnumerable())}", () => BuildActor(actor, contracts));
            status.Text = Describe(actor);
            status.Visible = status.Text != "";
            foreach (var follow in live) follow(actor);
        }
        else if (Rift is { } torn)
        {
            if (railway.RiftWith(torn) is not { } rift) { Choose(null, null); return; }
            var stage = railway.StageOf(rift);
            Rebuild($"rift {rift} {stage}", () => BuildRift(rift, stage));
        }
        else if (Cell is { } empty)
        {
            if (empty >= railway.Cells.All.Length || railway.Industry.Actors.FirstOrDefault(a => (a.X, a.Y) == (railway.Cells.All[empty].SpotX, railway.Cells.All[empty].SpotY)) is not null) { Choose(null, null); return; }
            Rebuild($"cell {empty} {string.Join(',', Industry.Plans.Select(p => railway.WhyNotPlace(p.Kind, empty)))}", () => BuildCell(empty));
        }
        else if (Yard is { } here)
        {
            if (railway.YardWith(here) is not { } yard) { Choose(null, null); return; }
            var goods = railway.GoodsAt(yard);
            string name = railway.ActorAt(yard)?.Kind.Title() ?? "Storage";
            int stops = railway.Map.YardTracks.Count(t => t.Yard == here);
            string tracks = stops > 0 ? $"Trains stop on {stops} {(stops == 1 ? "track" : "tracks")}" :
                $"Trains cannot stop here. {railway.Map.UnservedTracks.FirstOrDefault(t => t.Yard == here)?.Problem ?? "Lay track from one end of the yard to the other"}";
            Rebuild($"yard {here} {name} {tracks} {string.Join(',', goods)}", () => BuildYard(yard, name, tracks, goods));
        }
    }

    // What the Rift does, what it could do and what its station needs.
    private void BuildRift(Rift rift, RiftStage stage)
    {
        (Title, Subtitle, Image) = (rift.Kind.Title(), $"Rift {rift.Id}{(rift.Twin is { } twin ? $", joined to Rift {twin}" : "")}", "miner");
        var supply = Industry.RecipeOf(Railway.StationOf(rift.Kind)).Supplies[0][0];
        Line("State").AddChild(new Label { Text = stage switch { RiftStage.Raw => "Nobody controls it", RiftStage.Empty => "No supplies left", _ => "Controlled" } });
        Body.AddChild(Text(stage == RiftStage.Controlled ? rift.Kind.Gain() : rift.Kind.Harm()));
        Body.AddChild(Ui.Rule());
        if (stage != RiftStage.Controlled)
        {
            Body.AddChild(Ui.Label(Ui.Note, "While it is controlled"));
            Body.AddChild(Text(rift.Kind.Gain()));
        }
        var row = Row();
        row.AddChild(new Label { Text = "The station uses" });
        row.AddChild(new PictureView(supply));
        row.AddChild(new Label { Text = $"{Industry.StationUse} t of {supply.Name()} a day" });
        if (rift.Station is { } station) Button(Row(), "Open station", "Show the supplies of the station", () => Choose(null, null, station));
        else Body.AddChild(Text("Drop a People card on this Rift to build a station at the marked place. A freight yard beside it brings supplies."));
        // Trains that wait at the edge could never bring them inside.
        if (rift.Kind == RiftKind.Silent && stage != RiftStage.Controlled) Body.AddChild(Text("Build the yard outside the Rift. No train gets in without supplies."));
        if (rift.Kind == RiftKind.Twin && stage != RiftStage.Raw) Body.AddChild(Text("Let track end below the ring in the middle of both Rifts. It goes on from one to the other."));

        static Label Text(string words) => new() { Text = words, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new(300, 0) };
    }

    // What the player can build in an empty cell.
    private void BuildCell(int cell)
    {
        (Title, Subtitle, Image) = ("Empty cell", $"Cell {cell + 1}", "miner");
        Body.AddChild(Ui.Label(Ui.Strong, railway.Industry.GroundAt(railway.Cells.All[cell].SpotX, railway.Cells.All[cell].SpotY)));
        Body.AddChild(Ui.Label(Ui.Note, "Build a place of your own here"));
        foreach (var (kind, steel) in Industry.Plans)
        {
            string? why = railway.WhyNotPlace(kind, cell);
            var row = Line(kind.Title());
            row.AddChild(new PictureView(Resource.Steel));
            row.AddChild(new Label { Text = $"{steel} t" });
            Button(row, "Build", why ?? "It works like every other place of its kind", () => Order(["place", "build", kind.ToString().ToLowerInvariant(), $"{cell + 1}"])).Disabled = why != null;
        }
    }

    // A station shows how much it has and what the Rift does.
    private void BuildStation(ActorState a, Recipe recipe)
    {
        var supply = recipe.Supplies[0][0];
        Bar($"{supply.Title()} in store", supply, Industry.StationRoom, now => now.Stock[(int)supply] / (double)Industry.Tonne, $"The station uses {recipe.Keeps} t a day and takes no more than this");
        var state = Ui.Label(Ui.Note, "");
        Body.AddChild(state);
        live.Add(now =>
        {
            double days = now.Stock[(int)supply] / (double)Industry.Tonne / recipe.Keeps;
            Write(state, days > 0 ? $"The Rift is controlled for {days:0.0} days" : "The Rift is out of control until supplies arrive");
        });
        if (recipe.Gives is { } gives) Bar($"{gives.Title()} ready", gives, Industry.Storage, now => now.Stock[(int)gives] / Industry.Tonne, "What the wreck has given so far. Bring supplies and take it");
        if (railway.Rifts.FirstOrDefault(r => r.Station == a.Id) is { } rift) Button(Row(), $"Show {rift.Kind.Title()}", "What this Rift does", () => Choose(null, null, rift: rift.Id));
    }

    // Goods that wait at the engine works, and the locomotives that they can become.
    private void BuildWorks(Recipe recipe)
    {
        foreach (var deal in recipe.Deals) Pair($"{deal.Takes.Title()} here", now => $"{now.Stock[(int)deal.Takes] / Industry.Tonne} t");
        foreach (var kind in Industry.EngineKinds)
        {
            var price = Industry.PriceOf(kind);
            if (price.IsEmpty) continue;
            Body.AddChild(Ui.Rule());
            int spare = railway.Industry.SpareEngines[(int)kind];
            string? why = railway.Industry.WhyNotEngine(kind);
            var build = Button(Line($"{kind.Title()}{(spare > 0 ? $"   ({spare} spare)" : "")}"), "Build", why ?? "It joins your spare parts. Add it to a train in a depot", () => Order(["engine", "build", kind.ToString().ToLowerInvariant()]));
            build.Disabled = why != null;
            Body.AddChild(Ui.Label(Ui.Note, kind.Effect()));
            var row = Row();
            foreach (var (resource, tonnes) in price)
            {
                row.AddChild(new PictureView(resource));
                row.AddChild(new Label { Text = $"{tonnes} t {resource.Name()}" });
            }
        }
    }

    // When the Wanderer goes, and what holds it.
    private void BuildWanderer()
    {
        Pair("Moves on in", _ => $"{railway.Industry.WandererLeavesIn / (double)Industry.TicksPerDay:0.0} days");
        Pair("Cold light brought", now => $"{now.Stock[(int)Resource.ColdLight] / Industry.Tonne} / {railway.Industry.HoldCost} t");
        Body.AddChild(Ui.Label(Ui.Note, $"Enough cold light holds it for {Industry.HoldDays} days more"));
        Pair("Goes next to", _ => railway.Industry.WandererNext == null ? $"known {Industry.WandererSeen} days before" : "the marked place");
    }

    // What it makes or needs, then what it swaps, then its contracts.
    private void BuildActor(ActorState a, Contract[] contracts)
    {
        var recipe = Industry.RecipeOf(a.Kind);
        (Title, Subtitle, Image) = (a.Kind.Title(), recipe.Grows ? $"Growth step {a.Size}" : "", recipe.Grows ? "city" : "miner");
        if (railway.Industry.ReasonFor(a) is { } reason) Body.AddChild(Ui.Label(Ui.Note, reason));
        foreach (var need in Industry.NeedsOf(a))
            Bar(need.Resource.Title(), need.Resource, need.Tonnes, now => now.Fed[(int)need.Resource] / 100.0,
                $"The city needs {need.Tonnes} t of {need.Resource.Name()} to grow. It grows when every bar is full, and that makes a People card");
        if (recipe.Grows)
        {
            var missing = Ui.Label(Ui.Strong, "");
            Body.AddChild(missing);
            live.Add(now => Write(missing, string.Join(" and ", Industry.NeedsOf(now).Select(n => (n, Left: n.Tonnes - now.Fed[(int)n.Resource] / 100.0)).Where(m => m.Left > 0)
                .Select(m => $"{m.Left:0.#} t of {m.n.Resource.Name()}")) + " to grow"));
        }
        else if (recipe.Stores)
        {
            foreach (var r in Industry.Resources) if (r <= Resource.Scrap || a.Stock[(int)r] > 0) Pair(r.Title(), now => $"{now.Stock[(int)r] / Industry.Tonne} t");
            Pair("Food grown here", now => $"{recipe.PerDay * Industry.WorkPercent(now) / 100.0:0.#} t/day");
            Body.AddChild(Ui.Rule());
            Body.AddChild(Ui.Label(Ui.Note, "Pays for all that you build. Trains fill it through a freight yard on its ground"));
        }
        else if (recipe.Keeps > 0) BuildStation(a, recipe);
        else if (recipe.Builds) BuildWorks(recipe);
        else if (recipe.Gives is { } gives)
        {
            if (recipe.Lasts)
            {
                BuildProduction(gives);
                if (recipe.FromSupplies > 0) BuildConsumption(recipe);
                if (recipe.Roams) BuildWanderer();
            }
            else Pair($"{gives.Title()} left", now => $"{now.Stock[(int)gives] / Industry.Tonne} t");
        }
        status = new();
        Body.AddChild(status);

        // A place that can be boosted tells its prices in the hints of its supplies.
        var deals = recipe.FromSupplies > 0 ? [] : recipe.Deals;
        if (deals.Any()) Body.AddChild(Ui.Rule());
        foreach (var deal in deals)
        {
            var row = Row();
            Amount(row, deal.Pay, deal.Takes);
            if (deal.Get == 0) continue;
            row.AddChild(new Label { Text = "\u2192" });
            Amount(row, deal.Get, recipe.Gives!.Value);
        }
        if (deals.Any(d => d.Get > 0)) Body.AddChild(Ui.Label(Ui.Note, "Paid into your freight yard"));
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
            row.AddChild(new PictureView(Pictures.Of(r), r.Title(), 30));
            row.AddChild(new Label { Text = $"{tonnes} t {r.Name()}" });
        }
    }

    // What the place makes, how much waits there and whether it is boosted.
    private void BuildProduction(Resource gives)
    {
        var head = Row();
        head.CustomMinimumSize = new(0, 28);
        var title = Ui.Label(Ui.Kind, "");
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var tag = Ui.Tag("Boosted!", Ui.Boost);
        head.AddChild(title);
        head.AddChild(tag);
        live.Add(now =>
        {
            Write(title, Industry.IsFull(now) ? "Production (stopped)" : "Production");
            tag.Visible = Industry.IsBoosted(now);
        });
        StockLine(gives, now => $"{Industry.Ready(now)} / {Industry.Storage} t", Industry.MakesPerDay, "What the place has for you. It stops when it is full");
    }

    // The supplies of the place, how long they last, and what it needs for the boost.
    private void BuildConsumption(Recipe recipe)
    {
        Body.AddChild(Ui.Rule());
        Body.AddChild(Ui.Label(Ui.Kind, "Consumption"));
        foreach (var r in recipe.Supplies.SelectMany(s => s))
        {
            var deal = recipe.Deals.First(d => d.Takes == r);
            StockLine(r, now => $"{now.Stock[(int)r] / (double)Industry.Tonne:0.#} t", now => Industry.UsesPerDay(now, r),
                $"Bring {deal.Pay} t of {r.Name()} and get {deal.Get} t of {recipe.Gives!.Value.Name()} in your freight yard");
        }
        var lasts = Ui.Label(Ui.Note, "");
        (lasts.MouseFilter, lasts.TooltipText) = (MouseFilterEnum.Stop, "A day lasts a minute at normal speed. Nothing is used while the place is stopped");
        Body.AddChild(lasts);
        live.Add(now => Write(lasts, $"Enough for {Industry.SuppliesOf(now).Min(s => s.Ticks) / (double)Industry.TicksPerDay:0.#} days of boost"));

        var box = new PanelContainer();
        var lines = new VBoxContainer();
        lines.AddThemeConstantOverride("separation", 2);
        var first = new HBoxContainer();
        Label state = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill }, more = new();
        first.AddChild(state);
        first.AddChild(more);
        lines.AddChild(first);
        var needs = new HBoxContainer();
        needs.AddThemeConstantOverride("separation", 6);
        needs.AddChild(Ui.Label("Needs", 14, new(Ui.Ink, 0.65f)));
        for (int i = 0; i < recipe.Supplies.Length; i++)
        {
            int index = i;
            string name = string.Join(" or ", recipe.Supplies[i].Select(r => r.Name()));
            PictureView there = new(Picture.Yes, "There is some", 12), missing = new(Picture.No, "Missing", 12);
            var amount = Ui.Label("", 14);
            foreach (var part in new Control[] { there, missing, amount }) needs.AddChild(part);
            live.Add(now =>
            {
                missing.Visible = Industry.SuppliesOf(now)[index].Use == SupplyUse.Missing;
                there.Visible = !missing.Visible;
                Write(amount, $"{Industry.NeedsPerDay(now):0.#} t {name}/day");
            });
        }
        lines.AddChild(needs);
        box.AddChild(lines);
        Body.AddChild(box);
        bool? shown = null;
        live.Add(now =>
        {
            Write(more, $"+{Industry.BoostPerDay(now):0.#} t {recipe.Gives!.Value.Name()}/day");
            bool boosted = Industry.IsBoosted(now);
            if (shown == boosted) return;
            shown = boosted;
            state.Text = boosted ? "Boosted" : "Not boosted";
            box.AddThemeStyleboxOverride("panel", Ui.BoostStrip(boosted));
        });
    }

    // A resource with its amount, its change in a day and a bar. Supplies have no limit, so their bars are full at the
    // same amount as the storage.
    private void StockLine(Resource r, Func<ActorState, string> amount, Func<ActorState, decimal> perDay, string hint)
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
        Meter(column, r, Industry.Storage, now => now.Stock[(int)r] / (double)Industry.Tonne, hint);
        live.Add(now =>
        {
            Write(held, amount(now));
            Write(rate, $"{perDay(now):0.#} t/day");
        });
    }

    private void Meter(Container parent, Resource r, int most, Func<ActorState, double> value, string hint)
    {
        var bar = new ProgressBar { MaxValue = most, Step = 0.01, CustomMinimumSize = new(0, 12), ShowPercentage = false, TooltipText = hint };
        bar.AddThemeStyleboxOverride("fill", Ui.Box(Pictures.Tint(Pictures.Of(r)), 2, 2, edge: Ui.Ink));
        parent.AddChild(bar);
        live.Add(now => bar.Value = value(now));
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
        Meter(Body, r, most, value, hint);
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
        var lines = new List<string>();
        if (a.Equipment > 0) lines.Add($"Better equipment: {a.Equipment}");
        if (a.People > 0) lines.Add($"People: {a.People}");
        return string.Join('\n', lines);
    }

    private void Rebuild(string wanted, Action build)
    {
        if (built == wanted) return;
        built = wanted;
        foreach (var child in Body.GetChildren()) { Body.RemoveChild(child); if (child != vehicles) child.QueueFree(); }
        (route, line) = (null, null);
        blocks.Clear();
        live.Clear();
        Subtitle = "";
        Body.CustomMinimumSize = new(Train == null ? 340 : 430, 0);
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

    private void BuildTrain(TrainView t, bool parked, int[] others, (int Id, string Name)[] stops, int steel)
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
        // Both need the room of everything else.
        status.Visible = !PicksYards && !PicksDepot;
        if (PicksYards) { Body.AddChild(status); BuildEditor(t, id, stops); return; }
        if (PicksDepot) { Body.AddChild(status); BuildDepots(others); return; }
        if (t.Locomotive || t.Wagons > 0) Body.AddChild(vehicles);
        BuildOrders(t, id, parked, others);
        Body.AddChild(status);
        if (stops.Length > 0 && t.Mode != TrainMode.Crashed) BuildRoute(t, stops);
        if (parked)
        {
            Body.AddChild(Ui.Rule());
            var engine = Line(t.Engine?.Title() ?? "Locomotive");
            // Better ones are only for those who have them.
            if (!t.Locomotive)
                foreach (var kind in Industry.EngineKinds)
                    if (kind != EngineKind.Coal && railway.Industry.SpareEngines[(int)kind] is > 0 and var ready)
                        Button(engine, $"{kind} ({ready})", $"Add a {kind.Title().ToLowerInvariant()}. {kind.Effect()}", () => Order(["train", "attach", id, kind.ToString().ToLowerInvariant()]));
            string cost = !railway.Rules.Industry || t.Locomotive ? "" : railway.Industry.SpareLocomotives > 0 ? "\nUses a spare one" : $"\nCosts {Railway.LocomotiveSteel} t of steel. Your homestead has {steel} t";
            var add = Button(engine, t.Locomotive ? "Remove" : "Add", "A train has one locomotive" + cost, () => Order(["train", t.Locomotive ? "detach" : "attach", id, "locomotive"]));
            add.Name = "Engine";
            add.Disabled = !t.Locomotive && railway.Rules.Industry && railway.Industry.SpareLocomotives == 0 && steel < Railway.LocomotiveSteel;
            foreach (var kind in Industry.WagonKinds)
            {
                string word = kind.ToString().ToLowerInvariant();
                int spare = railway.Industry.SpareWagons[(int)kind], count = t.Cars[(int)kind];
                var cars = Line($"{kind} wagons   {count}{(spare > 0 ? $"   ({spare} spare)" : "")}");
                foreach (var r in Industry.Resources) if (Industry.WagonFor(r) == kind) cars.AddChild(new PictureView(r));
                string price = !railway.Rules.Industry ? "" : spare > 0 ? "\nUses a spare one" : $"\nCosts {Railway.WagonSteel} t of steel. Your homestead has {steel} t";
                var less = Button(cars, "-1", $"Take off one {word} wagon", () => Order(["train", "detach", id, word]));
                var more = Button(cars, "+1", $"Add one {word} wagon for {Goods.Carries(kind)}{price}", () => Order(["train", "attach", id, word]));
                (less.Name, more.Name) = ($"Less{kind}", $"More{kind}");
                less.Disabled = count == 0;
                more.Disabled = t.Wagons >= railway.WagonLimitOf(t.Engine) || railway.Rules.Industry && spare == 0 && steel < Railway.WagonSteel;
            }
        }
        var last = Row();
        // Asked twice, because a removed train cannot be brought back.
        Button(last, sure ? "Remove for good?" : "Remove train", "Take the train off the map wherever it is", () =>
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

    private void BuildRoute(TrainView t, (int Id, string Name)[] stops)
    {
        Body.AddChild(Ui.Rule());
        var head = Line(t.Route.IsEmpty ? "No route yet" : "Route");
        Button(head, t.Route.IsEmpty ? "Create route" : "Edit route", "Choose yards and what the train does there", () =>
        {
            plan.AddRange(t.Route);
            (PicksYards, scrolled) = (true, 0);
        });
        if (t.Route.IsEmpty) return;
        ShowStops(t.Next);
        for (int i = 0; i < t.Route.Length; i++)
        {
            var row = StopRow(t.Route[i], stops);
            row.CustomMinimumSize = new(0, 42);
            if (Wait(t.Route[i]) is { } wait) row.AddChild(Ui.Label(Ui.Note, wait));
            line!.Add(row);
        }
        Repeats(t.Route.Length);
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

    // The player clicks yards on the map, puts the stops in order, says what each one does and then gives them all to the train.
    private void BuildEditor(TrainView t, string id, (int Id, string Name)[] stops)
    {
        Body.AddChild(Ui.Label(Ui.Note, "Click yards on the map to add stops. Drag a stop to move it."));
        if (plan.Count > 0) ShowStops(null);
        for (int i = 0; i < plan.Count; i++) AddStop(i, plan[i], stops);
        string? wrong = Railway.WhyNotRoute(plan);
        if (wrong != null) Body.AddChild(Ui.Label(Ui.Note, wrong));
        else if (plan.Count > 1) Repeats(plan.Count);
        Choices(Row(), "Add a stop from the list\u2026", stops, AddYard);
        var last = Row();
        Button(last, "Cancel", "Keep the old route (Esc)", () => StopPicking());
        Button(last, "Clear stops", "Start again without stops", () => { plan.Clear(); open = null; }).Disabled = plan.Count == 0;
        var save = Button(last, t.Locomotive ? "Save and run" : "Save route", t.Locomotive ? "The train follows this route at once" : "The train needs a locomotive before it can run", () =>
        {
            if (Order(["train", "route", id, .. plan.Select(Session.TextOf)])) StopPicking();
        });
        (save.Disabled, save.SizeFlagsHorizontal) = (plan.Count < 2 || wrong != null, SizeFlags.ExpandFill);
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
                foreach (var r in Industry.Resources.Where(r => r <= Resource.Scrap || !railway.Rifts.IsEmpty))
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
        $"Train {t.Id}   {(t.Locomotive ? "locomotive" : "no locomotive")}, {t.Wagons} {(t.Wagons == 1 ? "wagon" : "wagons")}";

    // What the train does now in a few words, and what follows from that.
    private static (string Now, string More) Doing(TrainView t, IReadOnlyList<TrainView> trains, (int Id, string Name)[] stops, bool paused)
    {
        string? next = t.NextYard is { } n ? stops.First(s => s.Id == n).Name : null;
        string goal = t.Destination is { } to ? $"depot {to}" : next ?? "nowhere";
        string trip = t.Destination == null ? "" : $"{(t.Route.IsEmpty ? "" : "The route is on hold. ")}The train parks when it arrives.";
        if (t.WaitingRift is { } closed)
            return ($"Waiting on the way to {goal}", $"{t.WaitTicks / GameTime.TicksPerSecond} s in front of Rift {closed}, whose station has no supplies.");
        if (t.WaitingBlock is { } block)
        {
            string holders = string.Join(", ", trains.Where(o => o.Id != t.Id && o.Blocks.Contains(block)).Select(o => o.Id));
            return ($"Waiting on the way to {goal}", $"{t.WaitTicks / GameTime.TicksPerSecond} s for block {block + 1}. {(holders == "" ? "This train occupies it itself" : $"Train {holders} occupies it")}.");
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

    private static string Describe(TrainView t, bool game)
    {
        string coal = game && t.Locomotive && t.Coal <= 0 ? "Out of coal, so it crawls\n" : "";
        string parts = t.Depot != null && t.Mode != TrainMode.Running ? "" : $"{t.Wagons} {(t.Wagons == 1 ? "wagon" : "wagons")}, {t.LengthMm / 1000.0:F0} m{(t.SpeedUm > 0 ? $", {Goods.Speed(t)}" : "")}\n";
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
