using Godot;
using System;
using System.Collections.Generic;

// Stops of a route below one another, each with its number on the line that the train follows. A dotted line leads from
// the last stop back to the first, because a train repeats its route.
internal partial class RouteList : MarginContainer
{
    private const float Return = 7, Main = 33, Radius = 13, First = 21;
    private readonly VBoxContainer rows = new();
    private readonly int? next;

    // Next is the position of the stop that the train is heading for.
    public RouteList(int? next)
    {
        this.next = next;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddThemeConstantOverride("margin_left", (int)(Main + Radius) + 10);
        rows.AddThemeConstantOverride("separation", 18);
        rows.SortChildren += QueueRedraw;
        AddChild(rows);
    }

    public void Add(Control stop) => rows.AddChild(stop);

    public override void _Draw()
    {
        var tops = new List<float>();
        foreach (var child in rows.GetChildren()) if (child is Control stop) tops.Add(rows.Position.Y + stop.Position.Y);
        if (tops.Count == 0) return;
        float first = tops[0] + First, last = tops[^1] + First;
        if (tops.Count > 1)
        {
            DrawLine(new(Main, first), new(Main, last), Ui.Route, 8);
            for (float x = Main - Radius; x > Return; x -= 7) Dot(x, last);
            for (float y = last; y > first; y -= 7) Dot(Return, y);
            for (float x = Return; x < Main - Radius - 8; x += 7) Dot(x, first);
            float tip = Main - Radius - 1;
            DrawColoredPolygon([new(tip, first), new(tip - 8, first - 5), new(tip - 8, first + 5)], Ui.Route);
        }
        for (int i = 0; i < tops.Count; i++)
        {
            var middle = new Vector2(Main, tops[i] + First);
            bool heading = i == next;
            DrawCircle(middle, Radius, Ui.Route, true, -1, true);
            if (!heading) DrawCircle(middle, Radius - 3, Ui.Paper, true, -1, true);
            string number = $"{i + 1}";
            float wide = Ui.Narrow.GetStringSize(number, HorizontalAlignment.Left, -1, 17).X;
            DrawString(Ui.Narrow, middle + new Vector2(-wide / 2, 6), number, HorizontalAlignment.Left, -1, 17, heading ? Ui.Text : Ui.Ink);
            if (i == 0) continue;
            // Which way the train goes, in the gap above this stop.
            float y = tops[i] - 9;
            DrawPolyline([new(Main - 3.5f, y - 2), new(Main, y + 2), new(Main + 3.5f, y - 2)], Ui.Text, 2, true);
        }

        void Dot(float x, float y) => DrawCircle(new(x, y), 1.7f, Ui.Route, true, -1, true);
    }
}

// One stop of a route that the player edits. The whole block can be dragged to another place.
internal partial class StopBlock : PanelContainer
{
    public StopBlock(bool held, Action grabbed)
    {
        AddThemeStyleboxOverride("panel", Ui.Box(new(held ? Ui.Lit : Ui.Ink, held ? 0.35f : 0.04f), 8, 5, edge: Ui.Ink));
        (MouseDefaultCursorShape, TooltipText) = (CursorShape.Move, "Drag to change the order of the stops");
        GuiInput += input => { if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) grabbed(); };
    }
}
