using Godot;
using System;
using System.IO;
using System.Linq;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;

// The bar at the top: energy, the goods in all storages, the city, time and the menu of the game. Holds no game state.
internal partial class TopBar : SlideBar
{
    public const int Tall = 32;
    public static readonly int[] Speeds = [1, 2, 5, 10];
    public event Action? PauseToggled, OpenRequested, SaveRequested, NewRequested, ReportRequested, TestGoodsWanted, CityWanted, PlanToggled, LineworkWanted;
    // Exported games do not have this file.
    public static string Linework => Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..", "tools", "linework", "index.html"));
    public event Action<int>? SpeedChosen;
    public event Action<string>? Asked;
    private readonly PopupWindow options;
    // Where the goods of one kind lie. It stands in the corner below the bar.
    private readonly StockList stock = new() { TopLevel = true };
    private readonly VBoxContainer places = new() { CustomMinimumSize = new(170, 0), SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly IconButton kind;
    private Resource shown;
    private string built = "";
    private CityPlate plate = null!;
    private readonly Label day = new(), hour = new() { CustomMinimumSize = new(46, 0) };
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

        foreach (var label in new[] { day, hour }) { label.MouseFilter = MouseFilterEnum.Pass; label.AddThemeFontSizeOverride("font_size", 15); Row.AddChild(label); }

        Add(new IconButton(Picture.Pause, "", () => PauseToggled?.Invoke(), Shape.Row, 24));
        Add(new IconButton(Picture.Faster, "How fast time runs", () => Slide(pace, this[Picture.Faster]), Shape.Row, 24, "10x"));
        for (int i = 0; i < speeds.Length; i++)
        {
            int speed = Speeds[i];
            string name = speed == 1 ? "Normal speed" : $"{speed} times faster";
            speeds[i] = Explain(pace.Add(speed == 1 ? Picture.Play : Picture.Faster, name, $"{i + 1}", $"{name} ({i + 1})", () => SpeedChosen?.Invoke(speed)), pace);
        }

        Row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        // TODO: remove before the final game, see Testing.cs.
        Add(new IconButton(Picture.Test, $"Only for testing: adds {Railway.TestGoods} t of everything to your first storage", () => TestGoodsWanted?.Invoke(), Shape.Row, 24, "TEST"));
        Add(new IconButton(Picture.Plan, "", () => PlanToggled?.Invoke(), Shape.Row, 24));
        Add(new IconButton(Picture.Menu, "Saved games, options and reports", () => Slide(menu, this[Picture.Menu]), Shape.Row, 24));
        Add(menu, Picture.New, "New game", "", "New game on another map", AskForNew, true);
        Add(menu, Picture.Open, "Open", "Ctrl+O", "Open a saved game (Ctrl+O)", () => OpenRequested?.Invoke());
        Add(menu, Picture.Save, "Save", "Ctrl+S", "Save this game (Ctrl+S)", () => SaveRequested?.Invoke());
        Add(menu, Picture.Report, "Report a problem", "", "Writes a file with this game that you can send", () => ReportRequested?.Invoke());
        Add(menu, Picture.Options, "Options", "", "How the picture looks", options.Toggle);
        // A development tool that only a copy of the repository has.
        if (File.Exists(Linework)) Add(menu, Picture.Linework, "Linework tool", "", "Draw lines and frames for the interface, in your browser", () => LineworkWanted?.Invoke());

        var city = new CityButton(() => CityWanted?.Invoke());
        Know(city);
        plate = new(city);
        plate.Put(Know(new IconButton(Picture.Energy, "", () => Show(Resource.Coal), Shape.Row, 24, " ")), "Energy");
        foreach (var r in Industry.Resources)
            plate.Put(Know(new IconButton(Pictures.Of(r), $"All {r.Name()} in your storages\nClick to see where it lies", () => Show(r), Shape.Row, 24, " ")), $"{r}");
        AddChild(plate);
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

    public void Display(Railway railway, long tick, bool paused, int speed, bool plan)
    {
        bool full = plate.Visible = this[Picture.Test].Visible = railway.Rules.Industry;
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
        this[Picture.Plan].Lit = plan;
        this[Picture.Plan].Hint = plan ? "Back to the usual view (V)" : "Plan view from straight above (V)\nTrack, trains, signals and places as a simple drawing";
        this[Picture.New].Lit = askedUntil > Time.GetTicksMsec();
        this[Picture.Menu].Lit = menu.Visible || options.Visible;
        ShowHint();
    }

    private void ShowGoods(Railway railway)
    {
        var yards = railway.Storages.Select(y => (Yard: y, Goods: railway.GoodsAt(y))).ToArray();
        int All(Resource r) => yards.Sum(y => y.Goods[(int)r]);
        foreach (var r in Industry.Resources)
        {
            this[Pictures.Of(r)].Words = $"{All(r):N0} t";
            this[Pictures.Of(r)].Lit = stock.Visible && shown == r;
        }
        decimal use = railway.TrainsUse + railway.TrackUse;
        var energy = this[Picture.Energy];
        energy.Words = $"{decimal.Floor(railway.Energy):N0}  \u2212{use:0.#}/day";
        energy.Lit = railway.Crawling;
        energy.Hint = $"Your energy: the coal in your storages, and half as much for lumber.\nTrains use {railway.TrainsUse:0.0} a day and track {railway.TrackUse:0.0}. Yesterday trains brought {railway.BroughtLastDay:0}." +
            (railway.Crawling ? "\nNone is left, so trains crawl until coal arrives" : "");
        if (railway.Industry.City is { } city)
        {
            double change = City.ChangePerDay(city);
            var stage = City.Stages[city.Stage];
            plate.Show(stage.Title, City.Level(city), (float)City.Progress(city));
            bool last = city.Stage + 1 == City.Stages.Length;
            string next = last ? $"It cannot grow beyond {City.MostPeople:N0} people yet" : $"At {City.NextPeople(city):N0} people it passes checkpoint {city.Stage + 1} of {City.Checkpoints} and gives you a card, if it gets enough of everything";
            this[Picture.People].Hint = $"{stage.Title} with {city.People / 1000:N0} people, {(change < 0 ? "\u2212" : "+")}{Math.Abs(change):0.0}% a day\n{next}\nClick to see what the city needs";
        }
        if (!stock.Visible) return;
        (string Name, string Amount)[] parts = [.. yards.Where(y => y.Goods[(int)shown] > 0).Select(y => ($"Storage {y.Yard.Id}", $"{y.Goods[(int)shown]:N0} t"))];
        // Built again only after something has changed.
        string wanted = $"{shown} {string.Join(';', parts)}";
        if (built == wanted) return;
        built = wanted;
        foreach (var child in places.GetChildren()) { places.RemoveChild(child); child.QueueFree(); }
        kind.Shown = Pictures.Of(shown);
        places.AddChild(Ui.Label($"{shown.Title()} {All(shown):N0} t", 24));
        places.AddChild(Ui.Label(Railway.EnergyPercent(shown) is > 0 and var share ? $"1 t is {share / 100m:0.#} energy" : "In your storages", 0, Ui.Quiet));
        places.AddChild(Ui.Rule(false));
        if (parts.Length == 0) places.AddChild(Ui.Label("None in your storages", 0, Ui.Quiet));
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

    private static string Clock(long seconds) => $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}";
    private static void Write(Label label, string text) { if (label.Text != text) label.Text = text; }
}

// Hangs on a button of the bar and always stands in the corner below it.
internal partial class StockList() : PopupWindow(closable: false, dark: true)
{
    protected override Vector2 PlaceAt(Rect2 button, Vector2 screen, bool upwards) => new(screen.X - Size.X - 26, TopBar.Tall + 24);
}
