using Godot;
using System;

// Round buttons stand in bars, square ones in windows, and rows make up menus.
internal enum Shape { Round, Square, Row }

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

    public IconButton(Picture picture, string hint, Action action, Shape shape = Shape.Square, float side = 34, string text = "", string key = "")
    {
        (this.picture, Hint, this.shape, this.key) = (picture, hint, shape, key);
        (Text, FocusMode, CustomMinimumSize, Alignment) = (text, FocusModeEnum.None, new(side, side), HorizontalAlignment.Left);
        AddThemeStyleboxOverride("pressed", Face(Ui.LitFill, Ui.Lit));
        AddThemeStyleboxOverride("disabled", Face(Under, Under));
        Light(false);
        Pressed += action;
    }

    public bool Lit { get => lit; set { if (lit != value) Light(value); } }
    public Picture Shown { get => picture; set { if (picture != value) { picture = value; QueueRedraw(); } } }
    public string Words { set { if (Text != value) Text = value; } }

    // Rows lie flat on their panel until the pointer is over them.
    private Color Under => shape == Shape.Row ? new(Ui.Panel, 1) : Ui.Fill;

    private StyleBoxFlat Face(Color fill, Color edge)
    {
        int side = (int)CustomMinimumSize.Y;
        var box = Ui.Box(fill, 0, 0, shape == Shape.Round ? side / 2 : 6, edge);
        if (shape == Shape.Round) box.CornerDetail = 16;
        if (shape != Shape.Row) return box;
        (box.ContentMarginLeft, box.ContentMarginRight) = (side + 2, key == "" ? 10 : 24 + 9 * key.Length);
        return box;
    }

    private void Light(bool on)
    {
        lit = on;
        Color edge = shape == Shape.Row ? Under : Ui.Line;
        AddThemeStyleboxOverride("normal", on ? Face(Ui.LitFill, Ui.Lit) : Face(Under, edge));
        AddThemeStyleboxOverride("hover", on ? Face(Ui.LitFill, Ui.Text) : Face(Ui.Hover, shape == Shape.Row ? Ui.Hover : Ui.Text));
        QueueRedraw();
    }

    public override string _GetTooltip(Vector2 atPosition) => Explained ? "" : Hint;

    public override void _Draw()
    {
        var mode = GetDrawMode();
        bool down = mode is DrawMode.Pressed or DrawMode.HoverPressed;
        Color back = down || lit && !Disabled ? Ui.LitFill : mode == DrawMode.Hover ? Ui.Hover : Under;
        float side = CustomMinimumSize.Y;
        var middle = shape == Shape.Row ? new Vector2(side / 2 + 2, Size.Y / 2) : Size / 2;
        Pictures.Draw(this, picture, middle, side * 0.58f, back, Disabled ? Ui.Dim : null);
        if (key != "") DrawString(GetThemeDefaultFont(), new(Size.X - 12 - 9 * key.Length, Size.Y / 2 + 5), key, HorizontalAlignment.Left, -1, 13, Ui.Quiet);
    }
}
