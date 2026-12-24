using Godot;
using System;
using Transport.Simulation;

// Playback and file controls. Holds no game state.
internal partial class GameBar : PanelContainer
{
    public static readonly int[] Speeds = [1, 2, 5, 10];
    public event Action? PauseToggled, OpenRequested, SaveRequested, TrainToggled;
    public event Action<int>? SpeedChosen;
    private readonly Label time = new() { CustomMinimumSize = new Vector2(76, 0), HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Button[] speeds = new Button[Speeds.Length];
    private Button pause = null!, train = null!;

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
        AddThemeStyleboxOverride("panel", Panel("142638ed", 10, 8));
        SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, LayoutPresetMode.Minsize, 18);
        GrowVertical = GrowDirection.Begin;
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        AddChild(row);
        pause = Add("Pause", "Pause or resume (Space)", 84, () => PauseToggled?.Invoke());
        for (int i = 0; i < speeds.Length; i++)
        {
            int speed = Speeds[i];
            speeds[i] = Add($"{speed}x", $"Run at {speed} times normal speed ({i + 1})", 48, () => SpeedChosen?.Invoke(speed));
        }
        row.AddChild(time);
        train = Add("Stop train", "Stop or start the chosen train (S). Tab chooses another", 112, () => TrainToggled?.Invoke());
        Add("Open", "Open a saved game (Ctrl+O)", 68, () => OpenRequested?.Invoke());
        Add("Save", "Save this game (Ctrl+S)", 68, () => SaveRequested?.Invoke());

        Button Add(string text, string hint, int width, Action action)
        {
            // Buttons never take focus, so Space always means pause.
            var button = new Button
            {
                Text = text, TooltipText = hint, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(width, 34)
            };
            button.AddThemeStyleboxOverride("normal", Panel("26405a", 10, 5, 6));
            button.AddThemeStyleboxOverride("hover", Panel("35587a", 10, 5, 6));
            button.AddThemeStyleboxOverride("pressed", Panel("ffda66", 10, 5, 6));
            button.AddThemeColorOverride("font_pressed_color", new Color("142638"));
            button.Pressed += action;
            row.AddChild(button);
            return button;
        }
    }

    public void Display(bool paused, int speed, long tick, TrainState? chosen)
    {
        train.Disabled = chosen == null;
        train.Text = chosen == TrainState.Held ? "Start train" : "Stop train";
        // The chosen speed stays marked while paused. The button text always names what it will do.
        pause.Text = paused ? "Resume" : "Pause";
        for (int i = 0; i < speeds.Length; i++) Mark(speeds[i], Speeds[i] == speed);
        long seconds = tick / GameTime.TicksPerSecond;
        time.Text = $"{seconds / 3600}:{seconds / 60 % 60:00}:{seconds % 60:00}";

        static void Mark(Button button, bool on)
        {
            if (button.HasMeta("on") == on) return;
            if (on) button.SetMeta("on", true); else button.RemoveMeta("on");
            button.AddThemeStyleboxOverride("normal", Panel(on ? "ffda66" : "26405a", 10, 5, 6));
            button.AddThemeStyleboxOverride("hover", Panel(on ? "ffe694" : "35587a", 10, 5, 6));
            foreach (string state in new[] { "font_color", "font_hover_color" })
                if (on) button.AddThemeColorOverride(state, new Color("142638")); else button.RemoveThemeColorOverride(state);
        }
    }
}
