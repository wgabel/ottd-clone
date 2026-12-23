using Godot;
using Transport.Simulation;
using Transport.World;

// A screen-space guide remains visible over trees. Only the simulation approves placement.
public partial class BuildOverlay : Node2D
{
    private Camera3D camera = null!;
    private RailPose start;
    private RailPath? path;
    private Vector2 cursor;
    private bool valid, snapped;

    public void ShowProposal(Camera3D view, RailPose anchor, RailPath? candidate,
        Vector2 mouse, bool allowed, bool attached)
    {
        camera = view;
        start = anchor;
        path = candidate;
        cursor = mouse;
        valid = allowed;
        snapped = attached;
        Show();
        QueueRedraw();
    }

    private Vector2 Screen(RailPose p) =>
        camera.UnprojectPosition(new Vector3((float)p.X, 0, (float)p.Y));

    public override void _Draw()
    {
        if (camera == null) return;
        Color ink = new("112536"), line = new(valid ? "51ffe2" : "ff6550");
        var origin = Screen(start);
        var end = cursor;
        if (path != null)
        {
            int steps = (int)(path.LengthMm / 1000) + 1;
            var points = new Vector2[steps + 1];
            for (int i = 0; i <= steps; i++)
                points[i] = Screen(path.PointAt(path.LengthMm * i / steps));
            DrawPolyline(points, ink, 8, true);
            DrawPolyline(points, line, 4, true);
            end = points[^1];
        }
        else if (!valid) DrawDashedLine(origin, end, line, 3, 7);
        DrawCircle(origin, 9, ink);
        DrawCircle(origin, 6, snapped ? new Color("ffce56") : line);
        if (snapped) DrawArc(origin, 12, 0, Mathf.Tau, 32, ink, 2, true);
        if (path != null || !valid)
        {
            DrawCircle(end, 8, ink);
            DrawCircle(end, 5, line);
        }
    }
}
