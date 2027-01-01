using Godot;
using System;
using System.Globalization;
using Transport.World;

// What the player of the detail lab chose.
internal sealed record DetailChoice(float Pixels = 4, int Finest = DetailLand.Levels - 1, double High = 1, double Strength = 1, double Depth = 1,
    double SnowLine = 0.4, double SnowSteep = 50, double SnowSoft = 40,
    bool Lined = false, bool Tinted = false, bool Slides = true, bool Frozen = false,
    DetailTricks Tricks = DetailTricks.All, bool Zoomed = true, bool Graded = true)
{
    // Up to the first view height triangles are as small as chosen, and from the second one on they are so many times larger.
    private const float Wide = 3000, Close = 30, Larger = 3;

    // How many pixels wide a triangle may look when the picture shows so many metres from top to bottom.
    public float Size(float view) =>
        Zoomed ? Pixels * Mathf.Lerp(1, Larger, Math.Clamp(MathF.Log(Wide / view) / MathF.Log(Wide / Close), 0, 1)) : Pixels;

    public bool Whole => Tricks.Has(DetailTricks.All);
}

// The sliders, switches and numbers of the detail lab.
internal sealed partial class DetailPanel : PanelContainer
{
    private readonly Label numbers = new();
    private readonly VBoxContainer all = new() { CustomMinimumSize = new(330, 0) };
    private GridContainer switches = new();
    public DetailChoice Choice { get; private set; }
    public event Action? SeedRequested;
    // Tells whether other land is shown, which none of the shapes changes.
    private event Action<bool>? Replaced;
    private event Action<CheckBox>? Instead;

    public DetailPanel(DetailChoice choice) => Choice = choice;

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", Ui.Box(Ui.Panel, 12, 10));
        Ui.Pin(this, LayoutPreset.TopRight);
        AddChild(all);
        all.AddChild(Ui.Label(Ui.Kind, "Detail lab"));
        all.AddChild(Ui.Button("Another seed", "Look at other land", 0, () => SeedRequested?.Invoke()));
        Slider("Triangle size",
            "How many pixels wide a triangle may look before it is divided, in far views. Smaller is finer and slower", 4, 24, 1, Choice.Pixels,
            v => $"{v:0} px", v => Choice = Choice with { Pixels = (float)v });
        Slider("Finest", "The smallest distance between vertices. The land of the game has 8 m. "
            + "Far views never get this fine, because the size of triangles stops them earlier", 0, DetailLand.Levels - 1, 1, Choice.Finest,
            v => Metres(DetailLand.Spacing((int)v)), v => Choice = Choice with { Finest = (int)v });
        Slider("Strength", "How high the land is. At 100%, 1 in the noise lab is 1,000 m. More makes all slopes steeper", 0.1, 3, 0.1, Choice.High,
            v => $"{v * 100:0}%", v => Choice = Choice with { High = v }, true);
        Slider("Fine noise", "How strong the layers are that the land of the game does not have", 0, 3, 0.1, Choice.Strength,
            v => $"{v * 100:0}%", v => Choice = Choice with { Strength = v }, true);
        Slider("Gully depth", "How deep the gullies are cut into the slopes. Deeper ones would turn slopes into walls", 0, 1.5, 0.1, Choice.Depth,
            v => $"{v * 100:0}%", v => Choice = Choice with { Depth = v }, true);
        Tricks("Close-up", DetailTrick.Close);
        Tricks("Shape of the land", DetailTrick.Shape);
        Tricks("Other land", DetailTrick.Other);
        Replaced?.Invoke(Choice.Tricks.Has(DetailTricks.Drawn));
        Tricks("Snow", DetailTrick.Weather);
        Slider("Snow line", "Where snow begins, as a share of the way from the lowest to the highest place of the ridges", 0, 1, 0.05, Choice.SnowLine,
            v => $"{v * 100:0}%", v => Choice = Choice with { SnowLine = v });
        Slider("Steepest snow", "Steeper land has no snow", 20, 80, 1, Choice.SnowSteep,
            v => $"{v:0}°", v => Choice = Choice with { SnowSteep = v });
        Slider("Soft edge", "How many degrees flatter than the steepest snow land must be to be all white", 5, 60, 5, Choice.SnowSoft,
            v => $"{v:0}°", v => Choice = Choice with { SnowSoft = v });
        Tricks("Light", DetailTrick.Light);
        Begin("Where detail goes");
        Switch("Larger up close", "Triangles may look up to 3 times wider the closer you zoom in, where textures carry the detail", Choice.Zoomed,
            on => Choice = Choice with { Zoomed = on });
        Switch("Coarser distance", "Land behind the place you look at gets fewer triangles", Choice.Graded, on => Choice = Choice with { Graded = on });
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
            Triangles up to {Number(Choice.Size(view), "0.0")} px wide
            Between vertices {Metres(DetailLand.Spacing(count.Coarsest))} to {Metres(DetailLand.Spacing(count.Finest))}
            {Number(count.Triangles, "#,0")} triangles in {count.Tiles} tiles
            {count.Waiting} tiles waiting
            Last change ready after {Number(ready, "0.0")} s
            One tile takes a worker {Number(count.Made, "0.00")} ms{(count.Card > 0 ? $"\nand the graphics card {Number(count.Card, "0.00")} ms" : "")}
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
        {
            var box = Switch(name, hint, Choice.Tricks.Has(trick),
                on => Choice = Choice with { Tricks = on ? Choice.Tricks | trick : Choice.Tricks & ~trick });
            if (trick == DetailTricks.Drawn) box.Toggled += on => Replaced?.Invoke(on);
            else if (DetailTricks.Instead.Has(trick))
            {
                Replaced += on => box.Disabled = !on;
                // Only one land can be shown instead.
                box.Toggled += on => { if (on) Instead?.Invoke(box); };
                Instead += other => { if (other != box) box.ButtonPressed = false; };
            }
            else if (tricks == DetailTrick.Shape) Replaced += on => box.Disabled = on;
        }
    }

    private CheckBox Switch(string name, string hint, bool start, Action<bool> use)
    {
        var box = new CheckBox { Text = name, TooltipText = hint, ButtonPressed = start, FocusMode = FocusModeEnum.None };
        box.Toggled += on => use(on);
        switches.AddChild(box);
        return box;
    }
}
