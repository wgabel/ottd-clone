using Godot;
using System;
using System.Linq;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;

// The bar at the top: the goods at the homestead, the goal, time and the menu of the game. Holds no game state.
internal partial class TopBar : SlideBar
{
    public const int Tall = 30;
    public static readonly int[] Speeds = [1, 2, 5, 10];
    public event Action? PauseToggled, OpenRequested, SaveRequested, NewRequested, ReportRequested, TestGoodsWanted;
    public event Action<int>? SpeedChosen;
    public event Action<string>? Asked;
    private readonly PopupWindow options;
    // Where the goods of one kind lie. It stands in the corner below the bar.
    private readonly StockList stock = new() { TopLevel = true };
    private readonly VBoxContainer places = new() { CustomMinimumSize = new(170, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly IconButton kind;
    private Resource shown;
    private string built = "";
    private readonly HBoxContainer goods = new(), goal = new();
    // The line in front of each kind of goods.
    private readonly System.Collections.Generic.Dictionary<Resource, Control> lines = [];
    private readonly Label people = new(), day = new(), hour = new() { CustomMinimumSize = new(46, 0) };
    private readonly IconButton[] speeds = new IconButton[Speeds.Length];
    private SlideMenu pace = null!, menu = null!;
    private ulong askedUntil;
    private long told = -1;

    // The options of the picture hang on the button of the menu.
    public TopBar(PopupWindow options) : base(false)
    {
        this.options = options;
        kind = new(Picture.Coal, "Close", () => stock.Close(), Shape.Round, 44) { SizeFlagsVertical = SizeFlags.ShrinkBegin };
    }

    protected override Color Ground => Ui.Bar;

    public override void _Ready()
    {
        base._Ready();
        var bar = Ui.Box(new(Ui.Bar, 0.9f), Ui.Margin, 3, edge: new(Ui.Text, 0.6f), width: 0);
        bar.BorderWidthBottom = 1;
        AddThemeStyleboxOverride("panel", bar);
        CustomMinimumSize = new(0, Tall);
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        Row.AddThemeConstantOverride("separation", 8);
        (pace, menu) = (Menu(), Menu());
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        row.AddChild(kind);
        row.AddChild(places);
        stock.Body.AddChild(row);
        AddChild(stock);

        goods.AddThemeConstantOverride("separation", 6);
        foreach (var r in Industry.Resources)
        {
            var line = Ui.Label("/", 14, new(Ui.Text, 0.35f));
            lines[r] = line;
            line.Visible = r != Industry.Resources[0];
            goods.AddChild(line);
            Add(new IconButton(Pictures.Of(r), $"The {r.Name()} at your homestead, which you can build with\nClick to see what lies in your freight yards", () => Show(r), Shape.Row, 24, " ") { Disc = true }, into: goods);
        }
        // TODO: remove before the final game, see Testing.cs.
        Add(new IconButton(Picture.Test, $"Only for testing: adds {Railway.TestGoods} t of everything to your homestead", () => TestGoodsWanted?.Invoke(), Shape.Row, 24, "TEST"), into: goods);
        Row.AddChild(goods);
        Row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        goal.AddThemeConstantOverride("separation", 6);
        goal.AddChild(new PictureView(Picture.People, "People cards that you have settled, and the goal", 16, Ui.Bar));
        goal.AddChild(people);
        people.AddThemeFontSizeOverride("font_size", 15);
        Row.AddChild(goal);
        Row.AddChild(new Control { CustomMinimumSize = new(8, 0) });
        foreach (var label in new[] { day, hour }) { label.MouseFilter = MouseFilterEnum.Pass; label.AddThemeFontSizeOverride("font_size", 15); Row.AddChild(label); }

        Add(new IconButton(Picture.Pause, "", () => PauseToggled?.Invoke(), Shape.Row, 24));
        Add(new IconButton(Picture.Faster, "How fast time runs", () => Slide(pace, this[Picture.Faster]), Shape.Row, 24, "10x"));
        for (int i = 0; i < speeds.Length; i++)
        {
            int speed = Speeds[i];
            string name = speed == 1 ? "Normal speed" : $"{speed} times faster";
            speeds[i] = Explain(pace.Add(speed == 1 ? Picture.Play : Picture.Faster, name, $"{i + 1}", $"{name} ({i + 1})", () => SpeedChosen?.Invoke(speed)), pace);
        }

        Add(new IconButton(Picture.Menu, "Saved games, options and reports", () => Slide(menu, this[Picture.Menu]), Shape.Row, 24));
        Add(menu, Picture.New, "New game", "", "New game on another map", AskForNew, true);
        Add(menu, Picture.Open, "Open", "Ctrl+O", "Open a saved game (Ctrl+O)", () => OpenRequested?.Invoke());
        Add(menu, Picture.Save, "Save", "Ctrl+S", "Save this game (Ctrl+S)", () => SaveRequested?.Invoke());
        Add(menu, Picture.Report, "Report a problem", "", "Writes a file with this game that you can send", () => ReportRequested?.Invoke());
        Add(menu, Picture.Options, "Options", "", "How the picture looks", options.Toggle);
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
        Write(day, $"DAY {tick / Industry.TicksPerDay + 1}");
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
        var stored = industry.Stored;
        // Yards on the ground of the homestead hold nothing of their own.
        var yards = railway.Yards.Select(s => (Yard: s, Place: railway.ActorAt(s), Goods: railway.GoodsAt(s))).Where(s => s.Place?.Kind != ActorKind.Homestead).ToArray();
        // Strange goods take no room until there are some. Then all goods lose their names, so that time and the menu stay in the window.
        bool Has(Resource r) => r <= Resource.Scrap || stored[(int)r] > 0 || yards.Any(y => y.Goods[(int)r] > 0);
        bool strange = Industry.Resources.Any(r => r > Resource.Scrap && Has(r));
        foreach (var r in Industry.Resources)
        {
            this[Pictures.Of(r)].Visible = Has(r);
            lines[r].Visible = !strange && r != Industry.Resources[0] && Has(r);
            this[Pictures.Of(r)].Words = strange ? $"{stored[(int)r]} t" : $"{r.Title().ToUpperInvariant()} {stored[(int)r]} t";
            this[Pictures.Of(r)].Lit = stock.Visible && shown == r;
        }
        string done = industry.FinishedAt is { } at ? $"   Finished in {Clock(at / GameTime.TicksPerSecond)}" : "";
        Write(people, $"{industry.PeopleSettled} / {railway.Rules.PeopleGoal}{done}");
        if (!stock.Visible) return;
        (string Name, string Amount)[] parts =
        [
            .. yards.Where(s => s.Goods[(int)shown] > 0).Select(s => ($"Yard {s.Yard.Id}   {s.Place?.Kind.Title() ?? "Storage"}", $"{s.Goods[(int)shown]} t")),
            .. shown == Resource.Steel ? Spare(industry) : []
        ];
        // Built again only after something has changed.
        string wanted = $"{shown} {stored[(int)shown]} {string.Join(';', parts)}";
        if (built == wanted) return;
        built = wanted;
        foreach (var child in places.GetChildren()) { places.RemoveChild(child); child.QueueFree(); }
        kind.Shown = Pictures.Of(shown);
        places.AddChild(Ui.Label($"{shown.Title()} {stored[(int)shown]} t", 24));
        places.AddChild(Ui.Label("At your homestead", 0, Ui.Quiet));
        places.AddChild(Ui.Rule(false));
        if (parts.Length == 0) places.AddChild(Ui.Label("None in your freight yards", 0, Ui.Quiet));
        foreach (var (name, amount) in parts)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 24);
            var first = Ui.Label(name.ToUpperInvariant(), 15);
            first.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(first);
            row.AddChild(Ui.Label(amount, 15));
            places.AddChild(row);
        }
    }

    // Spare parts are used before steel, so they stand in the same list.
    private static (string, string)[] Spare(Industry industry) =>
        [.. new[] { ("Spare track", industry.SpareTrackMm / 1000, " m"), ("Spare locomotives", industry.SpareLocomotives, ""), ("Spare skyiron engines", industry.SpareEngines[(int)EngineKind.Skyiron], ""), ("Spare ichor engines", industry.SpareEngines[(int)EngineKind.Ichor], "") }
            .Concat(Industry.WagonKinds.Select(k => ($"Spare {k.ToString().ToLowerInvariant()} wagons", (long)industry.SpareWagons[(int)k], "")))
            .Where(p => p.Item2 > 0).Select(p => (p.Item1, $"{p.Item2:N0}{p.Item3}"))];

    private static string Clock(long seconds) => $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}";
    private static void Write(Label label, string text) { if (label.Text != text) label.Text = text; }
}

// Hangs on a button of the bar and always stands in the corner below it.
internal partial class StockList() : PopupWindow(closable: false, dark: true)
{
    protected override Vector2 PlaceAt(Rect2 button, Vector2 screen, bool upwards) => new(screen.X - Size.X - 26, TopBar.Tall + 24);
}
