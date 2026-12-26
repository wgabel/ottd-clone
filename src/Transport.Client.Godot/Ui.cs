using Godot;
using System;

// Colors, boxes and the theme of the interface. Every bar, window, button and card takes its look from here.
// The colors of the land belong to Palette and those of single pictures to Pictures.
internal static class Ui
{
    public const int Margin = 18, TitleSize = 20, SmallSize = 12;
    public static readonly Color Panel = new("1b1f24f2"), Fill = new("2b3138"), Hover = new("3d4650"), Off = new("20252a"), Dark = new("14181c");
    public static readonly Color Text = new("f2ead8"), Quiet = new("aaa595"), Dim = new("616a72"), Line = new("6f6d64");
    // What is chosen, open or switched on.
    public static readonly Color Lit = new("ffcf6b"), LitFill = new("4b4129");
    // Numbers that wait for the player.
    public static readonly Color Attention = new("b9572a");
    // Go and stop. Only for what is allowed and what is not.
    public static readonly Color Allowed = new("63f56b"), Refused = new("ff5a4a");
    public static readonly Theme Theme = MakeTheme();

    public static StyleBoxFlat Box(Color color, int horizontal = 14, int vertical = 10, int radius = 8, Color? edge = null, int width = 1)
    {
        var box = new StyleBoxFlat
        {
            BgColor = color, ContentMarginLeft = horizontal, ContentMarginRight = horizontal, ContentMarginTop = vertical, ContentMarginBottom = vertical
        };
        box.SetCornerRadiusAll(radius);
        if (edge is not { } line) return box;
        box.BorderColor = line;
        box.SetBorderWidthAll(width);
        return box;
    }

    private static Theme MakeTheme()
    {
        var theme = new Theme();
        theme.SetStylebox("panel", "PanelContainer", Box(Panel, edge: Line));
        theme.SetStylebox("panel", "TooltipPanel", Box(Dark, 12, 8, 6, Line));
        theme.SetColor("font_color", "TooltipLabel", Text);
        theme.SetColor("font_color", "Label", Text);
        foreach (var (state, fill, edge, font) in new[]
        {
            ("normal", Fill, Line, "font_color"), ("hover", Hover, Text, "font_hover_color"), ("pressed", LitFill, Lit, "font_pressed_color"), ("disabled", Off, Off, "font_disabled_color")
        })
        {
            theme.SetStylebox(state, "Button", Box(fill, 10, 5, 6, edge));
            // The box of a check mark is its picture.
            theme.SetStylebox(state, "CheckBox", new StyleBoxEmpty());
            theme.SetColor(font, "Button", state == "disabled" ? Dim : Text);
        }
        theme.SetStylebox("background", "ProgressBar", Box(Dark, 4, 4, 4, Line));
        theme.SetStylebox("fill", "ProgressBar", Box(Quiet, 4, 4, 4));
        return theme;
    }

    // Fixes a control to a corner, an edge or the middle of its parent. It has no size of its own there, so it always fits
    // its content and grows away from the edge. Down moves it below something else.
    public static void Pin(Control control, Control.LayoutPreset preset, int margin = Margin, int down = 0)
    {
        control.SetAnchorsPreset(preset);
        control.OffsetLeft = control.OffsetRight = From(control.AnchorLeft);
        control.OffsetTop = control.OffsetBottom = From(control.AnchorTop) + down;
        (control.GrowHorizontal, control.GrowVertical) = (Away(control.AnchorLeft), Away(control.AnchorTop));
        int From(float anchor) => anchor switch { 0 => margin, 1 => -margin, _ => 0 };
        static Control.GrowDirection Away(float anchor) => anchor switch { 0 => Control.GrowDirection.End, 1 => Control.GrowDirection.Begin, _ => Control.GrowDirection.Both };
    }

    // Buttons never take focus, so Space always means pause.
    public static Button Button(string text, string hint, int width, Action action)
    {
        var button = new Button { Text = text, TooltipText = hint, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new(width, 34) };
        button.Pressed += action;
        return button;
    }

    public static Label Label(string text, int size = 0, Color? color = null)
    {
        var label = new Label { Text = text };
        if (size > 0) label.AddThemeFontSizeOverride("font_size", size);
        if (color is { } tint) label.AddThemeColorOverride("font_color", tint);
        return label;
    }

    // A small number on the corner of a button or a card. Hidden while there is nothing to count.
    public static Label Badge()
    {
        var badge = Label("", SmallSize);
        badge.AddThemeStyleboxOverride("normal", Box(Attention, 5, 0, 5));
        (badge.MouseFilter, badge.Visible) = (Control.MouseFilterEnum.Ignore, false);
        return badge;
    }

    public static void Count(Label badge, int number, int least = 1)
    {
        badge.Visible = number >= least;
        if (badge.Text != $"{number}") badge.Text = $"{number}";
    }
}
