using Godot;
using System;
using System.Collections.Generic;

// Colors, fonts, backgrounds and themes of the interface. Every bar, window, button and card takes its look from here.
// The colors of the land belong to Palette and those of single pictures to Pictures.
internal static class Ui
{
    public const int Margin = 18, SmallSize = 13;
    // Names of the kinds of text. Set them as the variation of a label.
    public const string Heading = "Heading", Kind = "Kind", Strong = "Strong", Note = "Note";
    // Windows are paper with ink. Everything else is light text on dark mist.
    public static readonly Color Paper = new("e0d4cb"), Ink = new("1f1c1b"), Faint = new("1f1c1b59");
    public static readonly Color Panel = new("25272af2"), Bar = new("6b6865"), Hover = new("4a4d50"), Off = new("2b2d2f"), Dark = new("1b1c1e");
    public static readonly Color Text = new("f4efe6"), Quiet = new("b9b3a9"), Dim = new("77746f"), Line = new("c4bdb3");
    // What is chosen, open or switched on.
    public static readonly Color Lit = new("ffcf6b"), LitFill = new("4b4129");
    // The line of a route. Darker than the red that means stop.
    public static readonly Color Route = new("a83c2c");
    // Numbers that wait for the player.
    public static readonly Color Attention = new("b9472a");
    // A place that makes more because it has its supplies. Darker than the green that means go.
    public static readonly Color Boost = new("2f7a3c");
    // Go and stop. Only for what is allowed and what is not.
    public static readonly Color Allowed = new("63f56b"), Refused = new("ff5a4a");

    public static readonly Font Narrow = Font("BarlowCondensed-Medium", 1), Wide = Font("BarlowCondensed-Medium", 4);
    public static readonly Font Serif = Font("Alegreya-Medium", 1), Italic = Font("Alegreya-MediumItalic", 0);
    private static readonly Dictionary<int, Texture2D> mists = [];
    public static readonly Theme Theme = MakeTheme(false), PaperTheme = MakeTheme(true);

    // Read as plain files, so that the game starts without an import by the editor.
    private static Font Font(string name, int spacing) =>
        new FontVariation { BaseFont = new FontFile { Data = FileAccess.GetFileAsBytes($"res://fonts/{name}.ttf") }, SpacingGlyph = spacing };

    // Small ones are drawn much smaller than their files and need smaller copies to stay smooth.
    public static Texture2D Image(string name, bool small = false)
    {
        var image = new Image();
        image.LoadWebpFromBuffer(FileAccess.GetFileAsBytes($"res://pictures/{name}.webp"));
        if (small) image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    // Corners are square. Only cards and small numbers are rounded.
    public static StyleBoxFlat Box(Color color, int horizontal = 14, int vertical = 10, int radius = 0, Color? edge = null, int width = 1)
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

    // A background without an edge. It gets thinner over the reach, in uneven clouds, until nothing is left. Most of
    // that lies outside the control.
    public static StyleBoxTexture Mist(Color color, int reach, int horizontal = 14, int vertical = 10, float wider = 0)
    {
        if (!mists.TryGetValue(reach, out var texture)) mists[reach] = texture = MakeMist(reach);
        var box = new StyleBoxTexture
        {
            Texture = texture, ModulateColor = color, ContentMarginLeft = horizontal, ContentMarginRight = horizontal, ContentMarginTop = vertical, ContentMarginBottom = vertical
        };
        box.SetTextureMarginAll(reach);
        box.SetExpandMarginAll(reach * 0.75f);
        box.ExpandMarginLeft += wider;
        box.ExpandMarginRight += wider;
        return box;
    }

    private static ImageTexture MakeMist(int reach)
    {
        int side = 2 * reach + 200;
        var noise = new FastNoiseLite { Seed = 7, Frequency = 0.9f / reach, FractalOctaves = 4 };
        var image = Godot.Image.CreateEmpty(side, side, false, Godot.Image.Format.Rgba8);
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                // Distance to the edge, with round corners.
                float dx = Math.Max(0, reach - Math.Min(x, side - 1 - x)), dy = Math.Max(0, reach - Math.Min(y, side - 1 - y));
                float inside = 1 - MathF.Sqrt(dx * dx + dy * dy) / reach, cloud = noise.GetNoise2D(x, y);
                float thick = Mathf.SmoothStep(0, 1, inside + cloud * 0.35f * Mathf.Clamp(inside * 3, 0, 1));
                float light = 1 - 0.07f * (cloud + 0.5f);
                image.SetPixel(x, y, new(light, light, light, inside <= 0 ? 0 : thick));
            }
        return ImageTexture.CreateFromImage(image);
    }

    private static Theme MakeTheme(bool paper)
    {
        Color text = paper ? Ink : Text, line = paper ? Ink : Line;
        var theme = new Theme { DefaultFont = Narrow, DefaultFontSize = 17 };
        theme.SetStylebox("panel", "PanelContainer", Mist(Panel, 60, 12, 8));
        theme.SetStylebox("panel", "TooltipPanel", Box(Dark, 12, 8));
        theme.SetColor("font_color", "TooltipLabel", Text);
        theme.SetColor("font_color", "Label", text);
        foreach (var (name, font, size) in new[] { (Heading, Serif, 36), (Kind, Wide, 18), (Strong, Serif, 20), (Note, Italic, 17) })
        {
            theme.SetTypeVariation(name, "Label");
            theme.SetFont("font", name, font);
            theme.SetFontSize("font_size", name, size);
        }
        // A picture on paper stands on a dark disc, because its colors are made for the dark.
        theme.SetColor("disc", nameof(PictureView), paper ? Dark : Colors.Transparent);
        foreach (var (state, fill, edge, font) in new[]
        {
            ("normal", new Color(text, 0), line, "font_color"), ("hover", new Color(text, 0.12f), text, "font_hover_color"),
            ("pressed", new Color(text, 0.25f), text, "font_pressed_color"), ("disabled", new Color(text, 0), new Color(text, 0.25f), "font_disabled_color")
        })
        {
            theme.SetStylebox(state, "Button", Box(fill, 10, 4, edge: edge));
            // The box of a check mark is its picture.
            theme.SetStylebox(state, "CheckBox", new StyleBoxEmpty());
            theme.SetColor(font, "Button", state == "disabled" ? new Color(text, 0.4f) : text);
        }
        theme.SetStylebox("background", "ProgressBar", Box(new(text, 0), 2, 2, edge: line));
        theme.SetStylebox("fill", "ProgressBar", Box(Quiet, 2, 2));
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
        var button = new Button { Text = text.ToUpperInvariant(), TooltipText = hint, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new(width, 32) };
        button.Pressed += action;
        return button;
    }

    // One of several answers on paper. The chosen one is gold.
    public static Button Choice(string text, string hint, bool chosen, Action action)
    {
        var button = Button(text, hint, 44, action);
        if (!chosen) return button;
        foreach (string state in new[] { "normal", "hover", "pressed" }) button.AddThemeStyleboxOverride(state, Box(LitFill, 10, 4, edge: Ink));
        foreach (string color in new[] { "font_color", "font_hover_color", "font_pressed_color" }) button.AddThemeColorOverride(color, Lit);
        return button;
    }

    // A name, a slider and its number in one row. The wheel scrolls the list around it and never moves the slider.
    public static (HBoxContainer Row, HSlider Slider, Label Number) Slider(string name, string hint, double from, double to, double by)
    {
        var row = new HBoxContainer { TooltipText = hint };
        var title = new Label { Text = name, CustomMinimumSize = new(122, 0), TooltipText = hint, MouseFilter = Control.MouseFilterEnum.Stop };
        var slider = new HSlider
        {
            MinValue = from, MaxValue = to, Step = by, Scrollable = false, FocusMode = Control.FocusModeEnum.None,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Pass
        };
        var number = new Label { CustomMinimumSize = new(46, 0), HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var part in new Control[] { title, slider, number }) row.AddChild(part);
        return (row, slider, number);
    }

    // A strip of paper behind what matters most in a window. Gold when something is on hold.
    public static StyleBoxFlat Strip(bool held) => Box(new(held ? Lit : Ink, held ? 0.55f : 0.07f), 12, 6);

    // Behind the boost of a place. Green while it has one.
    public static StyleBoxFlat BoostStrip(bool boosted) => boosted ? Box(new(Boost, 0.17f), 12, 6) : Strip(false);

    // A word on a colored box.
    public static Label Tag(string text, Color color)
    {
        var tag = Label(Kind, text);
        tag.AddThemeFontSizeOverride("font_size", 16);
        tag.AddThemeColorOverride("font_color", Text);
        tag.AddThemeStyleboxOverride("normal", Box(color, 10, 2));
        return tag;
    }

    public static Label Label(string text, int size = 0, Color? color = null)
    {
        var label = new Label { Text = text };
        if (size > 0) label.AddThemeFontSizeOverride("font_size", size);
        if (color is { } tint) label.AddThemeColorOverride("font_color", tint);
        return label;
    }

    // One of the kinds of text above.
    public static Label Label(string kind, string text) =>
        new() { Text = text, ThemeTypeVariation = kind, Uppercase = kind is Heading or Kind, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };

    // A thin line between two parts of a window.
    public static ColorRect Rule(bool paper = true) =>
        new() { Color = paper ? Faint : new(Line, 0.7f), CustomMinimumSize = new(0, 1), MouseFilter = Control.MouseFilterEnum.Ignore };

    // A small number on the corner of a button or a card. Hidden while there is nothing to count.
    public static Label Badge()
    {
        var badge = Label("", SmallSize, Text);
        badge.AddThemeStyleboxOverride("normal", Box(Attention, 6, 0, 3));
        (badge.MouseFilter, badge.Visible) = (Control.MouseFilterEnum.Ignore, false);
        return badge;
    }

    public static void Count(Label badge, int number)
    {
        badge.Visible = number > 0;
        if (badge.Text != $"{number}") badge.Text = $"{number}";
    }
}
