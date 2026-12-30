using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;

internal enum Tool { Track, Signals, Yards, Depots, Remove, Higher, Lower, Smooth }
// How the track tool lays track.
internal enum Laying { Straight, Curved, Free, Beside, Loop, Circle }

// The bar at the bottom: tools, trains and the view. Holds no game state.
internal partial class GameBar : SlideBar
{
    // How much of the lower edge the bar takes.
    public const int Tall = 84;
    // How tools and hints are called. The hints also name the key.
    private static readonly (Tool Tool, Picture Icon, string Name, string Key, string Hint)[] Tools =
    [
        (Tool.Track, Picture.Track, "Track", "B", "Lay track (B)\nThe list above chooses how it runs"),
        (Tool.Signals, Picture.Signal, "Signals", "S", "Signals (S)\nThey divide track into blocks.\nThe list above chooses the kind"),
        (Tool.Yards, Picture.Yard, "Freight yards", "T", "Freight yards (T)\nOn the ground of a place trains load and unload there. Anywhere else it is a storage for your goods"),
        (Tool.Depots, Picture.Depot, "Depots", "D", "Depots (D)\nYou create trains there, and trains turn round"),
        (Tool.Remove, Picture.Remove, "Remove track", "X", "Remove track (X)\nClick a part, or drag along the track to take a stretch"),
        (Tool.Higher, Picture.Higher, "Higher", "G", "Raise the land (G)\nHold the left button over the land"),
        (Tool.Lower, Picture.Lower, "Lower", "H", "Lower the land (H)\nHold the left button over the land"),
        (Tool.Smooth, Picture.Smooth, "Smooth", "J", "Smooth the land (J)\nHold the left button to take out bumps and hollows")
    ];
    private static readonly (Laying Way, Picture Icon, string Hint)[] Ways =
    [
        (Laying.Straight, Picture.Straight, "Straight\nTrack in steps. Click where it starts, then where it ends"),
        (Laying.Curved, Picture.Curved, "Bend\nIt turns by 90 degrees, in steps. Click the start, the corner and the end. Equal lines give a circle"),
        (Laying.Free, Picture.Free, "Free\nTrack without steps. Click where it starts and ends. The shortest smooth shape is chosen.\nNear a connection, dotted lines show it mirrored. Start at a ring to repeat it or to complete an X"),
        (Laying.Beside, Picture.Beside, "Beside\nTrack beside other track. Click next to a track, then farther along it. The new track follows every bend"),
        (Laying.Loop, Picture.Loop, "Loop\nA turning loop at the end of two parallel tracks. Click both open ends. Then move away to make it larger and click again"),
        (Laying.Circle, Picture.Circle, "Circle\nFor example for a roundabout. Click where it starts, then its opposite side. On track it touches that track")
    ];
    private static readonly (int Size, Picture Icon, string Name)[] Brushes = [.. Railway.BrushSizes.Zip([Picture.SmallBrush, Picture.MiddleBrush, Picture.LargeBrush], ["Small", "Medium", "Large"])];
    public static bool Shapes(Tool? tool) => tool is Tool.Higher or Tool.Lower or Tool.Smooth;
    public static string Title(Tool tool) => Of(tool).Name;
    private static (Tool Tool, Picture Icon, string Name, string Key, string Hint) Of(Tool tool) => Tools.First(t => t.Tool == tool);

    public event Action? UndoRequested, MapRequested, HomeRequested, DoubleToggled, GridToggled, SnapToggled;
    // How wide the brush for land is, in metres.
    public event Action<int>? BrushChosen;
    // Whether the next signal is a path signal.
    public event Action<bool>? PathsChosen;
    public event Action<Tool>? ToolChosen;
    public event Action<Laying>? LayingChosen;
    public event Action<int>? TrainChosen;
    private SlideMenu track = null!, signals = null!, land = null!, buildings = null!, trains = null!, view = null!;
    // The trains in their menu. The rows stay in place while only their words change, so that a click never misses.
    private readonly List<(int Id, IconButton Row)> listed = [];
    private Tool? held;

    public GameBar() : base(true) { }

    // -1 or 1 while a button to rotate is held down.
    public int Turning => this[Picture.Right].ButtonPressed ? 1 : this[Picture.Left].ButtonPressed ? -1 : 0;

    public override void _Ready()
    {
        base._Ready();
        Row.AddThemeConstantOverride("separation", 26);
        AddThemeStyleboxOverride("panel", Ui.Mist(new(Ui.Panel, 0.92f), 90, 20, 2, 150));
        (track, signals, land, buildings, trains, view) = (Menu(), Menu(), Menu(), Menu(), Menu(), Menu());
        track.Slim();

        Large(Picture.Track, "Track", Of(Tool.Track).Hint, () => ToolChosen?.Invoke(Tool.Track));
        foreach (var (way, icon, hint) in Ways) Add(track, icon, "", "", hint, () => LayingChosen?.Invoke(way), true);
        Add(track, Picture.Double, "", "", "Double\nTwo tracks at once, straight or in a bend.\nThe second runs on the left, so that trains can keep right.\nPlace one-way signals to make them do it", () => DoubleToggled?.Invoke(), true);
        Add(track, Picture.Grid, "", "", "Grid (F3)\nShows the grid while you lay track. It only helps to see. Snapping works without it too", () => GridToggled?.Invoke(), true);
        Add(track, Picture.Snap, "", "", "Snap (F4)\nKeeps new track on the grid.\nStraight track and bends run along the grid or diagonally, and free track goes from point to point.\nOn other track it starts where that track meets the grid", () => SnapToggled?.Invoke(), true);
        AddTool(track, Tool.Remove);
        Add(track, Picture.Undo, "", "", "Undo (Z)\nRemoves the latest track", () => UndoRequested?.Invoke(), true);

        Large(Picture.Signal, "Signals", Of(Tool.Signals).Hint, () => ToolChosen?.Invoke(Tool.Signals));
        Add(signals, Picture.BlockSignal, "Block", "", "Block signals\nOne train at a time in the block behind them", () => PathsChosen?.Invoke(false), true);
        Add(signals, Picture.PathSignal, "Path", "", "Path signals\nTrains share the block behind them as long as their paths do not touch.\nA train waits where its path ends, so place none where it would block a junction", () => PathsChosen?.Invoke(true), true);

        Large(Picture.Land, "Land", "Shape the land", () => Slide(land, this[Picture.Land]));
        foreach (var tool in new[] { Tool.Higher, Tool.Lower, Tool.Smooth }) AddTool(land, tool);
        foreach (var (size, icon, name) in Brushes) Add(land, icon, name, "", $"A brush that is {size} m wide\nPage up and Page down choose the next size", () => BrushChosen?.Invoke(size), true);

        Large(Picture.Buildings, "Buildings", "Freight yards and depots", () => Slide(buildings, this[Picture.Buildings]));
        AddTool(buildings, Tool.Yards);
        AddTool(buildings, Tool.Depots);

        Large(Picture.Train, "Trains", "All your trains", () => Slide(trains, this[Picture.Train]));

        Large(Picture.View, "View", "Turn and move the view", () => Slide(view, this[Picture.View]));
        // These two work as long as they are held down.
        Add(view, Picture.Left, "Rotate left", "Q", "Hold to rotate left (Q)", () => { }, true);
        Add(view, Picture.Right, "Rotate right", "E", "Hold to rotate right (E)", () => { }, true);
        Add(view, Picture.Map, "Whole map", "M", "See as much as possible (M)", () => MapRequested?.Invoke(), true);
        Add(view, Picture.Home, "Start", "Home", "Back to the start (Home)", () => HomeRequested?.Invoke(), true);

        Ui.Pin(this, LayoutPreset.CenterBottom, 8);

        IconButton Large(Picture icon, string caption, string hint, Action action) => Add(new IconButton(icon, hint, action, Shape.Round, 42), caption);
        void AddTool(SlideMenu menu, Tool tool)
        {
            var (_, icon, name, key, hint) = Of(tool);
            // The menu for track has only pictures. Its hints begin with the name and the key.
            Add(menu, icon, menu == track ? "" : name, menu == track ? "" : key, hint, () => ToolChosen?.Invoke(tool), true);
        }
    }

    // A line with a ring at each end of the bar.
    public override void _Draw()
    {
        foreach (var (x, way) in new[] { (6f, -1), (Size.X - 6, 1) })
        {
            DrawLine(new(x, 23), new(x + way * 46, 23), new(Ui.Line, 0.6f), 1, true);
            DrawArc(new(x + way * 49, 23), 3, 0, Mathf.Tau, 16, Ui.Line, 1.2f, true);
        }
    }

    public void Display(Tool? tool, Laying laying, bool twice, bool gridded, bool snapping, bool paths, int brush, bool full, bool undo, IReadOnlyList<TrainView> all, bool plan)
    {
        // The plan view neither builds nor turns.
        foreach (var icon in new[] { Picture.Track, Picture.Signal, Picture.Land, Picture.Buildings, Picture.Left, Picture.Right })
        {
            if (this[icon].Disabled == plan) continue;
            this[icon].Disabled = plan;
            this[icon].QueueRedraw();
            if (!plan) continue;
            foreach (var menu in new[] { track, signals, land, buildings }) menu.Close();
        }
        if (tool != held)
        {
            held = tool;
            // The menu of a tool follows it, also when a key was pressed.
            if (tool is Tool.Track or Tool.Remove) track.OpenAt(this[Picture.Track], true); else track.Close();
            if (tool == Tool.Signals) signals.OpenAt(this[Picture.Signal], true); else signals.Close();
            if (Shapes(tool)) land.OpenAt(this[Picture.Land], true); else land.Close();
            if (tool is Tool.Yards or Tool.Depots) buildings.OpenAt(this[Picture.Buildings], true); else buildings.Close();
        }
        foreach (var (each, icon, _, _, _) in Tools) this[icon].Lit = each == tool || each == Tool.Track && track.Visible;
        foreach (var (way, icon, _) in Ways) this[icon].Lit = way == laying && tool == Tool.Track;
        this[Picture.BlockSignal].Lit = !paths;
        this[Picture.PathSignal].Lit = paths;
        // Only straight and curved track can be double.
        bool pairs = laying is Laying.Straight or Laying.Curved;
        this[Picture.Double].Lit = twice && pairs && tool == Tool.Track;
        this[Picture.Grid].Lit = gridded;
        this[Picture.Snap].Lit = snapping;
        if (this[Picture.Double].Disabled == pairs)
        {
            this[Picture.Double].Disabled = !pairs;
            this[Picture.Double].QueueRedraw();
        }
        this[Picture.Buildings].Lit = buildings.Visible || tool is Tool.Yards or Tool.Depots;
        this[Picture.Land].Lit = land.Visible || Shapes(tool);
        foreach (var (size, icon, _) in Brushes) this[icon].Lit = size == brush;
        this[Picture.Train].Lit = trains.Visible;
        this[Picture.View].Lit = view.Visible;
        this[Picture.Yard].Visible = full;
        if (this[Picture.Undo].Disabled == undo)
        {
            this[Picture.Undo].Disabled = !undo;
            this[Picture.Undo].QueueRedraw();
        }
        if (trains.Visible) List(all);
        ShowHint();
    }

    private void List(IReadOnlyList<TrainView> all)
    {
        if (all.Count == 0 || !listed.Select(l => l.Id).SequenceEqual(all.Select(t => t.Id)))
        {
            trains.Clear();
            listed.Clear();
            if (all.Count == 0) trains.Note("No trains yet. Create one in a depot");
            foreach (int id in all.Select(t => t.Id))
                listed.Add((id, Explain(trains.Add(Picture.Train, "", "", "Show this train", () => TrainChosen?.Invoke(id)), trains)));
        }
        foreach (var (train, (_, row)) in all.Zip(listed)) row.Words = $"Train {train.Id}   {State(train)}";
    }

    private static string State(TrainView t) => t switch
    {
        { Mode: TrainMode.Crashed } => "crashed",
        { Mode: TrainMode.Lost } => "no way",
        { WaitingBlock: not null } => "waiting",
        { Mode: TrainMode.Running, AtYard: true } => "loading",
        { Mode: TrainMode.Running, Depot: not null } => "leaving",
        { Mode: TrainMode.Running } => "running",
        { Depot: not null } => "in a depot",
        _ => "stopped"
    };
}
