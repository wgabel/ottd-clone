using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;

// The height of the track over a whole round of a route, from left to right. Uphill is red and downhill green, the stronger the
// steeper, and level track has the color of the text. The owner allowed these two colors here, because a graph has no signals in it.
internal partial class RouteGraph : Control
{
    private const float Left = 44, Right = 14, Top = 30, Bottom = 44, Thick = 4;
    private const int Letters = 15;
    private static readonly Color GentleUp = new("d99a8c"), SteepUp = new("b3160c"), GentleDown = new("8fb48b"), SteepDown = new("0d6b2b");
    private readonly RouteProfile profile;
    private readonly string[] names;
    private readonly double limit;
    // Heights in metres at the lower and the upper edge.
    private readonly double low, high;
    private long? pointed;

    // The track under the pointer.
    public TrackPoint? Pointed => pointed is { } mm && IsVisibleInTree() && profile.PartAt(mm) is { } part
        ? new(part.Track, part.FromMm + (mm - part.AtMm) * Math.Sign(part.ToMm - part.FromMm)) : null;

    // Names belong to the stops of the profile. Limit is the steepest climb of track in percent.
    public RouteGraph(RouteProfile profile, string[] names, double limit, Action clicked)
    {
        (this.profile, this.names, this.limit) = (profile, names, limit);
        double least = profile.Parts.Min(p => Math.Min(p.StartHeightMm, p.EndHeightMm)) / 1000d, most = profile.Parts.Max(p => Math.Max(p.StartHeightMm, p.EndHeightMm)) / 1000d;
        // Nearly level track must not look like mountains.
        double spare = Math.Max(0, 10 - (most - least)) / 2;
        (low, high) = (least - spare, most + spare);
        (CustomMinimumSize, SizeFlagsHorizontal, MouseFilter) = (new(430, 190), SizeFlags.ExpandFill, MouseFilterEnum.Pass);
        MouseExited += () => Point(null);
        GuiInput += input =>
        {
            if (input is InputEventMouseMotion move) Point(Mathf.Clamp((move.Position.X - Left) / Wide, 0, 1));
            else if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && pointed != null) clicked();
        };
    }

    private void Point(float? share)
    {
        pointed = share is { } s ? (long)(s * (double)profile.LengthMm) : null;
        QueueRedraw();
    }

    private float Wide => Mathf.Max(1, Size.X - Left - Right);
    private float X(long mm) => Left + (float)(mm / (double)profile.LengthMm) * Wide;
    private float Y(double metres) => Size.Y - Bottom - (float)((metres - low) / (high - low)) * (Size.Y - Top - Bottom);

    private Color Tint(double slope)
    {
        if (Math.Abs(slope) < BuildOverlay.Level) return Ui.Ink;
        float steep = (float)Math.Clamp((Math.Abs(slope) - BuildOverlay.Level) / Math.Max(0.1, limit - BuildOverlay.Level), 0, 1);
        return slope > 0 ? GentleUp.Lerp(SteepUp, steep) : GentleDown.Lerp(SteepDown, steep);
    }

    public override void _Draw()
    {
        float ground = Size.Y - Bottom;
        DrawLine(new(Left, ground), new(Size.X - Right, ground), Ui.Faint, 1);
        foreach (var part in profile.Parts)
        {
            Vector2 from = new(X(part.AtMm), Y(part.StartHeightMm / 1000d)), to = new(X(part.EndMm), Y(part.EndHeightMm / 1000d));
            // Too narrow shapes have no area.
            if (to.X - from.X > 0.5f && Math.Min(ground - from.Y, ground - to.Y) > 0.5f)
                DrawColoredPolygon([from, to, new(to.X, ground), new(from.X, ground)], new(Tint(part.Slope), 0.13f));
        }
        var written = new List<Rect2>();
        // The round ends at the first stop, so both ends of the graph have its name.
        foreach (var ((mm, _), name) in profile.Stops.Zip(names).OrderBy(s => s.First.AtMm == 0 ? 0 : s.First.AtMm == profile.LengthMm ? 1 : 2))
        {
            DrawDashedLine(new(X(mm), Top - 6), new(X(mm), ground), new(Ui.Ink, 0.45f), 1, 4);
            Write(X(mm), Top - 12, name, Ui.Ink);
        }
        foreach (var part in profile.Parts)
        {
            Vector2 from = new(X(part.AtMm), Y(part.StartHeightMm / 1000d)), to = new(X(part.EndMm), Y(part.EndHeightMm / 1000d));
            var tint = Tint(part.Slope);
            DrawLine(from, to, tint, Thick, true);
            // Round corners close the gaps between parts.
            DrawCircle(to, Thick / 2, tint, true, -1, true);
        }
        // The steepest ones first, because not all of them have room.
        foreach (var part in profile.Parts.Where(p => Math.Abs(p.Slope) >= BuildOverlay.Level).OrderByDescending(p => Math.Abs(p.Slope)))
        {
            float middle = (X(part.AtMm) + X(part.EndMm)) / 2;
            if (X(part.EndMm) - X(part.AtMm) < 26 && part != profile.Steepest) continue;
            Write(middle, Y((part.StartHeightMm + part.EndHeightMm) / 2000d) - 10, $"{Math.Abs(part.Slope):F1}%", Tint(part.Slope).Darkened(0.25f));
        }
        foreach (var (mm, depot) in profile.Depots)
        {
            DrawLine(new(X(mm), ground - 4), new(X(mm), ground + 4), Ui.Ink, 2);
            Write(X(mm), ground + 18, $"D{depot}", Ui.Ink);
        }
        DrawString(Ui.Narrow, new(0, Y(high) + 5), Metres(high), HorizontalAlignment.Left, Left - 6, Letters, Ui.Ink);
        DrawString(Ui.Narrow, new(0, ground + 5), Metres(low), HorizontalAlignment.Left, Left - 6, Letters, Ui.Ink);
        if (pointed is not { } at || profile.PartAt(at) is not { } here)
        {
            DrawString(Ui.Narrow, new(Left, Size.Y - 4), "Point at the graph to see that place on the map", HorizontalAlignment.Left, -1, Letters, new(Ui.Ink, 0.7f));
            return;
        }
        double height = here.HeightMm(at) / 1000;
        DrawLine(new(X(at), Top - 6), new(X(at), ground), Ui.Ink, 1);
        DrawCircle(new(X(at), Y(height)), 6, Ui.Ink, true, -1, true);
        DrawCircle(new(X(at), Y(height)), 3.5f, Ui.Paper, true, -1, true);
        string slope = Math.Abs(here.Slope) < BuildOverlay.Level ? "level" : FormattableString.Invariant($"{Math.Abs(here.Slope):F1}% {(here.Slope > 0 ? "uphill" : "downhill")}");
        DrawString(Ui.Narrow, new(Left, Size.Y - 4), FormattableString.Invariant($"After {at / 1e6:F2} km, {height:F0} m high, {slope}"), HorizontalAlignment.Left, -1, Letters, Ui.Ink);

        static string Metres(double metres) => $"{metres:F0} m";

        // Centred, but never beyond the edges. Left out where other words stand.
        void Write(float middle, float y, string text, Color color)
        {
            float wide = Ui.Narrow.GetStringSize(text, HorizontalAlignment.Left, -1, Letters).X;
            float x = Mathf.Clamp(middle - wide / 2, 0, Mathf.Max(0, Size.X - wide));
            var box = new Rect2(x - 2, y - Letters + 2, wide + 4, Letters);
            if (written.Any(w => w.Intersects(box))) return;
            written.Add(box);
            DrawString(Ui.Narrow, new(x, y), text, HorizontalAlignment.Left, -1, Letters, color);
        }
    }
}

// A ring around the place on the map that the player points at in the graph of a route.
internal partial class RouteMark : Node2D
{
    private Vector2? at;

    public void Display(Camera3D camera, Railway railway, TrackPoint? point)
    {
        Vector2? now = null;
        if (point is { } p && p.Track < railway.Tracks.Length)
        {
            var pose = railway.PoseAt(p);
            var place = new Vector3((float)pose.X, railway.HeightMm(p) / 1000f + 0.55f, (float)pose.Y);
            if (!camera.IsPositionBehind(place)) now = camera.UnprojectPosition(place);
        }
        if (now == at) return;
        at = now;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (at is not { } middle) return;
        DrawArc(middle, 15, 0, Mathf.Tau, 40, Ui.Ink, 8, true);
        DrawArc(middle, 15, 0, Mathf.Tau, 40, Ui.Lit, 4, true);
        DrawCircle(middle, 3.5f, Ui.Ink, true, -1, true);
    }
}
