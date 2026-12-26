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
public sealed record MountainDesign(MountainRecipe Land, GullyRecipe Gullies, RockPaint Paint)
{
    public static readonly MountainDesign Game = new(MountainRecipe.Game, GullyRecipe.Game, RockPaint.Game);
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
    private static Knob Land(string name, string hint, double from, double to, double by, Func<MountainRecipe, double> get, Func<MountainRecipe, double, MountainRecipe> set) =>
        new(name, hint, from, to, by, d => get(d.Land), (d, v) => d with { Land = set(d.Land, v) });
    private static Knob Gully(string name, string hint, double from, double to, double by, Func<GullyRecipe, double> get, Func<GullyRecipe, double, GullyRecipe> set) =>
        new(name, hint, from, to, by, d => get(d.Gullies), (d, v) => d with { Gullies = set(d.Gullies, v) });
    private static Knob Paint(string name, string hint, double from, double to, double by, Func<RockPaint, double> get, Func<RockPaint, double, RockPaint> set) =>
        new(name, hint, from, to, by, d => get(d.Paint), (d, v) => d with { Paint = set(d.Paint, v) });
    private static DesignStep Step(string name, string hint, Func<MountainRecipe, bool> get, Func<MountainRecipe, bool, MountainRecipe> set, params Knob[] knobs) =>
        new(name, hint, d => get(d.Land), (d, v) => d with { Land = set(d.Land, v) }, knobs);

    // In the order in which the land is made. Limits keep every combination fast enough and free of broken shapes.
    public static readonly DesignStep[] Steps =
    [
        Step("Regions", "Where mountains are. Off puts them everywhere.", r => r.Regions, (r, v) => r with { Regions = v },
            Land("Flat share", "Share of the world without mountains", 0, 0.9, 0.01, r => r.Plain, (r, v) => r with { Plain = v }),
            Land("Region size", "Usual size of a region in metres", 1000, 8000, 100, r => r.RegionSize, (r, v) => r with { RegionSize = v }),
            Land("Swell", "How far the land rises towards the middle, in metres", 0, 100, 1, r => r.Swell, (r, v) => r with { Swell = v })),
        Step("Kinds", "Chooses table land, hills, crags or ranges. Off mixes all of them everywhere.", r => r.Kinds, (r, v) => r with { Kinds = v },
            Land("Kind size", "Usual size of an area of one kind in metres", 200, 2000, 10, r => r.KindSize, (r, v) => r with { KindSize = v })),
        Step("Valleys", "Lowers the land into valleys and passes. Off leaves none.", r => r.Valleys, (r, v) => r with { Valleys = v },
            Land("Valley size", "Distance between valleys in metres", 150, 1500, 10, r => r.ValleySize, (r, v) => r with { ValleySize = v }),
            Land("Valley floor", "Share of the height left in the deepest valleys", 0, 1, 0.01, r => r.ValleyFloor, (r, v) => r with { ValleyFloor = v })),
        Step("Hills", "Round hills from two layers of noise.", r => r.Hills, (r, v) => r with { Hills = v },
            Land("Hill height", "Metres", 0, 200, 1, r => r.HillHeight, (r, v) => r with { HillHeight = v }),
            Land("Hill size", "Usual size of a hill in metres", 60, 500, 5, r => r.HillSize, (r, v) => r with { HillSize = v })),
        Step("Ranges", "Long connected ridges from folded noise.", r => r.Ranges, (r, v) => r with { Ranges = v },
            Land("Range height", "Height of the crests in metres", 0, 350, 5, r => r.RangeHeight, (r, v) => r with { RangeHeight = v }),
            Land("Range size", "Distance between crests in metres", 120, 1000, 10, r => r.RangeSize, (r, v) => r with { RangeSize = v }),
            Land("Side ridges", "Height of the smaller ridges in metres", 0, 150, 1, r => r.RangeSides, (r, v) => r with { RangeSides = v }),
            Land("Sharpness", "Higher makes the crests narrower", 1, 6, 0.1, r => r.RangeSharpness, (r, v) => r with { RangeSharpness = v })),
        Step("Crags", "Small summits with flat sides, close together.", r => r.Crags, (r, v) => r with { Crags = v },
            Land("Crag height", "Metres", 20, 250, 5, r => r.CragHeight, (r, v) => r with { CragHeight = v }),
            Land("Crag steepness", "1 is that of the game", 0.6, 2, 0.05, r => r.CragSteepness, (r, v) => r with { CragSteepness = v }),
            Land("Crag spacing", "Distance between crags in metres", 70, 250, 5, r => r.CragSpacing, (r, v) => r with { CragSpacing = v })),
        Step("Peaks", "Single large summits with flat sides.", r => r.Peaks, (r, v) => r with { Peaks = v },
            Land("Peak height", "Metres", 50, 450, 5, r => r.PeakHeight, (r, v) => r with { PeakHeight = v }),
            Land("Peak steepness", "1 is that of the game", 0.6, 2, 0.05, r => r.PeakSteepness, (r, v) => r with { PeakSteepness = v }),
            Land("Peak spacing", "Distance between places for a peak in metres", 150, 600, 10, r => r.PeakSpacing, (r, v) => r with { PeakSpacing = v }),
            Land("Rarity", "Higher leaves fewer peaks", 0, 0.9, 0.01, r => r.PeakRarity, (r, v) => r with { PeakRarity = v }),
            Land("Long ridges", "Share of the peaks that are ridges", 0, 1, 0.05, r => r.PeakRidged, (r, v) => r with { PeakRidged = v }),
            Land("Sides", "Fewest sides of the other peaks. Many make a cone.", 5, 9, 1, r => r.PeakSides, (r, v) => r with { PeakSides = (int)v })),
        Step("Blending", "Lets shapes run into each other. Off cuts them off sharply.", r => r.Blending, (r, v) => r with { Blending = v },
            Land("Blend", "1 is that of the game", 0, 5, 0.1, r => r.Blend, (r, v) => r with { Blend = v })),
        Step("Grooves", "Cut by noise. They do not follow the slope.", r => r.Grooves, (r, v) => r with { Grooves = v },
            Land("Groove depth", "Metres", 0, 80, 1, r => r.GrooveDepth, (r, v) => r with { GrooveDepth = v }),
            Land("Groove size", "Distance between grooves in metres", 20, 150, 1, r => r.GrooveSize, (r, v) => r with { GrooveSize = v })),
        Step("Ledges", "Uneven steps in steep rock.", r => r.Ledges, (r, v) => r with { Ledges = v },
            Land("Ledge height", "Metres between ledges", 6, 60, 1, r => r.LedgeHeight, (r, v) => r with { LedgeHeight = v }),
            Land("Ledge strength", "0 for none, 1 for the flattest", 0, 1, 0.02, r => r.LedgeStrength, (r, v) => r with { LedgeStrength = v })),
        Step("Terraces", "Steps of table land.", r => r.Terraces, (r, v) => r with { Terraces = v },
            Land("Terrace height", "Metres", 8, 80, 1, r => r.TerraceHeight, (r, v) => r with { TerraceHeight = v })),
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
    // The design of the player, and what is in the picture: that design or the one of the game.
    public MountainDesign Design { get; private set; } = MountainDesign.Game;
    public MountainDesign Shown => comparing ? MountainDesign.Game : Design;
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
        compare = Row(("Compare", "Switch between your design and the one of the game (C)", Compare), ("Reset all", "Give every step the numbers of the game", () => Use(MountainDesign.Game)));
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
        // A star marks what differs from the game.
        updates.Add(() =>
        {
            on.SetPressedNoSignal(step.Get(Design));
            bool changed = !step.Get(Design) || step.Knobs.Any(k => k.Get(Design) != k.Get(MountainDesign.Game));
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
        var reset = GameBar.Button("x", "Back to the number of the game", 26, () => Use(knob.Set(Design, knob.Get(MountainDesign.Game))));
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
            reset.Disabled = knob.Get(Design) == knob.Get(MountainDesign.Game);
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
        compare.Text = comparing ? "Showing the game" : "Compare";
        foreach (var update in updates) update();
    }
}
