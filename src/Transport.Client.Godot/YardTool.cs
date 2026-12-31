using Godot;
using System;
using Transport.Simulation;

// The tool that places and removes freight yards.
internal sealed class YardTool(Func<Railway> current, BuildOverlay overlay, Camera3D camera, Func<string[], bool> apply) : ITool
{
    private Railway Railway => current();
    private bool Full => Railway.Rules.Industry;

    public Tool Kind => Tool.Yards;

    public string Show(BuildPoint point, Vector2 pixel)
    {
        overlay.Borders(Railway);
        overlay.Reach(Railway);
        if (Railway.YardAt(point) is { } near)
        {
            overlay.Outline(near);
            overlay.ShowProposal(camera, Railway, null, null, pixel, true, false);
            return $"Freight yard {near.Id}   /   Click to remove it";
        }
        var plan = Railway.PreviewYard(point);
        bool allowed = plan.Error == null;
        if (Full && plan.Price > 0) overlay.Tag(($"{plan.Price}", Railway.Energy >= plan.Price));
        overlay.Outline(plan.Yard, allowed);
        overlay.Floors(Railway.Map, allowed ? plan.Served : []);
        overlay.ShowProposal(camera, Railway, null, null, pixel, allowed, false);
        if (plan.Yard is not { } yard)
            return "Point beside track. The goods lie on the side of the pointer. On the ground of a place trains load there. Elsewhere it is a storage";
        if (plan.Error is { } error) return error;
        string tracks = plan.Served.Length switch
        {
            0 => plan.Unserved.IsEmpty ? "No track runs through it yet" : $"Trains cannot stop yet. {plan.Unserved[0].Problem}",
            1 => "Trains stop on 1 track",
            var n => $"Trains stop on {n} tracks"
        };
        string use = plan.Place != null ? $"Serves the {plan.Place.Kind.Title().ToLowerInvariant()}"
            : !Full ? "Stores goods"
            : Railway.InRange(yard) ? "Storage that the city takes goods from" : "Storage, too far away for the city";
        return $"{use}   /   {tracks}   /   Click to place";
    }

    public void Press(BuildPoint point, Vector2 pixel) =>
        apply(Railway.YardAt(point) is { } near ? ["yard", "remove", $"{near.Id}"] : ["yard", "add", $"{point.X}", $"{point.Y}"]);
}
