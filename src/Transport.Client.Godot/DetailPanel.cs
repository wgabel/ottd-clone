using Godot;
using System;
using System.Globalization;
using Transport.World;

// What the player of the detail lab chose.
internal sealed record DetailChoice(float Pixels = 8, int Finest = DetailLand.Levels - 1, double Strength = 1,
    bool Lined = false, bool Tinted = false, bool Slides = true, bool Frozen = false,
    DetailTricks Tricks = DetailTricks.All)
{
    public bool Whole => Tricks == DetailTricks.All;
}

// The sliders, switches and numbers of the detail lab.
internal sealed partial class DetailPanel : PanelContainer
{
    private readonly Label numbers = new();
    private readonly VBoxContainer all = new() { CustomMinimumSize = new(330, 0) };
    private GridContainer switches = new();
    public DetailChoice Choice { get; private set; }
    public event Action? SeedRequested;

    public DetailPanel(DetailChoice choice) => Choice = choice;

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", Ui.Box(Ui.Panel, 12, 10));
        Ui.Pin(this, LayoutPreset.TopRight);
        AddChild(all);
        all.AddChild(Ui.Label(Ui.Kind, "Detail lab"));
        all.AddChild(Ui.Button("Another seed", "Look at other land", 0, () => SeedRequested?.Invoke()));
        Slider("Triangle size", "How many pixels wide a triangle may look before it is divided. Smaller is finer and slower", 4, 24, 1, Choice.Pixels,
            v => $"{v:0} px", v => Choice = Choice with { Pixels = (float)v });
        Slider("Finest", "The smallest distance between vertices. The land of the game has 8 m", 0, DetailLand.Levels - 1, 1, Choice.Finest,
            v => Metres(DetailLand.Spacing((int)v)), v => Choice = Choice with { Finest = (int)v });
        Slider("Fine noise", "How strong the layers are that the land of the game does not have", 0, 3, 0.1, Choice.Strength,
            v => $"{v * 100:0}%", v => Choice = Choice with { Strength = v }, true);
        Tricks("Close-up", DetailTrick.Close);
        Tricks("Shape of the land", DetailTrick.Shape);
        Begin("Look inside");
        Switch("Triangles", "Draw the edges of all triangles", Choice.Lined, on => Choice = Choice with { Lined = on });
        Switch("Color by level", "Give every level of detail its own color", Choice.Tinted, on => Choice = Choice with { Tinted = on });
        Switch("Slide", "New vertices begin on the old surface and slide into place. Without it they jump",
            Choice.Slides, on => Choice = Choice with { Slides = on });
        Switch("Freeze detail", "Keep the present tiles while the camera moves", Choice.Frozen, on => Choice = Choice with { Frozen = on });
        all.AddChild(Ui.Rule(false));
        all.AddChild(numbers);
    }

    public void Show(DetailCount count, float view, double ready)
    {
        static string Number(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
        numbers.Text = $"""
            View {Number(view, "0")} m high
            Between vertices {Metres(DetailLand.Spacing(count.Coarsest))} to {Metres(DetailLand.Spacing(count.Finest))}
            {Number(count.Triangles, "#,0")} triangles in {count.Tiles} tiles
            {count.Waiting} tiles waiting
            Last change ready after {Number(ready, "0.0")} s
            One tile takes a worker {Number(count.Made, "0.00")} ms
            Up to {Number(count.Stray, "0.00")} m from the 8 m land
            """.ReplaceLineEndings("\n");
    }

    private static string Metres(double metres) => metres.ToString("0.##", CultureInfo.InvariantCulture) + " m";

    // Late sliders change something only when they are released, because all tiles are made again.
    private void Slider(string name, string hint, double from, double to, double by, double start,
        Func<double, string> text, Action<double> use, bool late = false)
    {
        var (row, slider, number) = Ui.Slider(name, hint, from, to, by);
        bool dragging = false;
        slider.Value = start;
        number.Text = text(start);
        slider.DragStarted += () => dragging = true;
        slider.DragEnded += _ => { dragging = false; use(slider.Value); };
        slider.ValueChanged += value =>
        {
            number.Text = text(value);
            if (!late || !dragging) use(value);
        };
        all.AddChild(row);
    }

    // Switches stand in two columns below a heading.
    private void Begin(string heading)
    {
        all.AddChild(Ui.Label(heading, Ui.SmallSize));
        all.AddChild(switches = new() { Columns = 2 });
    }

    private void Tricks(string heading, (DetailTricks Trick, string Name, string Hint)[] tricks)
    {
        Begin(heading);
        foreach (var (trick, name, hint) in tricks)
            Switch(name, hint, Choice.Tricks.Has(trick), on => Choice = Choice with { Tricks = on ? Choice.Tricks | trick : Choice.Tricks & ~trick });
    }

    private void Switch(string name, string hint, bool start, Action<bool> use)
    {
        var box = new CheckBox { Text = name, TooltipText = hint, ButtonPressed = start, FocusMode = FocusModeEnum.None };
        box.Toggled += on => use(on);
        switches.AddChild(box);
    }
}
