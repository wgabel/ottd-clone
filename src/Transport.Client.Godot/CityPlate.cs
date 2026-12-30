using Godot;
using System;
using System.Collections.Generic;

// The goods and the city in the middle of the bar at the top. The drawing city-indicator.json gives its look and says in
// hidden layers where things are, so moving them in the linework tool moves them here. Reaches down over the land.
internal partial class CityPlate : Control
{
    // How much of the bar stays free on each side for time and the menu. The plate gets smaller in a narrow window.
    private const float Sides = 225;
    private readonly LineArt art = new("city-indicator");
    private readonly List<(IconButton Button, string Place)> goods = [];
    private readonly CityButton city;
    // Where the bars for goods end and how high their middle lies, both from the middle of the drawing.
    private readonly float reach, bars;
    private string title = "";
    private int level;
    private float progress;
    private float scale = 1;
    private Vector2 origin;

    public CityPlate(CityButton city)
    {
        this.city = city;
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(city);
        city.MouseEntered += QueueRedraw;
        city.MouseExited += QueueRedraw;
        (reach, bars) = (art.Bounds("Goods bar right/Bar tip").End.X, art.Bounds("Goods bar right/Bar").GetCenter().Y);
        Resized += Arrange;
    }

    // Place is the name of a layer in the group Places.
    public void Put(IconButton button, string place)
    {
        AddChild(button);
        goods.Add((button, place));
    }

    public void Show(string title, int level, float progress)
    {
        // A ring that moves by less than this looks the same.
        if (this.title == title && this.level == level && Mathf.Abs(this.progress - progress) < 0.002f) return;
        (this.title, this.level, this.progress) = (title, level, progress);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        // The bar can move this control without changing its size.
        if (IsVisibleInTree() && origin != Middle(out _)) Arrange();
    }

    // The middle of the screen. The bars for goods lie in the middle of the bar at every size.
    private Vector2 Middle(out float scale)
    {
        float wide = GetViewportRect().Size.X;
        scale = Mathf.Clamp((wide / 2 - Sides) / reach, 0.5f, 1);
        return new Vector2(Mathf.Round(wide / 2), TopBar.Tall / 2f - bars * scale) - GlobalPosition;
    }

    private Rect2 Placed(string place)
    {
        var at = art.Bounds($"Places/{place}");
        return new(origin + at.Position * scale, at.Size * scale);
    }

    private void Arrange()
    {
        origin = Middle(out scale);
        foreach (var (button, place) in goods)
        {
            var at = Placed(place);
            button.Inset = 27 * scale;
            button.AddThemeFontSizeOverride("font_size", Mathf.RoundToInt(14 * scale));
            button.CustomMinimumSize = Vector2.Zero;
            (button.Position, button.Size) = (at.Position, at.Size);
        }
        var (plate, disc) = (Placed("Title"), Placed("City"));
        var all = plate.Merge(disc);
        (city.Position, city.Size) = (all.Position, all.Size);
        city.Parts = [new(plate.Position - all.Position, plate.Size), new(disc.Position - all.Position, disc.Size)];
        QueueRedraw();
    }

    public override void _Draw()
    {
        art.Draw(this, origin, scale, path =>
        {
            if (path == "Progress ring/Progress") return progress;
            for (int i = 1; path.EndsWith("/Lit") && i < 10; i++) if (path == $"Levels/Level {i}/Lit") return i <= level ? 1 : 0;
            return null;
        });
        if (title == "") return;
        bool over = city.IsHovered();
        Write(title.ToUpperInvariant(), Placed("Title"), Ui.Wide, 17, over ? Ui.Lit : Ui.Text);
        Write($"{level}", Placed("Level"), Ui.Narrow, 34, over ? Ui.Lit : Ui.Copper);
    }

    private void Write(string text, Rect2 place, Font font, int size, Color color)
    {
        size = Mathf.RoundToInt(size * scale);
        float down = place.GetCenter().Y + (font.GetAscent(size) - font.GetDescent(size)) / 2;
        DrawString(font, new Vector2(place.Position.X, down).Round(), text, HorizontalAlignment.Center, place.Size.X, size, color);
    }
}

// The disc and the plate of the city as one button. The plate draws what it looks like.
internal partial class CityButton(Action action) : IconButton(Picture.People, "", action, Shape.Bare)
{
    public Rect2[] Parts = [];

    public override bool _HasPoint(Vector2 point)
    {
        if (Parts.Length < 2) return false;
        var disc = Parts[1];
        return Parts[0].HasPoint(point) || point.DistanceTo(disc.GetCenter()) <= disc.Size.X / 2;
    }
}
