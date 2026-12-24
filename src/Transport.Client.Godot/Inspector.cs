using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;

// Shows the chosen depot or train and sends the player's orders. Every order is a command of the game.
internal partial class Inspector : PanelContainer
{
    public Func<string[], bool> Order = _ => false;
    public int? Depot { get; private set; }
    public int? Train { get; private set; }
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

    public void Choose(int? train, int? depot)
    {
        (Train, Depot, goal, sure, built) = (train, depot, null, false, "");
        if (train == null && depot == null) Hide();
    }

    public void Display(Railway railway, IReadOnlyList<TrainView> trains)
    {
        if (Train is { } id)
        {
            if (trains.FirstOrDefault(t => t.Id == id) is not { } train) { Choose(null, null); return; }
            bool parked = train.Depot != null && train.Mode != TrainMode.Running;
            int[] others = [.. railway.Depots.Where(d => d.Id != train.Depot).Select(d => d.Id)];
            Rebuild($"train {id} {train.Mode} {train.Depot} {train.Destination} {train.Locomotive} {train.Wagons} {sure} {(parked ? string.Join(',', others) : "")}",
                () => BuildTrain(train, parked, others));
            status.Text = Describe(train, trains);
        }
        else if (Depot is { } number)
        {
            if (railway.Depots.All(d => d.Id != number)) { Choose(null, null); return; }
            TrainView[] inside = [.. trains.Where(t => t.Depot == number)];
            Rebuild($"depot {number} {string.Join(';', inside.Select(Row))}", () => BuildDepot(number, inside));
            status.Text = inside.Length == 0 ? "Empty. Create a train here." : $"{inside.Length} {(inside.Length == 1 ? "train" : "trains")} inside";
        }
    }

    private void Rebuild(string wanted, Action build)
    {
        if (built == wanted) return;
        built = wanted;
        foreach (var child in body.GetChildren()) { body.RemoveChild(child); child.QueueFree(); }
        goals = null;
        build();
        Show();
        ResetSize();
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

    private void BuildTrain(TrainView t, bool parked, int[] others)
    {
        string id = $"{t.Id}";
        Header($"Train {id}");
        if (parked)
        {
            var engine = Line("Locomotive");
            Button(engine, t.Locomotive ? "Remove" : "Add", "A train has one locomotive", () => Order(["train", t.Locomotive ? "detach" : "attach", id, "locomotive"]));
            var cars = Line($"Wagons   {t.Wagons}");
            Button(cars, "-1", "Take off one wagon", () => Order(["train", "detach", id, "wagon"])).Disabled = t.Wagons == 0;
            Button(cars, "+1", "Add one wagon", () => Order(["train", "attach", id, "wagon"]));
            Button(cars, "+5", "Add five wagons", () => Order(["train", "attach", id, "wagon", "5"]));
            if (others.Length == 0) body.AddChild(new Label { Text = "Build another depot to send the train to." });
            else
            {
                var trip = Line("Send to");
                goals = new() { FocusMode = FocusModeEnum.None, CustomMinimumSize = new(100, 34), TooltipText = "Depots are numbered on the map" };
                goals.AddThemeStyleboxOverride("normal", GameBar.Panel("26405a", 10, 5, 6));
                goals.AddThemeStyleboxOverride("hover", GameBar.Panel("35587a", 10, 5, 6));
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
        else if (t.Mode == TrainMode.Running) Button(body, "Stop", "Brake to a stop. The train keeps its blocks", () => Order(["train", "stop", id]));
        else if (t.Mode != TrainMode.Crashed) Button(body, "Start", "Continue to the destination", () => Order(["train", "start", id]));
        // Asked twice, because a removed train cannot be brought back.
        Button(body, sure ? "Remove for good?" : "Remove train", "Take the train off the map wherever it is", () =>
        {
            if (sure) Order(["train", "remove", id]); else sure = true;
        });
        if (t.Depot is { } depot) Button(body, $"Back to depot {depot}", "Show all trains in this depot", () => Choose(null, depot));
    }

    private static string Row(TrainView t) =>
        $"Train {t.Id}   {(t.Locomotive ? "locomotive" : "no locomotive")}, {t.Wagons} {(t.Wagons == 1 ? "wagon" : "wagons")}";

    private static string Describe(TrainView t, IReadOnlyList<TrainView> trains)
    {
        string wait = "";
        if (t.WaitingBlock is { } block)
        {
            string holders = string.Join(", ", trains.Where(o => o.Id != t.Id && o.Blocks.Contains(block)).Select(o => o.Id));
            wait = $"Waiting {t.WaitTicks / GameTime.TicksPerSecond} s for block {block + 1}\n" +
                (holders == "" ? "This train occupies it itself" : $"Train {holders} occupies it");
        }
        string trip = t.Destination is { } to ? $"To depot {to}\n" : "";
        string blocks = t.Blocks.IsEmpty ? "" : $"\nThis train occupies block {string.Join(", ", t.Blocks.Select(b => b + 1))}";
        string parts = t.Depot != null && t.Mode != TrainMode.Running ? "" : $"{t.Wagons} {(t.Wagons == 1 ? "wagon" : "wagons")}, {t.LengthMm / 1000.0:F0} m\n";
        return parts + trip + t switch
        {
            { Mode: TrainMode.Crashed } => "Crashed. Remove it to clear the track.",
            { Mode: TrainMode.Lost } => "No way to the destination.\nPress Start once there is one.",
            { WaitingBlock: not null } => wait,
            { Mode: TrainMode.Running, Depot: not null } => "Leaving",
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
