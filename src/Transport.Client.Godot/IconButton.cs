using Godot;
using System;

// Round buttons stand in bars, square ones in windows, and rows make up menus and the bar at the top. A bare one shows
// nothing, because what it lies on looks like a button already.
internal enum Shape { Round, Square, Row, Bare }

// A button with a picture. A row also has words and can name its key.
internal partial class IconButton : Button
{
    private readonly Shape shape;
    private readonly string key;
    private Picture picture;
    private bool lit;
    public string Hint;
    // A bar shows the hint itself, at a place where it covers no other button.
    public bool Explained;
    // What a row lies on. It shows through the gaps of the picture.
    public Color Ground = new(Ui.Panel, 1);
    // Puts the picture on a dark disc, for goods on a light ground.
    public bool Disc;
    // For a row on a drawing that has the picture already. The words begin this far from the left.
    public float Inset { get => inset; set { if (inset != value) { inset = value; Dress(); } } }
    private float inset;

    public IconButton(Picture picture, string hint, Action action, Shape shape = Shape.Square, float side = 32, string text = "", string key = "")
    {
        (this.picture, Hint, this.shape, this.key) = (picture, hint, shape, key);
        (Text, FocusMode, CustomMinimumSize, Alignment) = (text, FocusModeEnum.None, new(side, side), HorizontalAlignment.Left);
        if (side < 30) AddThemeFontSizeOverride("font_size", 15);
        Dress();
        Pressed += action;
    }

    private void Dress()
    {
        AddThemeStyleboxOverride("pressed", Face(Ui.LitFill, Ui.Lit));
        AddThemeStyleboxOverride("disabled", Face(Under, shape == Shape.Row ? Under : Ui.Off));
        Light(lit);
    }

    public bool Lit { get => lit; set { if (lit != value) Light(value); } }
    public Picture Shown { get => picture; set { if (picture != value) { picture = value; QueueRedraw(); } } }
    public string Words { set { if (Text != value) Text = value; } }

    // Rows lie flat until the pointer is over them.
    private Color Under => shape == Shape.Row ? new(Ui.Text, 0) : Ui.Dark;
    private Color Over => shape == Shape.Row ? new(Ui.Text, 0.14f) : Ui.Hover;

    private StyleBox Face(Color fill, Color edge)
    {
        if (shape == Shape.Bare) return new StyleBoxEmpty();
        int side = (int)CustomMinimumSize.Y;
        var box = Ui.Box(fill, 0, 0, shape == Shape.Round ? side / 2 : 0, shape == Shape.Row ? null : edge);
        if (shape == Shape.Round) box.CornerDetail = 16;
        if (shape != Shape.Row) return box;
        (box.ContentMarginLeft, box.ContentMarginRight) = inset > 0 ? (inset, 0) : (side + 4, key == "" ? 8 : 24 + 8 * key.Length);
        return box;
    }

    private void Light(bool on)
    {
        lit = on;
        var fill = shape == Shape.Row ? new Color(Ui.Lit, 0.2f) : Ui.LitFill;
        AddThemeStyleboxOverride("normal", on ? Face(fill, Ui.Lit) : Face(Under, Ui.Line));
        AddThemeStyleboxOverride("hover", on ? Face(fill, Ui.Text) : Face(Over, Ui.Text));
        foreach (string color in new[] { "font_color", "font_hover_color" }) AddThemeColorOverride(color, on ? Ui.Lit : Ui.Text);
        QueueRedraw();
    }

    public override string _GetTooltip(Vector2 atPosition) => Explained ? "" : Hint;

    public override void _Draw()
    {
        if (shape == Shape.Bare || inset > 0) return;
        var mode = GetDrawMode();
        bool down = mode is DrawMode.Pressed or DrawMode.HoverPressed;
        Color back = shape == Shape.Row ? Ground : down || lit && !Disabled ? Ui.LitFill : mode == DrawMode.Hover ? Ui.Hover : Under;
        float side = CustomMinimumSize.Y;
        // Without words the picture stands in the middle.
        var middle = shape == Shape.Row && Text != "" ? new Vector2(side / 2 + 2, Size.Y / 2) : Size / 2;
        if (Disc)
        {
            back = Ui.Dark;
            DrawCircle(middle, side * 0.46f, back, true, -1, true);
        }
        Pictures.Draw(this, picture, middle, side * (shape == Shape.Row ? 0.66f : 0.56f), back, Disabled ? Ui.Dim : null);
        if (key != "") DrawString(Ui.Narrow, new(Size.X - 10 - 8 * key.Length, Size.Y / 2 + 5), key, HorizontalAlignment.Left, -1, 14, Ui.Quiet);
    }
}
