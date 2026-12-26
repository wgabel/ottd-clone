using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;

internal enum Tool { Track, Signals, Stations, Depots, Remove }
// How the track tool lays track.
internal enum Laying { Straight, Curved, Free, Beside }

// The toolbar. Every action of the player that is not in a panel of its own. Holds no game state.
internal partial class GameBar : PanelContainer
{
    public static readonly int[] Speeds = [1, 2, 5, 10];
    // How tools and hints are called. The hints also name the key.
    private static readonly (Tool Tool, Picture Icon, string Name, string Hint)[] Tools =
    [
        (Tool.Track, Picture.Track, "Track", "Lay track (B)\nChoose above how it runs"),
        (Tool.Signals, Picture.Signal, "Signals", "Signals (S)\nThey divide track into blocks, one train in each"),
        (Tool.Stations, Picture.Station, "Stations", "Stations (T)\nTrains load and unload there, and your goods lie there"),
        (Tool.Depots, Picture.Depot, "Depots", "Depots (D)\nYou create trains there, and trains turn round"),
        (Tool.Remove, Picture.Remove, "Remove track", "Remove track (X)\nClick a part, or drag along the track to take a stretch")
    ];
    private static readonly (Laying Way, Picture Icon, string Hint)[] Ways =
    [
        (Laying.Straight, Picture.Straight, "Straight track in steps\nClick where it starts, then where it ends"),
        (Laying.Curved, Picture.Curved, "Bend of 90 degrees in steps\nClick the start, the corner and the end. Equal lines give a circle"),
        (Laying.Free, Picture.Free, "Free track\nClick where it starts and ends. The shortest smooth shape is chosen"),
        (Laying.Beside, Picture.Beside, "Track beside other track\nClick next to a track, then farther along it. The new track follows every bend")
    ];
    // Stands above the bar while the player holds the track tool.
    private readonly PanelContainer ways = new() { TopLevel = true, Visible = false };
    public event Action<Laying>? LayingChosen;
    public event Action? DoubleToggled;
    public bool IsLit(Laying way) => ways.Visible && icons[Ways.First(w => w.Way == way).Icon].Lit;
    public static string Title(Tool tool) => Tools.First(t => t.Tool == tool).Name;
    public event Action? UndoRequested, MapRequested, HomeRequested, PauseToggled, ContractsToggled, OpenRequested, SaveRequested, NewRequested, ReportRequested;
    public event Action<Tool>? ToolChosen;
    public event Action<int>? SpeedChosen;
    public event Action<string>? Asked;
    public event Action<Control>? OptionsToggled;
    private readonly Label time = new() { CustomMinimumSize = new Vector2(66, 0), HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Button[] speeds = new Button[Speeds.Length];
    private readonly Dictionary<Picture, IconButton> icons = [];
    // Stands above the bar, so that it never covers another button.
    private readonly PanelContainer hintPanel = new() { TopLevel = true, ZIndex = 10, Visible = false, MouseFilter = MouseFilterEnum.Ignore };
    private readonly Label hintText = new();
    private (Control Button, Func<string> Text)? pointed;
    public string Hint => hintPanel.Visible ? hintText.Text : "";
    private ulong askedUntil;
    // -1 or 1 while a button to rotate is held down.
    public int Turning => icons[Picture.Right].ButtonPressed ? 1 : icons[Picture.Left].ButtonPressed ? -1 : 0;
    public bool IsLit(Tool tool) => icons[Tools.First(t => t.Tool == tool).Icon].Lit;

    public bool IsSpeedLit => speeds.Any(s => s.HasMeta("on"));

    // For demos and checks.
    public string Explains(Picture icon)
    {
        icons[icon].EmitSignal(Control.SignalName.MouseEntered);
        ShowHint();
        string hint = Hint;
        icons[icon].EmitSignal(Control.SignalName.MouseExited);
        ShowHint();
        return hint;
    }

    public bool Press(Picture icon)
    {
        if (icons[icon].Disabled || !icons[icon].Visible) return false;
        icons[icon].EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }

    // Hints appear in the colors of the other panels.
    public static readonly Theme Hints = MakeHints();
    private static Theme MakeHints()
    {
        var theme = new Theme();
        var box = Panel("0e1b28", 12, 8, 7);
        box.SetBorderWidthAll(1);
        box.BorderColor = new("5b7f9f");
        theme.SetStylebox("panel", "TooltipPanel", box);
        return theme;
    }

    public static StyleBoxFlat Panel(string color, int horizontal = 16, int vertical = 10, int radius = 10)
    {
        var box = new StyleBoxFlat
        {
            BgColor = new Color(color), ContentMarginLeft = horizontal, ContentMarginRight = horizontal,
            ContentMarginTop = vertical, ContentMarginBottom = vertical
        };
        box.SetCornerRadiusAll(radius);
        return box;
    }

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", Panel("142638ed", 8, 8));
        SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, LayoutPresetMode.Minsize, 18);
        GrowVertical = GrowDirection.Begin;
        Theme = Hints;
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 3);
        AddChild(row);
        hintPanel.AddThemeStyleboxOverride("panel", Hints.GetStylebox("panel", "TooltipPanel"));
        hintPanel.AddChild(hintText);
        AddChild(hintPanel);
        foreach (var (tool, icon, _, hint) in Tools) Add(icon, hint, () => ToolChosen?.Invoke(tool));
        Add(Picture.Undo, "Undo (Z)\nRemoves the latest track", () => UndoRequested?.Invoke());
        ways.AddThemeStyleboxOverride("panel", Panel("142638ed", 8, 8));
        AddChild(ways);
        var above = new HBoxContainer();
        above.AddThemeConstantOverride("separation", 3);
        ways.AddChild(above);
        foreach (var (way, icon, hint) in Ways) Add(icon, hint, () => LayingChosen?.Invoke(way), above);
        Add(Picture.Double, "Two tracks at once\nThe second runs on the left, so that trains can keep right. Place one-way signals to make them do it", () => DoubleToggled?.Invoke(), above);
        Add(Picture.Contracts, "", () => ContractsToggled?.Invoke());
        Gap();
        // These two work as long as they are held down.
        Add(Picture.Left, "Hold to rotate left (Q)", () => { });
        Add(Picture.Right, "Hold to rotate right (E)", () => { });
        Add(Picture.Map, "See as much as possible (M)", () => MapRequested?.Invoke());
        Add(Picture.Home, "Back to the start (Home)", () => HomeRequested?.Invoke());
        Gap();
        Add(Picture.Pause, "", () => PauseToggled?.Invoke());
        for (int i = 0; i < speeds.Length; i++)
        {
            int speed = Speeds[i];
            string hint = $"{(speed == 1 ? "Normal speed" : $"{speed} times normal speed")} ({i + 1})";
            speeds[i] = Button($"{speed}x", "", 36, () => SpeedChosen?.Invoke(speed), 6);
            Explain(speeds[i], () => hint);
            row.AddChild(speeds[i]);
        }
        row.AddChild(time);
        Gap();
        Add(Picture.New, "New game on another map", () =>
        {
            // Asked twice, because the current game is lost.
            if (askedUntil < Time.GetTicksMsec())
            {
                askedUntil = Time.GetTicksMsec() + 3000;
                Asked?.Invoke("Click again for a new game. What you have not saved is lost");
                return;
            }
            askedUntil = 0;
            NewRequested?.Invoke();
        });
        Add(Picture.Open, "Open a saved game (Ctrl+O)", () => OpenRequested?.Invoke());
        Add(Picture.Save, "Save this game (Ctrl+S)", () => SaveRequested?.Invoke());
        Add(Picture.Report, "Report a problem\nWrites a file with this game that you can send", () => ReportRequested?.Invoke());
        Gap();
        Add(Picture.Options, "How the picture looks", () => OptionsToggled?.Invoke(icons[Picture.Options]));

        void Explain(Control button, Func<string> text)
        {
            button.MouseEntered += () => pointed = (button, text);
            button.MouseExited += () => { if (pointed?.Button == button) pointed = null; };
        }
        void Gap() => row.AddChild(new Control { CustomMinimumSize = new(2, 0) });
        void Add(Picture icon, string hint, Action action, HBoxContainer? into = null)
        {
            var button = new IconButton(icon, hint);
            button.Pressed += action;
            Explain(button, () => button.Hint);
            icons[icon] = button;
            (into ?? row).AddChild(button);
        }
    }

    private void ShowHint()
    {
        hintPanel.Visible = pointed != null;
        if (pointed is not { } at) return;
        hintText.Text = at.Text();
        hintPanel.Size = hintPanel.GetCombinedMinimumSize();
        hintPanel.Position = new(at.Button.GlobalPosition.X, (ways.Visible ? ways.GlobalPosition.Y : GlobalPosition.Y) - 8 - hintPanel.Size.Y);
    }

    // Buttons never take focus, so Space always means pause.
    public static Button Button(string text, string hint, int width, Action action, int margin = 10)
    {
        var button = new Button
        {
            Text = text, TooltipText = hint, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(width, 34)
        };
        button.AddThemeStyleboxOverride("normal", Panel("26405a", margin, 5, 6));
        button.AddThemeStyleboxOverride("hover", Panel("35587a", margin, 5, 6));
        button.AddThemeStyleboxOverride("pressed", Panel("ffda66", margin, 5, 6));
        button.AddThemeStyleboxOverride("disabled", Panel("1c3044", margin, 5, 6));
        button.AddThemeColorOverride("font_pressed_color", new Color("142638"));
        button.Pressed += action;
        return button;
    }

    public void Display(bool paused, int speed, long tick, Tool? held, Laying laying, bool twice, bool full, int offered, bool contracts, bool undo, bool options)
    {
        foreach (var (tool, icon, _, _) in Tools) icons[icon].Lit = tool == held;
        foreach (var (way, icon, _) in Ways) icons[icon].Lit = way == laying;
        // Only straight and curved track can be double.
        icons[Picture.Double].Visible = laying is Laying.Straight or Laying.Curved;
        icons[Picture.Double].Lit = twice;
        ways.Visible = held == Tool.Track;
        ways.Size = ways.GetCombinedMinimumSize();
        ways.Position = new(GlobalPosition.X, GlobalPosition.Y - 6 - ways.Size.Y);
        icons[Picture.Station].Visible = icons[Picture.Contracts].Visible = full;
        icons[Picture.Contracts].Lit = contracts;
        icons[Picture.Contracts].Hint = $"Contracts (C)\n{(offered == 0 ? "None is" : $"{offered} {(offered == 1 ? "is" : "are")}")} waiting for your answer";
        if (icons[Picture.Undo].Disabled == undo)
        {
            icons[Picture.Undo].Disabled = !undo;
            icons[Picture.Undo].QueueRedraw();
        }
        icons[Picture.New].Lit = askedUntil > Time.GetTicksMsec();
        icons[Picture.Options].Lit = options;
        // The picture always shows what a click will do. No speed is marked while time stands still.
        icons[Picture.Pause].Shown = paused ? Picture.Play : Picture.Pause;
        icons[Picture.Pause].Hint = paused ? "Let time run (Space)" : "Pause (Space)";
        ShowHint();
        for (int i = 0; i < speeds.Length; i++) Mark(speeds[i], !paused && Speeds[i] == speed);
        long seconds = tick / GameTime.TicksPerSecond;
        time.Text = $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}";

        static void Mark(Button button, bool on)
        {
            if (button.HasMeta("on") == on) return;
            if (on) button.SetMeta("on", true); else button.RemoveMeta("on");
            button.AddThemeStyleboxOverride("normal", Panel(on ? "ffda66" : "26405a", 6, 5, 6));
            button.AddThemeStyleboxOverride("hover", Panel(on ? "ffe694" : "35587a", 6, 5, 6));
            foreach (string state in new[] { "font_color", "font_hover_color" })
                if (on) button.AddThemeColorOverride(state, new Color("142638")); else button.RemoveThemeColorOverride(state);
        }
    }
}
