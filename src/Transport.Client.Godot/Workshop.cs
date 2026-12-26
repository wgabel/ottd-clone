using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Transport.Presentation;
using Transport.World;

// How rock is painted. The values here are those of the game. Ash multiplies the height where ash begins and Contrast is the
// difference between light and shade. Both are 1 in the game, like the ink.
public sealed record RockPaint
{
    public static readonly RockPaint Game = new();
    public bool Details { get; init; } = true;
    public double InkWidth { get; init; } = 1;
    public double InkStrength { get; init; } = 1;
    public double Ash { get; init; } = 1;
    public double Contrast { get; init; } = 1;
}

// Everything that decides how mountains look. The workshop reads and writes it as a file.
public sealed record MountainDesign(MassifRecipe Land, GullyRecipe Gullies, RockPaint Paint)
{
    // Where the workshop starts.
    public static readonly MountainDesign Usual = new(MassifRecipe.Usual, GullyRecipe.Game, RockPaint.Game);
    private static readonly JsonSerializerOptions format = new() { WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public string ToJson() => JsonSerializer.Serialize(this, format);

    public static MountainDesign FromJson(string text)
    {
        MountainDesign? design;
        try { design = JsonSerializer.Deserialize<MountainDesign>(text, format); }
        catch (JsonException e) { throw new InvalidDataException($"This is not a mountain design. {e.Message}"); }
        if (design is not { Land: not null, Gullies: not null, Paint: not null }) throw new InvalidDataException("This is not a mountain design.");
        // Numbers outside the sliders could take forever or divide by zero.
        foreach (var knob in Workshop.Steps.SelectMany(s => s.Knobs))
            if (!(knob.Get(design) >= knob.From && knob.Get(design) <= knob.To))
                throw new InvalidDataException($"{knob.Name} must be between {knob.From} and {knob.To}.");
        return design;
    }
}

// One number of a design with its slider.
internal sealed record Knob(string Name, string Hint, double From, double To, double By, Func<MountainDesign, double> Get, Func<MountainDesign, double, MountainDesign> Set);
// One step in the making of a mountain, with its switch.
internal sealed record DesignStep(string Name, string Hint, Func<MountainDesign, bool> Get, Func<MountainDesign, bool, MountainDesign> Set, Knob[] Knobs);

// Development tool for trying how mountains are made. It never touches the rules of a game: Main shows its land in place of
// that of an empty world. Holds the design and the controls for it.
internal partial class Workshop : PanelContainer
{
    private static Knob Ground(string name, string hint, double from, double to, double by, Func<MassifRecipe, double> get, Func<MassifRecipe, double, MassifRecipe> set) =>
        new(name, hint, from, to, by, d => get(d.Land), (d, v) => d with { Land = set(d.Land, v) });
    private static Knob Gully(string name, string hint, double from, double to, double by, Func<GullyRecipe, double> get, Func<GullyRecipe, double, GullyRecipe> set) =>
        new(name, hint, from, to, by, d => get(d.Gullies), (d, v) => d with { Gullies = set(d.Gullies, v) });
    private static Knob Paint(string name, string hint, double from, double to, double by, Func<RockPaint, double> get, Func<RockPaint, double, RockPaint> set) =>
        new(name, hint, from, to, by, d => get(d.Paint), (d, v) => d with { Paint = set(d.Paint, v) });
    private static DesignStep Step(string name, string hint, Func<MassifRecipe, bool> get, Func<MassifRecipe, bool, MassifRecipe> set, params Knob[] knobs) =>
        new(name, hint, d => get(d.Land), (d, v) => d with { Land = set(d.Land, v) }, knobs);

    // In the order in which the land is made. Limits keep every combination fast enough and free of broken shapes.
    public static readonly DesignStep[] Steps =
    [
        Step("Regions", "Where mountains are and where the plain is. Off puts them everywhere.", r => r.Regions, (r, v) => r with { Regions = v },
            Ground("Flat share", "Share of the world without mountains", 0, 0.9, 0.01, r => r.Plain, (r, v) => r with { Plain = v }),
            Ground("Region size", "Usual size of a region in metres", 1000, 8000, 100, r => r.RegionSize, (r, v) => r with { RegionSize = v })),
        Step("Main shape", "One map without details. Its high places are summits, its low places valleys. Off makes a region one single rise.", r => r.Shape, (r, v) => r with { Shape = v },
            Ground("Shape size", "Usual size of a mountain in metres. Small ones are steeper.", 300, 2500, 10, r => r.ShapeSize, (r, v) => r with { ShapeSize = v })),
        Step("Profile", "Turns the main shape into height, gently below and steeply above. Off makes height grow evenly.", r => r.Profile, (r, v) => r with { Profile = v },
            Ground("Height", "Of the highest summits, in metres. It also counts when this step is off.", 50, 600, 5, r => r.Height, (r, v) => r with { Height = v }),
            Ground("Steepness", "Higher keeps more of the land low and makes summits more pointed", 1, 5, 0.1, r => r.Steepness, (r, v) => r with { Steepness = v })),
        Step("Spurs", "Crests that run down the slope of the main shape, with smaller ones on their sides.", r => r.Spurs, (r, v) => r with { Spurs = v },
            Ground("Spacing", "Usual distance between large spurs in metres", 100, 800, 10, r => r.SpurSize, (r, v) => r with { SpurSize = v }),
            Ground("Spur depth", "Share of the height that is missing between the spurs, less high up", 0, 0.95, 0.01, r => r.SpurDepth, (r, v) => r with { SpurDepth = v }),
            Ground("Next level", "Size of smaller spurs compared with those they branch off. None is smaller than 32 m.", 0.25, 0.8, 0.01, r => r.SpurShrink, (r, v) => r with { SpurShrink = v }),
            Ground("Branching", "0 lets smaller spurs run beside larger ones. Higher turns them to the side.", 0, 3, 0.05, r => r.SpurBranching, (r, v) => r with { SpurBranching = v }),
            Ground("Variation", "Bends spurs and makes some valleys less deep", 0, 1, 0.01, r => r.SpurVariation, (r, v) => r with { SpurVariation = v })),
        Step("Ridges", "The old way, off at first. Crests along lines of noise, which can close into rings.", r => r.Ridges, (r, v) => r with { Ridges = v },
            Ground("Ridge depth", "Share of the height that is missing between the crests", 0, 0.95, 0.01, r => r.RidgeDepth, (r, v) => r with { RidgeDepth = v }),
            Ground("Ridge size", "Usual distance between crests in metres", 100, 1000, 10, r => r.RidgeSize, (r, v) => r with { RidgeSize = v }),
            Ground("Sharpness", "Higher makes the crests narrower", 1, 6, 0.1, r => r.RidgeSharpness, (r, v) => r with { RidgeSharpness = v })),
        Step("Hills", "Round hills at the foot of the mountains. Land above their height stays as it is.", r => r.Bumps, (r, v) => r with { Bumps = v },
            Ground("Hill height", "How high hills reach above the plain, in metres. Only lower land gets them.", 0, 200, 1, r => r.BumpHeight, (r, v) => r with { BumpHeight = v }),
            Ground("Hill size", "Usual size of a hill in metres", 60, 500, 5, r => r.BumpSize, (r, v) => r with { BumpSize = v })),
        Step("Crags", "The old way, off at first. Small sharp crests along lines of noise.", r => r.Crags, (r, v) => r with { Crags = v },
            Ground("Crag height", "Metres, at the highest summits", 0, 150, 1, r => r.CragHeight, (r, v) => r with { CragHeight = v }),
            Ground("Crag size", "Usual distance between crags in metres", 40, 300, 5, r => r.CragSize, (r, v) => r with { CragSize = v })),
        Step("Grooves", "The old way, off at first. Cut by noise, not along the slope.", r => r.Grooves, (r, v) => r with { Grooves = v },
            Ground("Groove depth", "Metres", 0, 80, 1, r => r.GrooveDepth, (r, v) => r with { GrooveDepth = v }),
            Ground("Groove size", "Distance between grooves in metres", 20, 150, 1, r => r.GrooveSize, (r, v) => r with { GrooveSize = v })),
        Step("Ledges", "Uneven steps in rock.", r => r.Ledges, (r, v) => r with { Ledges = v },
            Ground("Ledge height", "Metres between ledges. Raise it together with the size for large shapes.", 6, 150, 1, r => r.LedgeHeight, (r, v) => r with { LedgeHeight = v }),
            Ground("Ledge size", "Usual width of the shapes along the slope in metres. Large ones make long even ledges.", 20, 600, 5, r => r.LedgeSize, (r, v) => r with { LedgeSize = v }),
            Ground("Ledge strength", "0 for none, 1 for the flattest", 0, 1, 0.02, r => r.LedgeStrength, (r, v) => r with { LedgeStrength = v })),
        Step("Table land", "In some areas low mountains have a flat top and tall ones rise out of it.", r => r.Tables, (r, v) => r with { Tables = v },
            Ground("Table share", "Share of the land with mountains", 0, 1, 0.01, r => r.TableShare, (r, v) => r with { TableShare = v }),
            Ground("Table height", "Metres", 20, 200, 1, r => r.TableHeight, (r, v) => r with { TableHeight = v }),
            Ground("Table size", "Usual size of an area with flat tops in metres", 500, 5000, 100, r => r.TableSize, (r, v) => r with { TableSize = v })),
        new("Gullies", "Carved down the slope, only for the picture. Off shows smooth rock.", d => d.Gullies.Gullies, (d, v) => d with { Gullies = d.Gullies with { Gullies = v } },
        [
            Gully("Large distance", "Metres between large gullies", 20, 120, 1, g => g.LargeSize, (g, v) => g with { LargeSize = v }),
            Gully("Large depth", "Metres", 0, 30, 0.5, g => g.LargeDepth, (g, v) => g with { LargeDepth = v }),
            Gully("Medium distance", "Metres between medium gullies", 10, 60, 1, g => g.MediumSize, (g, v) => g with { MediumSize = v }),
            Gully("Medium depth", "Metres", 0, 15, 0.5, g => g.MediumDepth, (g, v) => g with { MediumDepth = v }),
            Gully("Small distance", "Metres between small gullies", 5, 30, 0.5, g => g.SmallSize, (g, v) => g with { SmallSize = v }),
            Gully("Small depth", "Metres", 0, 8, 0.2, g => g.SmallDepth, (g, v) => g with { SmallDepth = v }),
            Gully("Wander", "How far gullies bend to the sides, in metres", 0, 12, 0.5, g => g.Wander, (g, v) => g with { Wander = v })
        ]),
        new("Paint", "Ink in the gullies and ash on the summits, only for the picture.", d => d.Paint.Details, (d, v) => d with { Paint = d.Paint with { Details = v } },
        [
            Paint("Ink width", "1 is that of the game", 0, 3, 0.05, p => p.InkWidth, (p, v) => p with { InkWidth = v }),
            Paint("Ink strength", "1 is that of the game", 0, 1.1, 0.05, p => p.InkStrength, (p, v) => p with { InkStrength = v }),
            Paint("Ash height", "Where ash begins. 1 is that of the game.", 0.2, 3, 0.05, p => p.Ash, (p, v) => p with { Ash = v }),
            Paint("Contrast", "Between light and shade. 1 is that of the game.", 0, 1.5, 0.05, p => p.Contrast, (p, v) => p with { Contrast = v })
        ])
    ];

    public event Action? Changed, PlaceRequested, SeedRequested, OpenRequested, SaveRequested;
    // The design of the player, and what is in the picture: that design or the mountains of the game, which are still made in the old way.
    public MountainDesign Design { get; private set; } = MountainDesign.Usual;
    public LandRecipe Land => comparing ? MountainRecipe.Game : Design.Land;
    public GullyRecipe Gullies => comparing ? GullyRecipe.Game : Design.Gullies;
    public RockPaint Rock => comparing ? RockPaint.Game : Design.Paint;
    private bool comparing;
    private readonly Label title = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly List<Action> updates = [];
    private Button compare = null!;

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", GameBar.Panel("142638ed", 12, 10));
        SetAnchorsAndOffsetsPreset(LayoutPreset.RightWide, LayoutPresetMode.Minsize, 18);
        GrowHorizontal = GrowDirection.Begin;
        var all = new VBoxContainer { CustomMinimumSize = new(330, 0) };
        AddChild(all);
        all.AddChild(title);
        compare = Row(("Compare", "Switch between your design and the mountains of the game (C)", Compare), ("Reset all", "Give every step its first numbers", () => Use(MountainDesign.Usual)));
        Row(("Another place", "Go to other mountains of this world (N)", () => PlaceRequested?.Invoke()), ("Another seed", "Try the design in another world (Shift+N)", () => SeedRequested?.Invoke()));
        Row(("Open", "Open a design (Ctrl+O)", () => OpenRequested?.Invoke()), ("Save", "Save this design to a file (Ctrl+S)", () => SaveRequested?.Invoke()));
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(list);
        all.AddChild(scroll);
        foreach (var step in Steps) Add(list, step);
        Update();

        Button Row(params (string Text, string Hint, Action Action)[] buttons)
        {
            var row = new HBoxContainer();
            var made = buttons.Select(b => GameBar.Button(b.Text, b.Hint, 100, b.Action)).ToArray();
            foreach (var button in made) { button.SizeFlagsHorizontal = SizeFlags.ExpandFill; row.AddChild(button); }
            all.AddChild(row);
            return made[0];
        }
    }

    private void Add(Container list, DesignStep step)
    {
        var row = new HBoxContainer();
        var on = new CheckBox { TooltipText = step.Hint, FocusMode = FocusModeEnum.None };
        on.Toggled += value => Use(step.Set(Design, value));
        var body = new VBoxContainer { Visible = false };
        var name = GameBar.Button("", step.Hint, 0, () => { body.Visible = !body.Visible; Update(); });
        name.Alignment = HorizontalAlignment.Left;
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(on);
        row.AddChild(name);
        list.AddChild(row);
        list.AddChild(body);
        // A star marks what was changed.
        updates.Add(() =>
        {
            on.SetPressedNoSignal(step.Get(Design));
            bool changed = step.Get(Design) != step.Get(MountainDesign.Usual) || step.Knobs.Any(k => k.Get(Design) != k.Get(MountainDesign.Usual));
            name.Text = $"{(body.Visible ? "-" : "+")}  {step.Name}{(changed ? " *" : "")}";
        });
        foreach (var knob in step.Knobs) Add(body, knob);
    }

    private void Add(Container list, Knob knob)
    {
        var row = new HBoxContainer { TooltipText = knob.Hint };
        var name = new Label { Text = knob.Name, CustomMinimumSize = new(122, 0), TooltipText = knob.Hint, MouseFilter = MouseFilterEnum.Stop };
        // The wheel scrolls the list and never moves a slider.
        var slider = new HSlider
        {
            MinValue = knob.From, MaxValue = knob.To, Step = knob.By, Scrollable = false, FocusMode = FocusModeEnum.None,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Pass
        };
        var number = new Label { CustomMinimumSize = new(46, 0), HorizontalAlignment = HorizontalAlignment.Right };
        var reset = GameBar.Button("x", "Back to the first number", 26, () => Use(knob.Set(Design, knob.Get(MountainDesign.Usual))));
        foreach (Control part in new Control[] { name, slider, number, reset }) row.AddChild(part);
        list.AddChild(row);
        // Land is made again when the slider is released, paint at once.
        bool dragging = false;
        slider.DragStarted += () => dragging = true;
        slider.DragEnded += changed => { dragging = false; if (changed) Use(knob.Set(Design, slider.Value)); };
        slider.ValueChanged += value =>
        {
            number.Text = Show(value);
            var next = knob.Set(Design, value);
            if (!dragging || next.Land == Design.Land && next.Gullies == Design.Gullies) Use(next);
        };
        updates.Add(() =>
        {
            slider.SetValueNoSignal(knob.Get(Design));
            number.Text = Show(knob.Get(Design));
            reset.Disabled = knob.Get(Design) == knob.Get(MountainDesign.Usual);
        });
        static string Show(double value) => value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
    }

    // Changing something always shows the own design again.
    public void Use(MountainDesign design)
    {
        (Design, comparing) = (design, false);
        Update();
        Changed?.Invoke();
    }

    public void Compare()
    {
        comparing = !comparing;
        Update();
        Changed?.Invoke();
    }

    public void Head(uint seed, Mountains height) => title.Text = $"MOUNTAIN WORKSHOP   /   seed {seed}, {height.ToString().ToLowerInvariant()}";

    private void Update()
    {
        compare.Text = comparing ? "Showing old" : "Compare with old";
        foreach (var update in updates) update();
    }
}
