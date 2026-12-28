using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

// The panel on the right of the actor workshop: adds shapes and holds the sliders of the one in hand.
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
        foreach (var group in Dial.All.GroupBy(d => d.Group))
        {
            var head = Ui.Label(Ui.Kind, group.Key);
            body.AddChild(head);
            updates.Add(() => head.Visible = group.Key == "Symmetry" || group.Any(d => d.Applies?.Invoke(layer!) ?? true));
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
                    edges.Visible = !outline.Visible;
                    outline.Display(layer.Outline);
                });
            }
            if (group.Key == "Symmetry") { body.AddChild(patterns); body.AddChild(along); }
            foreach (var dial in group) Add(dial);
            if (group.Key == "Form") body.AddChild(edges);
        }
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

    public void Display(Layer? now, bool isDraft, Layer? parent, bool asChild, bool canBeChild)
    {
        // A name that is being typed belongs to the layer it was begun for.
        if (now?.Id != layer?.Id && name.HasFocus()) name.ReleaseFocus();
        (layer, under) = (now, parent);
        if (name.Text != (now?.Name ?? "")) name.Text = now?.Name ?? "";
        name.PlaceholderText = now == null ? "" : $"Name of this {now.Shape.ToLowerInvariant()}";
        usual = Layer.Usual(parent).Arranged(now?.Pattern ?? Pattern.None, parent);
        title.Text = isDraft ? "New shape" : now?.Title ?? "Shape";
        (start.Visible, finish.Visible, body.Visible, empty.Visible) = (!isDraft, isDraft, now != null, now == null);

        // Buttons are made again only when an answer changes, so that a slider in the hand is never disturbed.
        string wanted = $"{asChild} {canBeChild} {now?.Pattern} {now?.Along} {now?.Upright}";
        if (wanted != choices)
        {
            choices = wanted;
            foreach (var list in new[] { places, patterns, along, edges }) Clear(list);
            places.AddChild(Ui.Choice("Same level", "New shapes go beside the chosen one", !asChild || !canBeChild, () => PlaceChosen?.Invoke(false)));
            var child = Ui.Choice("Child", "New shapes are glued to the chosen one, once to each of its copies", asChild && canBeChild, () => PlaceChosen?.Invoke(true));
            child.Disabled = !canBeChild;
            places.AddChild(child);
            if (now != null)
            {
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
    // How different, whether the whole level changes, and whether to show several versions.
    public event Action<double, bool, bool>? Varied;
    public event Action? LockToggled, DeleteRequested, CopyRequested, UndoRequested, RedoRequested, OpenRequested, SaveRequested, ClearRequested;
    // Whether to paste as a child.
    public event Action<bool>? PasteRequested;
    public event Action<bool>? GuideShown;

    private readonly VBoxContainer rows = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private readonly HFlowContainer scope = new();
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
        all.AddChild(Ui.Label(Ui.Kind, "Actor workshop"));
        var file = new HBoxContainer();
        ShapePanel.Fill(file, ("Open", "Open a concept (Ctrl+O)", () => OpenRequested?.Invoke()), ("Save", "Save this concept to a file (Ctrl+S)", () => SaveRequested?.Invoke()),
            ("Clear", "Remove everything and start with an empty scene. Undo brings it back", () => ClearRequested?.Invoke()));
        ShapePanel.Fill(history, ("Undo", "Ctrl+Z", () => UndoRequested?.Invoke()), ("Redo", "Ctrl+Y", () => RedoRequested?.Invoke()));
        all.AddChild(file);
        all.AddChild(history);

        all.AddChild(Ui.Label(Ui.Kind, "Layers"));
        all.AddChild(count);
        var scroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        scroll.AddChild(rows);
        all.AddChild(scroll);
        ShapePanel.Fill(chosen, ("Lock", "Random changes leave a locked layer as it is", () => LockToggled?.Invoke()), ("Delete", "Delete this layer and everything glued to it (Del)", () => DeleteRequested?.Invoke()));
        all.AddChild(chosen);
        ShapePanel.Fill(copies, ("Copy", "Copy this layer with everything glued to it (Ctrl+C)", () => CopyRequested?.Invoke()),
            ("Paste sibling", "Paste on the same level as the chosen layer, or on the ground if none is chosen (Ctrl+V)", () => PasteRequested?.Invoke(false)),
            ("Paste child", "Paste glued to every shape of the chosen layer (Ctrl+Shift+V)", () => PasteRequested?.Invoke(true)));
        all.AddChild(copies);
        (levelRow, levelSlider, levelNumber) = Ui.Slider("Show levels", "Hides everything below this level", 1, 2, 1);
        levelSlider.ValueChanged += value => LevelsChosen?.Invoke(value >= levelSlider.MaxValue ? int.MaxValue : (int)value);
        all.AddChild(levelRow);

        all.AddChild(Ui.Label(Ui.Kind, "Vary"));
        all.AddChild(scope);
        ShowScope();
        var (row, slider, number) = Ui.Slider("How different", "0 changes nothing and 100 keeps nothing of the old numbers", 0, 100, 1);
        slider.ValueChanged += value => number.Text = $"{value:0}";
        slider.Value = 25;
        number.Text = "25";
        all.AddChild(row);
        var vary = new HBoxContainer();
        ShapePanel.Fill(vary, ("Vary", "Change it at random, starting from what it is now", () => Varied?.Invoke(slider.Value / 100, wholeLevel, false)),
            ("6 versions", "Show six random changes side by side and click one", () => Varied?.Invoke(slider.Value / 100, wholeLevel, true)));
        all.AddChild(vary);

        all.AddChild(Ui.Label(Ui.Kind, "Random shapes"));
        var allowed = new HFlowContainer();
        foreach (var (kind, name) in new[]
        {
            (Kind.Box, "Box"), (Kind.Ball, "Ball"), (Kind.Cone, "Cone"), (Kind.Cylinder, "Cylinder"), (Kind.Pyramid, "Pyramid"), (Kind.Flowing, "Flowing"),
            (Kind.RoundPlane, "Round plane"), (Kind.RoundedBox, "Rounded box")
        })
        {
            var box = new CheckBox { Text = name, TooltipText = "Whether random shapes, random models and Vary may use it. One always stays on", ButtonPressed = true, FocusMode = FocusModeEnum.None };
            box.Toggled += on =>
            {
                if (on) kinds.Add(kind);
                else if (kinds.Count > 1) kinds.Remove(kind);
                else box.SetPressedNoSignal(true);
            };
            allowed.AddChild(box);
        }
        all.AddChild(allowed);
        var (mostRow, most, mostNumber) = Ui.Slider("Most shapes", "The model gets a random number of shapes, but never more than this", 3, 200, 1);
        most.ValueChanged += value => mostNumber.Text = $"{value:0}";
        most.Value = 40;
        mostNumber.Text = "40";
        all.AddChild(mostRow);
        var fresh = new HBoxContainer();
        ShapePanel.Fill(fresh, ("New random model", "Replace everything with a random collection of shapes. Undo brings the old model back", () => ModelRequested?.Invoke((int)most.Value)));
        all.AddChild(fresh);

        var guide = new CheckBox { Text = "Show scale", TooltipText = "Three goods wagons, and a ring of 41 m around the ground of a place", ButtonPressed = true, FocusMode = FocusModeEnum.None };
        guide.Toggled += on => GuideShown?.Invoke(on);
        all.AddChild(guide);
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
