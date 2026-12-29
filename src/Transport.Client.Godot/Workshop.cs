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
// difference between light and shade. The owner chose them on
// 2026-12-27.
public sealed record RockPaint
{
    public static readonly RockPaint Game = new() { Details = false, InkWidth = 0.25 };
    public bool Details { get; init; } = true;
    public double InkWidth { get; init; } = 0.95;
    public double InkStrength { get; init; } = 0.55;
    public double Ash { get; init; } = 1.4;
    public double Contrast { get; init; } = 0.6;
}

// What a workshop changes. Equal numbers make equal designs.
public interface IDesign
{
    LandRecipe Land { get; }
    GullyRecipe Gullies { get; }
    RockPaint Paint { get; }
    // Higher where there is more to see.
    double Region(uint seed, double x, double y);
    // Height of the first view of a place in metres.
    float View => 850;
    // The first numbers of what is shown, and one design for everything that can be shown, for checking a file.
    IDesign First { get; }
    IEnumerable<IDesign> Views => [this];
}

// The mountains of the game.
public sealed record GameDesign : IDesign
{
    public IDesign First => this;
    public LandRecipe Land { get; } = new RangeRecipe();
    public GullyRecipe Gullies => GullyRecipe.Game;
    public RockPaint Paint => RockPaint.Game;
    public double Region(uint seed, double x, double y) => 0;
}

// One number of a design with its slider.
internal sealed record Knob(string Name, string Hint, double From, double To, double By, Func<IDesign, double> Get, Func<IDesign, double, IDesign> Set, Func<IDesign, bool>? Applies = null);
// One step in the making of the land, with its switch. Applies tells whether it has a meaning for what is shown, and always does if missing.
internal sealed record DesignStep(string Name, string Hint, Func<IDesign, bool> Get, Func<IDesign, bool, IDesign> Set, Knob[] Knobs, Func<IDesign, bool>? Applies = null);
// Something that can be shown alone and changed, such as a kind of mountains.
internal sealed record Choice(string Name, string Hint, Func<IDesign, IDesign> Pick, Func<IDesign, bool> Chosen);

// What a workshop is about. Old is what it can be compared with, if there is anything, and Widest its widest view in metres.
internal sealed record WorkshopKind(string Title, string Extension, IDesign Usual, IDesign? Old, float Widest, DesignStep[] Steps, params Choice[] Choices)
{
    public static readonly WorkshopKind Mountains = new("Mountain", "mountains.json", MountainDesign.Usual, new GameDesign(), 8000, MountainDesign.Steps, MountainDesign.Choices);
    // From higher above most craters are too small to see.
    public static readonly WorkshopKind Craters = new("Crater", "craters.json", CraterDesign.Usual, null, 3600, CraterDesign.Steps);
    // Wide enough for a whole range.
    public static readonly WorkshopKind Tears = new("Tear", "tears.json", TearDesign.Usual, null, 8000, TearDesign.Steps, TearDesign.Choices);
    // Older files may name steps that are gone. They are skipped.
    private static readonly JsonSerializerOptions format = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public string Write(IDesign design) => JsonSerializer.Serialize(design, design.GetType(), format);

    public IDesign Read(string text)
    {
        string name = Title.ToLowerInvariant();
        IDesign? design;
        try { design = (IDesign?)JsonSerializer.Deserialize(text, Usual.GetType(), format); }
        catch (JsonException e) { throw new InvalidDataException($"This is not a {name} design. {e.Message}"); }
        if (design is MountainDesign { Ranges: null } or MountainDesign { Mix: null } or TearDesign { Range: null } or TearDesign { Craters: null } || design is not { Land: not null, Gullies: not null, Paint: not null }) throw new InvalidDataException($"This is not a {name} design.");
        // Numbers outside the sliders could take forever or divide by zero.
        foreach (var view in design.Views)
        foreach (var knob in Steps.SelectMany(s => s.Knobs))
            if (!(knob.Get(view) >= knob.From && knob.Get(view) <= knob.To))
                throw new InvalidDataException($"{knob.Name} must be between {knob.From} and {knob.To}.");
        return design;
    }
}

// Development tool for trying how land is made. It never touches the rules of a game: Main shows its land in place of
// that of an empty world. Holds the design and the controls for it.
internal partial class Workshop : PanelContainer
{
    public WorkshopKind Kind { get; }
    public Workshop(WorkshopKind kind) => (Kind, Design) = (kind, kind.Usual);

    public event Action? Changed, GrayRequested, PlaceRequested, SeedRequested, OpenRequested, SaveRequested;
    // The design of the player, and what is in the picture: that design or the old one.
    public IDesign Design { get; private set; }
    private IDesign Seen => comparing ? Kind.Old! : Design;
    public LandRecipe Land => Seen.Land;
    public GullyRecipe Gullies => Seen.Gullies;
    public RockPaint Rock => Seen.Paint;
    private bool comparing;
    private readonly Label title = new() { AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly List<Action> updates = [];
    private Button compare = null!, gray = null!;

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", Ui.Box(Ui.Panel, 12, 10));
        SetAnchorsAndOffsetsPreset(LayoutPreset.RightWide, LayoutPresetMode.Minsize, 18);
        GrowHorizontal = GrowDirection.Begin;
        var all = new VBoxContainer { CustomMinimumSize = new(330, 0) };
        AddChild(all);
        all.AddChild(title);
        compare = Row(("Compare", "Switch between your design and the mountains of the game (C)", Compare), ("Reset all", "Give everything its first numbers", () => Use(Design.First)));
        compare.Visible = Kind.Old != null;
        Row(("Another place", "Go to another part of this world (N)", () => PlaceRequested?.Invoke()), ("Another seed", "Try the design in another world (Shift+N)", () => SeedRequested?.Invoke()));
        Row(("Open", "Open a design (Ctrl+O)", () => OpenRequested?.Invoke()), ("Save", "Save this design to a file (Ctrl+S)", () => SaveRequested?.Invoke()));
        gray = Row(("Gray relief", "Only light and shade on gray land, to judge its shape (G)", () => GrayRequested?.Invoke()));
        if (Kind.Choices.Length > 0)
        {
            var choices = new HFlowContainer();
            all.AddChild(choices);
            updates.Add(() =>
            {
                foreach (var old in choices.GetChildren()) { choices.RemoveChild(old); old.QueueFree(); }
                foreach (var choice in Kind.Choices) choices.AddChild(Ui.Choice(choice.Name, choice.Hint, choice.Chosen(Design), () => Use(choice.Pick(Design))));
            });
        }
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(list);
        all.AddChild(scroll);
        foreach (var step in Kind.Steps) Add(list, step);
        Update();

        Button Row(params (string Text, string Hint, Action Action)[] buttons)
        {
            var row = new HBoxContainer();
            var made = buttons.Select(b => Ui.Button(b.Text, b.Hint, 100, b.Action)).ToArray();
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
        bool open = false;
        var name = Ui.Button("", step.Hint, 0, () => { open = !open; Update(); });
        name.Alignment = HorizontalAlignment.Left;
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(on);
        row.AddChild(name);
        list.AddChild(row);
        list.AddChild(body);
        // A star marks what was changed.
        updates.Add(() =>
        {
            row.Visible = step.Applies?.Invoke(Design) ?? true;
            body.Visible = open && row.Visible;
            on.SetPressedNoSignal(step.Get(Design));
            var first = Design.First;
            bool changed = step.Get(Design) != step.Get(first) || step.Knobs.Any(k => k.Get(Design) != k.Get(first));
            name.Text = $"{(open ? "-" : "+")}  {step.Name}{(changed ? " *" : "")}";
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
        var reset = Ui.Button("x", "Back to the first number", 26, () => Use(knob.Set(Design, knob.Get(Design.First))));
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
            if (!dragging || next.Land.Equals(Design.Land) && next.Gullies == Design.Gullies) Use(next);
        };
        updates.Add(() =>
        {
            row.Visible = knob.Applies?.Invoke(Design) ?? true;
            slider.SetValueNoSignal(knob.Get(Design));
            number.Text = Show(knob.Get(Design));
            reset.Disabled = knob.Get(Design) == knob.Get(Design.First);
        });
        static string Show(double value) => value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
    }

    // Changing something always shows the own design again.
    public void Use(IDesign design)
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

    public void ShowGray(bool on) => gray.Text = on ? "Back to color" : "Gray relief";

    public void Head(uint seed, Mountains height) => title.Text = $"{Kind.Title.ToUpperInvariant()} WORKSHOP   /   seed {seed}{(height == Mountains.Flat ? "" : $", {height.ToString().ToLowerInvariant()}")}";

    private void Update()
    {
        compare.Text = comparing ? "Showing old" : "Compare with old";
        foreach (var update in updates) update();
    }
}
