using Godot;
using System;
using System.Linq;

internal enum Picture { Track, Signal, Station, Depot, Remove, Undo, Left, Right, Map, Home, Pause, Play, New, Open, Save, Report, Options, Straight, Curved, Free, Beside, Double, Contracts }

// A button with a picture instead of a word. The hint under the mouse says what it does.
internal partial class IconButton : Button
{
    private static readonly Color Bright = new("f6ecd2"), Dark = new("142638"), Dim = new("5b6c7c");
    private static readonly Color Go = new("35e04c"), Halt = new("ff3b30"), Accent = new("f0964a");
    private readonly StyleBoxFlat[] looks = [GameBar.Panel("26405a", 0, 0, 7), GameBar.Panel("35587a", 0, 0, 7), GameBar.Panel("ffda66", 0, 0, 7), GameBar.Panel("ffe694", 0, 0, 7), GameBar.Panel("1c3044", 0, 0, 7)];
    public string Hint;
    private Picture icon;
    private bool lit;

    public IconButton(Picture icon, string hint)
    {
        this.icon = icon;
        (Hint, FocusMode, CustomMinimumSize) = (hint, FocusModeEnum.None, new(42, 42));
        AddThemeStyleboxOverride("pressed", looks[2]);
        AddThemeStyleboxOverride("disabled", looks[4]);
        Light(false);
    }

    public bool Lit { get => lit; set { if (lit != value) Light(value); } }
    public Picture Shown { get => icon; set { if (icon != value) { icon = value; QueueRedraw(); } } }

    private void Light(bool on)
    {
        lit = on;
        AddThemeStyleboxOverride("normal", looks[on ? 2 : 0]);
        AddThemeStyleboxOverride("hover", looks[on ? 3 : 1]);
        QueueRedraw();
    }

    // Everything is drawn in a square of 28 by 28.
    public override void _Draw()
    {
        DrawSetTransform((Size - new Vector2(28, 28)) / 2);
        bool dark = lit || GetDrawMode() is DrawMode.Pressed or DrawMode.HoverPressed;
        Color ink = Disabled ? Dim : dark ? Dark : Bright, back = Disabled ? looks[4].BgColor : dark ? looks[2].BgColor : looks[0].BgColor;
        Color Tint(Color color) => Disabled ? Dim : color;
        void Line(float width, params float[] at) => DrawPolyline([.. at.Chunk(2).Select(p => new Vector2(p[0], p[1]))], ink, width, true);
        void Fill(Color color, params float[] at) => DrawColoredPolygon([.. at.Chunk(2).Select(p => new Vector2(p[0], p[1]))], color);
        void Box(float x, float y, float w, float h, Color color) => DrawRect(new(x, y, w, h), color);
        void Ends(params float[] at)
        {
            foreach (float[] p in at.Chunk(2))
            {
                DrawCircle(new(p[0], p[1]), 5.2f, back, true, -1, true);
                DrawCircle(new(p[0], p[1]), 3.6f, dark ? Dark : Tint(Accent), true, -1, true);
            }
        }
        void Rails()
        {
            foreach (var (y, half) in new[] { (4.5f, 7f), (10.5f, 9f), (17f, 11.5f), (24f, 14f) }) Line(3, 14 - half, y, 14 + half, y);
            Line(2.4f, 11, 0, 7, 28);
            Line(2.4f, 17, 0, 21, 28);
        }

        switch (icon)
        {
            case Picture.Track:
                Rails();
                break;
            case Picture.Remove:
                Rails();
                foreach (var (width, color) in new[] { (9f, back), (4.5f, dark ? Dark : Tint(Accent)) })
                {
                    DrawLine(new(5, 6), new(23, 23), color, width, true);
                    DrawLine(new(23, 6), new(5, 23), color, width, true);
                }
                break;
            case Picture.Signal:
                Box(12.6f, 16, 2.8f, 10, ink);
                Box(8, 25, 12, 2.4f, ink);
                Box(8, 1, 12, 17, ink);
                DrawCircle(new(14, 5.6f), 3.1f, Tint(Halt), true, -1, true);
                DrawCircle(new(14, 13.2f), 3.1f, Tint(Go), true, -1, true);
                break;
            case Picture.Station:
                // A roof over a platform with a waiting crate, beside a rail.
                Fill(ink, 1, 9, 5, 3, 23, 3, 27, 9);
                Box(5, 9, 2.4f, 11, ink);
                Box(20.6f, 9, 2.4f, 11, ink);
                Box(10.5f, 13, 7, 7, Tint(dark ? Dark : Accent));
                Box(1, 20, 26, 3, ink);
                Box(1, 25.4f, 26, 1.8f, ink);
                break;
            case Picture.Depot:
                // A shed with a locomotive looking out of its gate.
                Fill(ink, 14, 1, 27, 9, 27, 24, 1, 24, 1, 9);
                Box(6, 11, 16, 13, back);
                Box(9, 13, 10, 9, ink);
                Box(10.8f, 14.8f, 6.4f, 3, back);
                Box(1, 25.4f, 26, 1.8f, ink);
                break;
            case Picture.Undo:
                DrawArc(new(15, 16), 8.5f, -Mathf.Pi / 2, Mathf.Pi * 0.75f, 24, ink, 3.4f, true);
                Box(9, 5.8f, 6.2f, 3.4f, ink);
                Fill(ink, 2, 7.5f, 11, 0.5f, 11, 14.5f);
                break;
            case Picture.Left or Picture.Right:
                // A tile of land and the way it turns.
                float X(float x) => icon == Picture.Right ? x : 28 - x;
                Fill(ink, 14, 3, 24, 9, 14, 15, 4, 9);
                DrawPolyline([.. Enumerable.Range(0, 17).Select(i => Mathf.Pi - i * Mathf.Pi * 0.72f / 16).Select(a => new Vector2(X(14 + 11.5f * MathF.Cos(a)), 14 + 9.5f * MathF.Sin(a)))], ink, 3, true);
                Vector2[] tip = [new(X(27.5f), 12), new(X(27), 23), new(X(17.5f), 17.5f)];
                DrawColoredPolygon(tip, ink);
                break;
            case Picture.Map:
                Fill(ink, 1, 5, 9, 2, 9, 23, 1, 26);
                Fill(ink, 10.2f, 2, 17.8f, 5, 17.8f, 26, 10.2f, 23);
                Fill(ink, 19, 5, 27, 2, 27, 23, 19, 26);
                DrawPolyline([new(4, 20), new(9, 15), new(14, 17), new(19, 11), new(24, 8)], back, 2, true);
                break;
            case Picture.Home:
                Fill(ink, 14, 2, 27, 14, 1, 14);
                Box(19, 3, 3.6f, 8, ink);
                Box(5, 14, 18, 12, ink);
                Box(11.5f, 17, 5, 9, back);
                break;
            case Picture.Pause:
                Box(6, 4, 5.5f, 20, ink);
                Box(16.5f, 4, 5.5f, 20, ink);
                break;
            case Picture.Play:
                Fill(ink, 7, 3, 24, 14, 7, 25);
                break;
            case Picture.New:
                Fill(ink, 4, 2, 15, 2, 21, 8, 21, 26, 4, 26);
                Fill(back, 15, 2, 15, 8, 21, 8);
                DrawCircle(new(20, 20), 7.6f, back, true, -1, true);
                Line(3.4f, 20, 14, 20, 26);
                Line(3.4f, 14, 20, 26, 20);
                break;
            case Picture.Open:
                Fill(ink, 2, 5, 11, 5, 13.5f, 8, 23, 8, 23, 11.5f, 7, 11.5f, 2, 22);
                Fill(ink, 8.3f, 13, 27, 13, 22, 24, 3, 24);
                break;
            case Picture.Save:
                Fill(ink, 3, 3, 21, 3, 25, 7, 25, 25, 3, 25);
                Box(8, 3, 11, 7, back);
                Box(14.5f, 4.2f, 2.8f, 4.6f, ink);
                Box(7, 14.5f, 14, 10.5f, back);
                Box(9.5f, 17, 9, 1.8f, ink);
                Box(9.5f, 21, 9, 1.8f, ink);
                break;
            case Picture.Report:
                // Somebody says that something is wrong.
                Fill(ink, 2, 3, 26, 3, 26, 20, 14, 20, 7, 27, 7, 20, 2, 20);
                Box(12.4f, 6, 3.2f, 7, back);
                Box(12.4f, 14.6f, 3.2f, 3, back);
                break;
            case Picture.Contracts:
                // A sheet with a seal.
                Fill(ink, 4, 2, 24, 2, 24, 26, 4, 26);
                Box(7.5f, 6.5f, 13, 2.2f, back);
                Box(7.5f, 11.5f, 13, 2.2f, back);
                DrawCircle(new(18.5f, 20.5f), 5.4f, back, true, -1, true);
                DrawCircle(new(18.5f, 20.5f), 4, Tint(dark ? Dark : Accent), true, -1, true);
                break;
            // Track between the places where the player clicks.
            case Picture.Straight:
                Line(4, 5, 23, 23, 5);
                Ends(5, 23, 23, 5);
                break;
            case Picture.Curved:
                for (int i = 1; i < 4; i++)
                {
                    DrawCircle(new(5, 23 - 4.5f * i), 1.3f, ink, true, -1, true);
                    DrawCircle(new(5 + 4.5f * i, 5), 1.3f, ink, true, -1, true);
                }
                DrawArc(new(23, 23), 18, Mathf.Pi, Mathf.Pi * 1.5f, 24, ink, 4, true);
                Ends(5, 23, 5, 5, 23, 5);
                break;
            case Picture.Free:
                DrawPolyline([.. Enumerable.Range(0, 21).Select(i => i / 20f).Select(t => new Vector2(3.5f + 21 * t, 14 - 8.5f * MathF.Sin(Mathf.Tau * t)))], ink, 4, true);
                Ends(3.8f, 14, 24.2f, 14);
                break;
            case Picture.Beside:
                // New track with its places to click, along track that is there already.
                DrawArc(new(29, 29), 26, Mathf.Pi, Mathf.Pi * 1.5f, 24, ink with { A = 0.55f }, 3, true);
                DrawArc(new(29, 29), 15, Mathf.Pi * 1.05f, Mathf.Pi * 1.45f, 24, ink, 4, true);
                Ends(14.2f, 26.7f, 26.7f, 14.2f);
                break;
            case Picture.Double:
                // Two tracks with the way that trains take on each.
                Line(3.4f, 8, 26, 8, 10);
                Fill(ink, 8, 2, 13, 11, 3, 11);
                Line(3.4f, 20, 2, 20, 18);
                Fill(ink, 20, 26, 15, 17, 25, 17);
                break;
            case Picture.Options:
                for (int i = 0; i < 3; i++)
                {
                    float y = 6 + 8 * i, knob = new[] { 19f, 9f, 16f }[i];
                    Box(2, y - 1.2f, 24, 2.4f, ink);
                    DrawCircle(new(knob, y), 4.6f, back, true, -1, true);
                    DrawCircle(new(knob, y), 3.4f, ink, true, -1, true);
                }
                break;
        }
    }
}
