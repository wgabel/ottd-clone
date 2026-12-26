using Godot;
using System;
using System.Linq;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;

// The bar at the top: all goods of the player, the goal, time and the menu of the game. Holds no game state.
internal partial class TopBar : SlideBar
{
    public const int Tall = 44;
    public static readonly int[] Speeds = [1, 2, 5, 10];
    public event Action? PauseToggled, OpenRequested, SaveRequested, NewRequested, ReportRequested;
    public event Action<int>? SpeedChosen;
    public event Action<string>? Asked;
    private readonly PopupWindow options;
    // Where the goods of one kind lie.
    private readonly PopupWindow stock = new() { TopLevel = true };
    private readonly VBoxContainer places = new();
    private Resource shown;
    private string built = "";
    private readonly HBoxContainer goods = new(), goal = new();
    private readonly Label people = new(), day = new(), hour = new() { CustomMinimumSize = new(46, 0) };
    private readonly IconButton[] speeds = new IconButton[Speeds.Length];
    private SlideMenu pace = null!, menu = null!;
    private ulong askedUntil;
    private long told = -1;

    // The options of the picture hang on the button of the menu.
    public TopBar(PopupWindow options) : base(false) => this.options = options;

    public override void _Ready()
    {
        base._Ready();
        AddThemeStyleboxOverride("panel", Ui.Box(Ui.Panel, Ui.Margin, 5, 0));
        CustomMinimumSize = new(0, Tall);
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        Row.AddThemeConstantOverride("separation", 8);
        (pace, menu) = (Menu(), Menu());
        stock.Body.AddChild(places);
        AddChild(stock);

        goods.AddThemeConstantOverride("separation", 2);
        foreach (var r in Industry.Resources)
        {
            Add(new IconButton(Pictures.Of(r), $"All your {r.Name()}\nClick to see where it lies", () => Show(r), Shape.Row, 34, " "), into: goods);
        }
        Row.AddChild(goods);
        Row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        goal.AddThemeConstantOverride("separation", 6);
        goal.AddChild(new PictureView(Picture.People, "People cards that you have settled, and the goal", 22));
        goal.AddChild(people);
        Row.AddChild(goal);
        Row.AddChild(new Control { CustomMinimumSize = new(8, 0) });
        foreach (var label in new[] { day, hour }) { label.MouseFilter = MouseFilterEnum.Pass; Row.AddChild(label); }

        Add(new IconButton(Picture.Pause, "", () => PauseToggled?.Invoke()));
        Add(new IconButton(Picture.Faster, "How fast time runs", () => Slide(pace, this[Picture.Faster]), Shape.Row, 34, "10x"));
        for (int i = 0; i < speeds.Length; i++)
        {
            int speed = Speeds[i];
            string name = speed == 1 ? "Normal speed" : $"{speed} times faster";
            speeds[i] = Explain(pace.Add(speed == 1 ? Picture.Play : Picture.Faster, name, $"{i + 1}", $"{name} ({i + 1})", () => SpeedChosen?.Invoke(speed)), pace);
        }

        Add(new IconButton(Picture.Menu, "Saved games, options and reports", () => Slide(menu, this[Picture.Menu])));
        Add(menu, Picture.New, "New game", "", "New game on another map", AskForNew, true);
        Add(menu, Picture.Open, "Open", "Ctrl+O", "Open a saved game (Ctrl+O)", () => OpenRequested?.Invoke());
        Add(menu, Picture.Save, "Save", "Ctrl+S", "Save this game (Ctrl+S)", () => SaveRequested?.Invoke());
        Add(menu, Picture.Report, "Report a problem", "", "Writes a file with this game that you can send", () => ReportRequested?.Invoke());
        Add(menu, Picture.Options, "Options", "", "How the picture looks", () => Slide(options, this[Picture.Menu]));
    }

    // Asked twice, because the current game is lost.
    private void AskForNew()
    {
        if (askedUntil < Time.GetTicksMsec())
        {
            askedUntil = Time.GetTicksMsec() + 3000;
            Asked?.Invoke("Click again for a new game. What you have not saved is lost");
            return;
        }
        askedUntil = 0;
        menu.Close();
        NewRequested?.Invoke();
    }

    private void Show(Resource kind)
    {
        (shown, built) = (kind, "");
        Slide(stock, this[Pictures.Of(kind)]);
    }

    public void Display(Railway railway, long tick, bool paused, int speed)
    {
        bool full = goods.Visible = goal.Visible = railway.Rules.Industry;
        if (full) ShowGoods(railway); else stock.Close();
        // The clock only tells the ticks of the game in another way. It moves in steps of ten minutes, because a day is short.
        long steps = tick % Industry.TicksPerDay * 144 / Industry.TicksPerDay, seconds = tick / GameTime.TicksPerSecond;
        Write(day, $"Day {tick / Industry.TicksPerDay + 1}");
        Write(hour, $"{steps / 6:00}:{steps % 6}0");
        if (told != seconds)
        {
            told = seconds;
            day.TooltipText = hour.TooltipText = $"A day lasts one minute at normal speed. This game has run for {Clock(seconds)}";
        }
        // The picture always shows what a click will do.
        this[Picture.Pause].Shown = paused ? Picture.Play : Picture.Pause;
        this[Picture.Pause].Hint = paused ? "Let time run (Space)" : "Pause (Space)";
        this[Picture.Pause].Lit = paused;
        this[Picture.Faster].Words = $"{speed}x";
        this[Picture.Faster].Lit = pace.Visible;
        // No speed is marked while time stands still.
        for (int i = 0; i < speeds.Length; i++) speeds[i].Lit = !paused && Speeds[i] == speed;
        this[Picture.New].Lit = askedUntil > Time.GetTicksMsec();
        this[Picture.Menu].Lit = menu.Visible || options.Visible;
        ShowHint();
    }

    private void ShowGoods(Railway railway)
    {
        var industry = railway.Industry;
        var stores = railway.Stations.Select(s => (Station: s, Goods: railway.GoodsAt(s))).ToArray();
        foreach (var r in Industry.Resources)
        {
            this[Pictures.Of(r)].Words = $"{r} {stores.Sum(s => s.Goods[(int)r])} t";
            this[Pictures.Of(r)].Lit = stock.Visible && shown == r;
        }
        string done = industry.FinishedAt is { } at ? $"   Finished in {Clock(at / GameTime.TicksPerSecond)}" : "";
        Write(people, $"{industry.PeopleSettled} / {railway.Rules.PeopleGoal}{done}");
        if (!stock.Visible) return;
        (string Name, string Amount)[] lines =
        [
            .. stores.Where(s => s.Goods[(int)shown] > 0).Select(s => ($"S{s.Station.Id}   {railway.ActorAt(s.Station)?.Kind.Title() ?? "Stockpile"}", $"{s.Goods[(int)shown]} t")),
            .. shown == Resource.Steel ? Spare(industry) : []
        ];
        // Built again only after something has changed.
        string wanted = $"{shown} {string.Join(';', lines)}";
        if (built == wanted) return;
        built = wanted;
        stock.Title = $"{shown} {stores.Sum(s => s.Goods[(int)shown])} t";
        foreach (var child in places.GetChildren()) { places.RemoveChild(child); child.QueueFree(); }
        if (lines.Length == 0) places.AddChild(Ui.Label("None at your stations", 0, Ui.Quiet));
        foreach (var (name, amount) in lines)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 24);
            var first = Ui.Label(name);
            first.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(first);
            row.AddChild(Ui.Label(amount));
            places.AddChild(row);
        }
    }

    // Spare parts are used before steel, so they stand in the same list.
    private static (string, string)[] Spare(Industry industry) =>
        [.. new[] { ("Spare track", industry.SpareTrackMm / 1000, " m"), ("Spare locomotives", industry.SpareLocomotives, "") }
            .Concat(Industry.WagonKinds.Select(k => ($"Spare {k.ToString().ToLowerInvariant()} wagons", (long)industry.SpareWagons[(int)k], "")))
            .Where(p => p.Item2 > 0).Select(p => (p.Item1, $"{p.Item2:N0}{p.Item3}"))];

    private static string Clock(long seconds) => $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}";
    private static void Write(Label label, string text) { if (label.Text != text) label.Text = text; }
}
