using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// The panel on the right of the models concept tool: adds shapes and holds the sliders of the one in hand.
internal partial class ShapePanel : PanelContainer
{
    public event Action<string, Func<Layer, Layer>>? Edited;
    public event Action? EditEnded, NewRequested, AddRequested, CancelRequested, RandomRequested;
    public event Action<bool>? PlaceChosen;

    private Layer? layer, under;
    // The first numbers of the layer, for the buttons that go back to them.
    private Layer usual = Layer.Usual(null);
    private readonly Label title = Ui.Label(Ui.Kind, ""), empty = new() { Text = "Nothing is chosen. Click a shape, or add a new one.", AutowrapMode = TextServer.AutowrapMode.WordSmart };
    private readonly LineEdit name = new() { MaxLength = Layer.LongestName, TooltipText = "A name for this layer, such as chimney" };
    private readonly HBoxContainer forms = new();
    private readonly HFlowContainer outlines = new();
    private readonly OutlineEditor outline = new();
    private readonly HFlowContainer places = new(), patterns = new(), along = new(), edges = new();
    private readonly HBoxContainer start = new(), finish = new();
    private readonly HFlowContainer swatches = new(), shining = new();
    private readonly ColorPickerButton picker = new() { EditAlpha = false, FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 30), TooltipText = "Choose any color" };
    // The color on screen, which can come from a parent.
    private Color seen;
    private readonly VBoxContainer body = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly List<Action> updates = [];
    private string? choices;

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", Ui.Box(Ui.Panel, 12, 10));
        SetAnchorsAndOffsetsPreset(LayoutPreset.RightWide, LayoutPresetMode.Minsize, Ui.Margin);
        GrowHorizontal = GrowDirection.Begin;
        var all = new VBoxContainer { CustomMinimumSize = new(330, 0) };
        AddChild(all);
        all.AddChild(title);
        all.AddChild(places);
        Fill(start, ("New shape", "Set up a cube and then add it", () => NewRequested?.Invoke()), ("Random shape", "Add a random shape with random options", () => RandomRequested?.Invoke()));
        Fill(finish, ("Add", "Add this shape to the model (Enter)", () => AddRequested?.Invoke()), ("Cancel", "Put it away (Esc)", () => CancelRequested?.Invoke()));
        all.AddChild(start);
        all.AddChild(finish);
        all.AddChild(empty);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        scroll.AddChild(body);
        all.AddChild(scroll);
        name.TextChanged += text => Edited?.Invoke("name", l => l with { Name = text == "" ? null : text });
        name.TextSubmitted += _ => name.ReleaseFocus();
        name.FocusExited += () => EditEnded?.Invoke();
        body.AddChild(name);
        body.AddChild(Ui.Label(Ui.Kind, "Start from"));
        Fill(forms, ("Cube", "Give this layer the size and form of a cube", () => Choose("form", l => l.AsCube())), ("Round plane", "Give this layer the size and form of a thin round plate", () => Choose("form", l => l.AsRoundPlane())),
            ("Flowing", "Draw an outline that is spun around the middle, for domes, hats and other soft shapes", () => Choose("form", l => l.AsFlowing())));
        body.AddChild(forms);
        var more = new HBoxContainer();
        Fill(more, ("Pitched roof", "A roof with a ridge from left to right", () => Choose("form", l => l.AsRoof())), ("Arch", "A gate, or a window if it is closed", () => Choose("form", l => l.AsArch())));
        body.AddChild(more);
        // Color comes first, because it is used on every layer.
        foreach (var group in Dial.All.GroupBy(d => d.Group).OrderBy(g => g.Key == Dial.Paint ? 0 : 1))
        {
            var head = Ui.Label(Ui.Kind, group.Key);
            body.AddChild(head);
            updates.Add(() => head.Visible = group.Key is "Symmetry" or Dial.Paint || group.Any(d => d.Applies?.Invoke(layer!) ?? true));
            if (group.Key == Dial.Paint) MakePaint();
            if (group.Key == "Flow")
            {
                foreach (var (name, spots) in Flow.Starts) outlines.AddChild(Ui.Button(name, "Start from this outline", 44, () => Choose("outline", l => l with { Outline = spots })));
                body.AddChild(outlines);
                body.AddChild(outline);
                outline.Changed += spots => Edited?.Invoke("outline", l => l with { Outline = spots });
                outline.Ended += () => EditEnded?.Invoke();
                updates.Add(() =>
                {
                    outlines.Visible = outline.Visible = layer!.Form == Form.Flowing;
                    edges.Visible = layer.Form == Form.Box;
                    outline.Display(layer.Outline);
                });
            }
            if (group.Key == "Symmetry") { body.AddChild(patterns); body.AddChild(along); }
            foreach (var dial in group) Add(dial);
            if (group.Key == "Form") body.AddChild(edges);
        }
    }

    private void MakePaint()
    {
        foreach (var (name, color) in ConceptPaint.Swatches)
        {
            var swatch = Ui.Button("", name, 34, () => Choose("color", l => l with { Color = color }));
            // The only boxes with a color of their own, because the color is what they are for.
            foreach (string state in new[] { "normal", "hover", "pressed" }) swatch.AddThemeStyleboxOverride(state, Ui.Box(new(color), 10, 4, edge: state == "normal" ? Ui.Line : Ui.Lit));
            swatches.AddChild(swatch);
        }
        body.AddChild(swatches);
        var row = new HBoxContainer();
        row.AddChild(picker);
        var back = Ui.Button("x", "Remove the color. The layer then has that of its parent", 26, () => Choose("color", l => l with { Color = null }));
        row.AddChild(back);
        body.AddChild(row);
        // Only what is needed for choosing a color, on a ground of its own.
        var wheel = picker.GetPicker();
        (wheel.PresetsVisible, wheel.ColorModesVisible, wheel.SlidersVisible) = (false, false, false);
        picker.GetPopup().AddThemeStyleboxOverride("panel", Ui.Box(Ui.Dark, 12, 12, edge: Ui.Line));
        picker.ColorChanged += color => Edited?.Invoke("color", l => l with { Color = color.ToHtml(false) });
        picker.PopupClosed += () => EditEnded?.Invoke();
        body.AddChild(shining);
        updates.Add(() =>
        {
            back.Disabled = layer!.Color == null;
            // While the picker is open it holds the finer color.
            if (!picker.GetPopup().Visible) picker.Color = seen;
        });
    }

    public static void Fill(Container row, params (string Text, string Hint, Action Action)[] buttons)
    {
        foreach (var (text, hint, action) in buttons)
        {
            var button = Ui.Button(text, hint, 60, action);
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(button);
        }
    }

    public static void Clear(Container list) { foreach (var old in list.GetChildren()) { list.RemoveChild(old); old.QueueFree(); } }

    private void Add(Dial dial)
    {
        // Fine enough for every range. The dial rounds the number.
        var (row, slider, number) = Ui.Slider(dial.Name, dial.Hint, 0, 1, 0.0005);
        var reset = Ui.Button("x", "Back to the first number", 26, () => { Set(dial.Get(usual)); EditEnded?.Invoke(); });
        row.AddChild(reset);
        body.AddChild(row);
        void Set(double value) => Edited?.Invoke($"{dial.Group} {dial.Name}", l => dial.Set(l, value));
        // The model follows while the slider moves.
        bool dragging = false;
        slider.DragStarted += () => dragging = true;
        slider.DragEnded += _ => { dragging = false; EditEnded?.Invoke(); };
        slider.ValueChanged += place => Set(dial.At(place));
        updates.Add(() =>
        {
            row.Visible = dial.Applies?.Invoke(layer!) ?? true;
            double value = dial.Get(layer!);
            // While it is dragged, the handle stays under the mouse and does not jump to rounded numbers.
            if (!dragging || dial.At(slider.Value) != value) slider.SetValueNoSignal(dial.Place(value));
            number.Text = value.ToString("0.###", CultureInfo.InvariantCulture);
            reset.Disabled = value == dial.Get(usual);
        });
    }

    public void Display(Layer? now, Color color, bool isDraft, Layer? parent, bool asChild, bool canBeChild)
    {
        seen = color;
        // The picker belongs to the layer it was opened for.
        if (now?.Id != layer?.Id && picker.GetPopup().Visible) picker.GetPopup().Hide();
        // A name that is being typed belongs to the layer it was begun for.
        if (now?.Id != layer?.Id && name.HasFocus()) name.ReleaseFocus();
        (layer, under) = (now, parent);
        if (name.Text != (now?.Name ?? "")) name.Text = now?.Name ?? "";
        name.PlaceholderText = now == null ? "" : $"Name of this {now.Shape.ToLowerInvariant()}";
        usual = Layer.Usual(parent).Arranged(now?.Pattern ?? Pattern.None, parent);
        title.Text = isDraft ? "New shape" : now?.Title ?? "Shape";
        (start.Visible, finish.Visible, body.Visible, empty.Visible) = (!isDraft, isDraft, now != null, now == null);

        // Buttons are made again only when an answer changes, so that a slider in the hand is never disturbed.
        string wanted = $"{asChild} {canBeChild} {now?.Pattern} {now?.Along} {now?.Upright} {now?.Light}";
        if (wanted != choices)
        {
            choices = wanted;
            foreach (var list in new[] { places, patterns, along, edges, shining }) Clear(list);
            places.AddChild(Ui.Choice("Same level", "New shapes go beside the chosen one", !asChild || !canBeChild, () => PlaceChosen?.Invoke(false)));
            var child = Ui.Choice("Child", "New shapes are glued to the chosen one, once to each of its copies", asChild && canBeChild, () => PlaceChosen?.Invoke(true));
            child.Disabled = !canBeChild;
            places.AddChild(child);
            if (now != null)
            {
                shining.AddChild(Ui.Choice("Light source", "The shape shines in its own color. It does not light up anything around it", now.Light, () => Choose("light", l => l with { Light = !l.Light })));
                foreach (var pattern in Enum.GetValues<Pattern>())
                    patterns.AddChild(Ui.Choice(pattern.ToString(), "How copies are placed", pattern == now.Pattern, () => { if (pattern != now.Pattern) Choose("pattern", l => l.Arranged(pattern, under)); }));
                if (now.Pattern == Pattern.Circle)
                    Ways(("Horizontal", "Lies flat like a ring", Vector3.Axis.Y), ("Vertical X", "Stands like a wheel, seen from the front", Vector3.Axis.Z), ("Vertical Z", "Stands like a wheel, seen from the side", Vector3.Axis.X));
                if (now.Pattern == Pattern.Mirror)
                    Ways(("Left and right", "Two copies", Vector3.Axis.X), ("Front and back", "Two copies", Vector3.Axis.Z), ("Both", "Four copies", Vector3.Axis.Y));
                edges.AddChild(Ui.Choice("All edges", "Leads to a sphere", !now.Upright, () => Choose("edges", l => l with { Upright = false })));
                edges.AddChild(Ui.Choice("Upright edges", "Leads to a cylinder", now.Upright, () => Choose("edges", l => l with { Upright = true })));
            }
        }
        if (now != null) foreach (var update in updates) update();

        void Ways(params (string Text, string Hint, Vector3.Axis Axis)[] ways)
        {
            // A mirror needs some distance from its middle, or both copies would be in the same place.
            foreach (var (text, hint, axis) in ways)
                along.AddChild(Ui.Choice(text, hint, axis == now!.Along, () => Choose("along", l => l.Pattern != Pattern.Mirror ? l with { Along = axis } : l with
                {
                    Along = axis, OffsetX = axis != Vector3.Axis.Z && l.OffsetX == 0 ? 60 : l.OffsetX, OffsetZ = axis != Vector3.Axis.X && l.OffsetZ == 0 ? 60 : l.OffsetZ
                })));
        }
    }

    private void Choose(string name, Func<Layer, Layer> change)
    {
        EditEnded?.Invoke();
        Edited?.Invoke(name, change);
        EditEnded?.Invoke();
    }
}

// The panel on the left: all layers of the model, random changes, files and what is shown.
internal partial class LayerPanel : PanelContainer
{
    public event Action<int>? Chosen, LevelsChosen, ModelRequested;
    // What a random place should be, and the only ingredient to roll again, if not all of them.
    public event Action<Story, Ingredient?>? PlaceRequested;
    public event Action<Story>? StoryChanged;
    public event Action? StoryEnded;
    // How different, whether the whole level changes, and whether to show several versions.
    public event Action<double, bool, bool>? Varied;
    public event Action? LockToggled, DeleteRequested, CopyRequested, UndoRequested, RedoRequested, OpenRequested, SaveRequested, ClearRequested;
    // How many metres small details may have to be smoothed away, and whether to leave out the underside.
    public event Action<double, bool>? ExportRequested;
    // Whether to paste as a child.
    public event Action<bool>? PasteRequested;
    public event Action<bool>? GuideShown;

    private readonly VBoxContainer rows = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly HFlowContainer scope = new();
    private readonly VBoxContainer exporting = new() { Visible = false };
    // The two halves of the panel. Only one is on screen.
    private readonly HBoxContainer tabs = new();
    private readonly VBoxContainer shapes = new() { SizeFlagsVertical = SizeFlags.ExpandFill }, chance = new() { SizeFlagsVertical = SizeFlags.ExpandFill };
    // What is only for places, and what is only for models without any rules.
    private readonly VBoxContainer placed = new(), free = new();
    private readonly Dictionary<string, HSlider> story = [];
    // Nothing means a model without rules.
    private Style? founded = Style.Industrial;
    private Style extended = Style.Organic;
    private readonly HBoxContainer history = new(), chosen = new(), copies = new();
    private readonly Label count = Ui.Label("", Ui.SmallSize, Ui.Quiet);
    private HBoxContainer levelRow = null!;
    private HSlider levelSlider = null!;
    private Label levelNumber = null!;
    private bool wholeLevel;
    // The shapes that random buttons may use. There is always at least one.
    private readonly HashSet<Kind> kinds = [.. Enum.GetValues<Kind>()];
    public IReadOnlySet<Kind> Kinds => kinds;
    private string? listed;

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", Ui.Box(Ui.Panel, 12, 10));
        SetAnchorsAndOffsetsPreset(LayoutPreset.LeftWide, LayoutPresetMode.Minsize, Ui.Margin);
        var all = new VBoxContainer { CustomMinimumSize = new(290, 0) };
        AddChild(all);
        all.AddChild(Ui.Label(Ui.Kind, "Models concept tool"));
        var file = new HBoxContainer();
        ShapePanel.Fill(file, ("Open", "Open a concept (Ctrl+O)", () => OpenRequested?.Invoke()), ("Save", "Save this concept to a file (Ctrl+S)", () => SaveRequested?.Invoke()),
            ("Export", "Make a combined model for Blender (Ctrl+E)", ToggleExport),
            ("Clear", "Remove everything and start with an empty scene. Undo brings it back", () => ClearRequested?.Invoke()));
        var export = MakeExport();
        ShapePanel.Fill(history, ("Undo", "Ctrl+Z", () => UndoRequested?.Invoke()), ("Redo", "Ctrl+Y", () => RedoRequested?.Invoke()));
        all.AddChild(file);
        all.AddChild(export);
        all.AddChild(history);

        all.AddChild(tabs);
        all.AddChild(count);
        all.AddChild(shapes);
        all.AddChild(chance);
        ShowTab(false);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        scroll.AddChild(rows);
        shapes.AddChild(scroll);
        ShapePanel.Fill(chosen, ("Lock", "Random changes leave a locked layer as it is", () => LockToggled?.Invoke()), ("Delete", "Delete this layer and everything glued to it (Del)", () => DeleteRequested?.Invoke()));
        shapes.AddChild(chosen);
        ShapePanel.Fill(copies, ("Copy", "Copy this layer with everything glued to it (Ctrl+C)", () => CopyRequested?.Invoke()),
            ("Paste sibling", "Paste on the same level as the chosen layer, or on the ground if none is chosen (Ctrl+V)", () => PasteRequested?.Invoke(false)),
            ("Paste child", "Paste glued to every shape of the chosen layer (Ctrl+Shift+V)", () => PasteRequested?.Invoke(true)));
        shapes.AddChild(copies);
        (levelRow, levelSlider, levelNumber) = Ui.Slider("Show levels", "Hides everything below this level", 1, 2, 1);
        levelSlider.ValueChanged += value => LevelsChosen?.Invoke(value >= levelSlider.MaxValue ? int.MaxValue : (int)value);
        shapes.AddChild(levelRow);

        shapes.AddChild(Ui.Label(Ui.Kind, "Vary"));
        shapes.AddChild(scope);
        ShowScope();
        var (row, slider, number) = Ui.Slider("How different", "0 changes nothing and 100 keeps nothing of the old numbers", 0, 100, 1);
        slider.ValueChanged += value => number.Text = $"{value:0}";
        slider.Value = 25;
        number.Text = "25";
        shapes.AddChild(row);
        var vary = new HBoxContainer();
        ShapePanel.Fill(vary, ("Vary", "Change it at random, starting from what it is now", () => Varied?.Invoke(slider.Value / 100, wholeLevel, false)),
            ("6 versions", "Show six random changes side by side and click one", () => Varied?.Invoke(slider.Value / 100, wholeLevel, true)));
        shapes.AddChild(vary);

        chance.AddChild(Ui.Label(Ui.Kind, "Random place"));
        MakeStory();
        chance.AddChild(placed);
        chance.AddChild(free);
        free.AddChild(Ui.Label(Ui.Kind, "Allowed shapes"));
        var allowed = new HFlowContainer();
        foreach (var (kind, name) in new[]
        {
            (Kind.Box, "Box"), (Kind.Ball, "Ball"), (Kind.Cone, "Cone"), (Kind.Cylinder, "Cylinder"), (Kind.Pyramid, "Pyramid"), (Kind.Flowing, "Flowing"),
            (Kind.RoundPlane, "Round plane"), (Kind.RoundedBox, "Rounded box"), (Kind.Roof, "Roof"), (Kind.Arch, "Arch")
        })
        {
            var box = new CheckBox { Text = name, TooltipText = "Whether Random shape, Vary and the style Free may use it. One always stays on", ButtonPressed = true, FocusMode = FocusModeEnum.None };
            box.Toggled += on =>
            {
                if (on) kinds.Add(kind);
                else if (kinds.Count > 1) kinds.Remove(kind);
                else box.SetPressedNoSignal(true);
            };
            allowed.AddChild(box);
        }
        free.AddChild(allowed);
        AddStory(chance, "Most shapes", "The model never gets more shapes than this. The smallest ones are left out first", 3, 300, 140);
        var fresh = new HBoxContainer();
        ShapePanel.Fill(fresh, ("New random model", "Replace everything. Undo brings the old model back", () =>
        {
            if (founded == null) ModelRequested?.Invoke((int)story["Most shapes"].Value); else PlaceRequested?.Invoke(Told(), null);
        }));
        chance.AddChild(fresh);

        var guide = new CheckBox { Text = "Show scale", TooltipText = "Three goods wagons, and a ring of 41 m around the ground of a place", ButtonPressed = true, FocusMode = FocusModeEnum.None };
        guide.Toggled += on => GuideShown?.Invoke(on);
        all.AddChild(guide);
    }

    private void ShowTab(bool random)
    {
        (shapes.Visible, chance.Visible) = (!random, random);
        ShapePanel.Clear(tabs);
        tabs.AddChild(Ui.Choice("Shapes", "The layers of the model", !random, () => ShowTab(false)));
        tabs.AddChild(Ui.Choice("Random", "Make a whole random place", random, () => ShowTab(true)));
    }

    // The controls of a random place. Moving them changes the place on screen, as long as nobody edited it.
    private void MakeStory()
    {
        var styles = Enum.GetValues<Style>();
        static string Name(Style style) => style == Style.ArtDeco ? "Art Deco" : $"{style}";
        List(chance, "Founded in", "The style of the core and of most other things. Free has no rules at all", [.. styles.Select(Name), "Free"], (int)founded!, i =>
        {
            founded = i < styles.Length ? styles[i] : null;
            (placed.Visible, free.Visible) = (founded != null, founded == null);
            Tell();
        });
        free.Hide();
        List(placed, "Extended in", "The style of everything that was added later", [.. styles.Select(Name)], (int)extended, i => { extended = styles[i]; Tell(); });
        AddStory(placed, "Extended", "How much was added later. 0 keeps the first style pure", 0, 100, 30);
        AddStory(placed, "Order", "100 is strictly symmetrical and 0 is wild", 0, 100, 60);
        AddStory(placed, "Damage", "0 is intact. More makes things lean, break off and fall over", 0, 100, 15);
        AddStory(placed, "Detail", "How many small things there are, as far as the limit of shapes allows", 0, 100, 55);
        placed.AddChild(Ui.Label(Ui.Kind, "Roll one part again"));
        var rolls = new HFlowContainer();
        foreach (var (one, hint) in new[]
        {
            (Ingredient.Core, "Another core. The rest follows its size"), (Ingredient.Motif, "Another small form that comes back everywhere"), (Ingredient.Layout, "Another arrangement on the ground"),
            (Ingredient.History, "Other additions and other damage"), (Ingredient.Details, "Other small things on the walls")
        }) rolls.AddChild(Ui.Button($"{one}", hint + ". Your own changes are lost, but Undo brings them back", 0, () => PlaceRequested?.Invoke(Told(), one)));
        placed.AddChild(rolls);

        static void List(Container to, string name, string hint, string[] names, int now, Action<int> chosen)
        {
            var row = new HBoxContainer();
            var label = Ui.Label(name);
            label.CustomMinimumSize = new(110, 0);
            row.AddChild(label);
            var list = new OptionButton { TooltipText = hint, FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            foreach (string one in names) list.AddItem(one);
            list.Selected = now;
            list.ItemSelected += i => chosen((int)i);
            row.AddChild(list);
            to.AddChild(row);
        }
    }

    private void AddStory(Container to, string name, string hint, double from, double most, double now)
    {
        var (row, slider, number) = Ui.Slider(name, hint, from, most, 1);
        slider.Value = now;
        number.Text = $"{now:0}";
        slider.ValueChanged += value => { number.Text = $"{value:0}"; Tell(); };
        slider.DragEnded += _ => StoryEnded?.Invoke();
        story[name] = slider;
        to.AddChild(row);
    }

    private Story Told() => new(founded ?? default, extended, story["Extended"].Value, story["Order"].Value, story["Damage"].Value, story["Detail"].Value, (int)story["Most shapes"].Value);
    private void Tell() { if (founded != null) StoryChanged?.Invoke(Told()); }

    public void ToggleExport() => exporting.Visible = !exporting.Visible;

    // What to choose before a model is exported.
    private VBoxContainer MakeExport()
    {
        exporting.AddChild(Ui.Label(Ui.Kind, "Export for Blender"));
        var (row, slider, number) = Ui.Slider("Smoothing", "Details smaller than this disappear. 0 keeps all of them, and more makes fewer triangles", 0, 100, 1);
        slider.ValueChanged += value => number.Text = $"{value:0} cm";
        slider.Value = ConceptExport.Smoothing * 100;
        number.Text = $"{slider.Value:0} cm";
        exporting.AddChild(row);
        var under = new HFlowContainer();
        exporting.AddChild(under);
        bool open = true;
        ShowUnder();
        var save = new HBoxContainer();
        ShapePanel.Fill(save, ("Save as .glb", "Choose a file. Shapes become one model without overlaps, and the concept stays as it is", () => ExportRequested?.Invoke(slider.Value / 100, open)));
        exporting.AddChild(save);
        return exporting;

        void ShowUnder()
        {
            ShapePanel.Clear(under);
            under.AddChild(Ui.Choice("Leave out the underside", "Faces that lie on the ground are never seen", open, () => { open = !open; ShowUnder(); }));
        }
    }

    private void ShowScope()
    {
        ShapePanel.Clear(scope);
        scope.AddChild(Ui.Choice("This layer", "Change only the chosen layer", !wholeLevel, () => { wholeLevel = false; ShowScope(); }));
        scope.AddChild(Ui.Choice("Its whole level", "Change every layer as deep as the chosen one", wholeLevel, () => { wholeLevel = true; ShowScope(); }));
    }

    public void Display(Concept concept, int? selected, int levels, int shapes, bool canUndo, bool canRedo, bool canPaste)
    {
        (history.GetChild<Button>(0).Disabled, history.GetChild<Button>(1).Disabled) = (!canUndo, !canRedo);
        var triangles = concept.Triangles();
        count.Text = $"{shapes} {(shapes == 1 ? "shape" : "shapes")}, about {Short(triangles.Values.Sum())} triangles";
        var layer = concept.Find(selected);
        foreach (var button in chosen.GetChildren().OfType<Button>()) button.Disabled = layer == null;
        (copies.GetChild<Button>(0).Disabled, copies.GetChild<Button>(1).Disabled, copies.GetChild<Button>(2).Disabled) = (layer == null, !canPaste, !canPaste || layer == null);
        chosen.GetChild<Button>(0).Text = layer?.Locked == true ? "UNLOCK" : "LOCK";

        int depth = concept.Depth;
        levelRow.Visible = depth > 1;
        if (depth > 1)
        {
            int show = Math.Min(levels, depth);
            // Changing the range could move the handle and tell others about it.
            levelSlider.SetBlockSignals(true);
            levelSlider.MaxValue = depth;
            levelSlider.Value = show;
            levelSlider.SetBlockSignals(false);
            levelSlider.QueueRedraw();
            levelNumber.Text = show == depth ? "all" : $"{show}";
        }

        // Made again only when a name changes.
        var all = concept.All().ToArray();
        string wanted = string.Join('\n', all.Select(l => $"{l.Level} {l.Layer.Id} {l.Layer.Title} {l.Layer.Locked} {triangles[l.Layer.Id]}")) + $"\n{selected}";
        if (wanted == listed) return;
        listed = wanted;
        ShapePanel.Clear(rows);
        foreach (var (one, level, _) in all)
        {
            var row = new HBoxContainer();
            row.AddChild(new Control { CustomMinimumSize = new(Math.Min(level - 1, 8) * 14, 0) });
            var button = Ui.Choice($"{one.Title}{(one.Locked ? " (locked)" : "")}", $"Level {level}", one.Id == selected, () => Chosen?.Invoke(one.Id));
            (button.Alignment, button.SizeFlagsHorizontal, button.ClipText) = (HorizontalAlignment.Left, SizeFlags.ExpandFill, true);
            row.AddChild(button);
            var cost = Ui.Label(Short(triangles[one.Id]), Ui.SmallSize, Ui.Quiet);
            (cost.TooltipText, cost.MouseFilter) = ("Triangles of this layer with all copies", MouseFilterEnum.Stop);
            row.AddChild(cost);
            rows.AddChild(row);
        }

        static string Short(double number) => number < 1000 ? $"{number:0}" : string.Create(CultureInfo.InvariantCulture, $"{number / 1000:0.#}k");
    }
}
