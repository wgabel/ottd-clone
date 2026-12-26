using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;

// Shows the chosen depot or train and sends the player's orders. Every order is a command of the game.
internal partial class Inspector : PanelContainer
{
    public Func<string[], bool> Order = _ => false;
    public int? Depot { get; private set; }
    public int? Train { get; private set; }
    public int? Actor { get; private set; }
    // Stops that the player has chosen and not yet given to the train.
    private readonly List<int> plan = [];
    private int? stop;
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

    public void Choose(int? train, int? depot, int? actor = null)
    {
        (Train, Depot, Actor, goal, stop, sure, built) = (train, depot, actor, null, null, false, "");
        plan.Clear();
        if (train == null && depot == null && actor == null) Hide();
    }

    public void Display(Railway railway, IReadOnlyList<TrainView> trains, bool paused)
    {
        if (Train is { } id)
        {
            if (trains.FirstOrDefault(t => t.Id == id) is not { } train) { Choose(null, null); return; }
            bool parked = train.Depot != null && train.Mode != TrainMode.Running;
            int[] others = [.. railway.Depots.Where(d => d.Id != train.Depot || !parked).Select(d => d.Id)];
            var stops = railway.Stations.Select(s => (s.Id, Name: $"S{s.Id} {railway.Industry.Find(s.Actor)!.Kind.Title()}")).ToArray();
            Rebuild($"train {id} {train.Mode} {train.Depot} {train.Destination} {train.Locomotive} {train.Wagons} {sure} {string.Join(',', others)} {string.Join(',', train.Route)} {string.Join(',', plan)} {string.Join(',', stops)} {railway.LocomotivesLeft} {railway.WagonsLeft}",
                () => BuildTrain(train, parked, others, stops, railway.LocomotivesLeft, railway.WagonsLeft));
            status.Text = Describe(train, trains, stops, paused);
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
            Rebuild($"actor {place}", () => Header(actor.Kind.Title()));
            status.Text = Describe(actor);
        }
    }

    private static string Describe(ActorState a)
    {
        var recipe = Industry.RecipeOf(a.Kind);
        string Stock(Resource r) => $"{a.Stock[(int)r] / Industry.Tonne} t of {r.ToString().ToLowerInvariant()}";
        var lines = new List<string>();
        if (recipe.Makes is { } made)
        {
            lines.Add($"Makes {Industry.PartsPerTick(a) / 100.0:0.#} t of {made.ToString().ToLowerInvariant()} a day{(recipe.Uses.IsEmpty ? "" : $" from as much {string.Join(" and ", recipe.Uses).ToLowerInvariant()}")}");
            lines.Add($"Ready to load: {Stock(made)}, at most {Industry.Storage} t");
            lines.Add($"Better equipment: {a.Upgrades}");
        }
        foreach (var used in recipe.Uses) lines.Add($"Waiting to be used: {Stock(used)}");
        foreach (var c in a.Contracts) lines.Add($"Contract {c.Completed + 1}: {c.Delivered} of {c.Amount} t of {c.Resource.ToString().ToLowerInvariant()}");
        return string.Join('\n', lines);
    }

    private void Rebuild(string wanted, Action build)
    {
        if (built == wanted) return;
        built = wanted;
        foreach (var child in body.GetChildren()) { body.RemoveChild(child); child.QueueFree(); }
        goals = null;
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

    private void BuildTrain(TrainView t, bool parked, int[] others, (int Id, string Name)[] stops, int? engines, int? spare)
    {
        string id = $"{t.Id}";
        Header($"Train {id}");
        if (parked)
        {
            var engine = Line("Locomotive");
            Button(engine, t.Locomotive ? "Remove" : "Add", "A train has one locomotive", () => Order(["train", t.Locomotive ? "detach" : "attach", id, "locomotive"])).Disabled = !t.Locomotive && engines == 0;
            var cars = Line($"Wagons   {t.Wagons}{(spare is { } left ? $"   ({left} left)" : "")}");
            Button(cars, "-1", "Take off one wagon", () => Order(["train", "detach", id, "wagon"])).Disabled = t.Wagons == 0;
            Button(cars, "+1", "Add one wagon", () => Order(["train", "attach", id, "wagon"])).Disabled = spare < 1;
            Button(cars, "+5", "Add five wagons", () => Order(["train", "attach", id, "wagon", "5"])).Disabled = spare < 5;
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

    // The player puts stops together one by one and then gives them all to the train.
    private void BuildRoute(TrainView t, string id, (int Id, string Name)[] stops)
    {
        plan.RemoveAll(s => stops.All(o => o.Id != s));
        var shown = plan.Count > 0 ? plan : [.. t.Route];
        body.AddChild(new Label
        {
            Text = $"{(plan.Count > 0 ? "New route" : "Route")}: {(shown.Count == 0 ? "none" : string.Join(" > ", shown.Select(s => stops.First(o => o.Id == s).Name)))}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new(300, 0)
        });
        var row = Line("Next stop");
        var list = List("The train visits the stops one after another, again and again");
        foreach (var (number, name) in stops) list.AddItem(name, number);
        stop = stops.Any(s => s.Id == stop) ? stop : stops.FirstOrDefault(s => plan.Count == 0 || s.Id != plan[^1], stops[0]).Id;
        list.Select(list.GetItemIndex(stop!.Value));
        list.ItemSelected += index => stop = list.GetItemId((int)index);
        row.AddChild(list);
        Button(row, "Add stop", "Add this station to the new route", () => { plan.Add(stop!.Value); stop = null; });
        if (plan.Count == 0) return;
        var last = Line("");
        Button(last, "Discard", "Forget the new route", plan.Clear);
        Button(last, "Use route", "Give this route to the train", () => { if (Order(["train", "route", id, .. plan.Select(s => $"{s}")])) plan.Clear(); }).Disabled = plan.Count < 2;
    }

    private static string Row(TrainView t) =>
        $"Train {t.Id}   {(t.Locomotive ? "locomotive" : "no locomotive")}, {t.Wagons} {(t.Wagons == 1 ? "wagon" : "wagons")}";

    private static string Describe(TrainView t, IReadOnlyList<TrainView> trains, (int Id, string Name)[] stops, bool paused)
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
            $"{string.Join(", ", t.Cargo.Select((c, r) => (c, r)).Where(c => c.c > 0).Select(c => $"{c.c} t of {((Resource)c.r).ToString().ToLowerInvariant()}"))}, room for {t.Capacity} t\n";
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

    // For checks. Presses the button with this text as a player would.
    public bool Press(string text)
    {
        if (body.FindChildren("*", "Button", true, false).OfType<Button>().FirstOrDefault(b => b.Text == text && !b.Disabled) is not { } button) return false;
        button.EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }
}
