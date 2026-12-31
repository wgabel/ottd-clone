using Godot;
using System;
using System.Linq;
using Transport.Simulation;

// The tool that places and removes depots.
internal sealed class DepotTool(Func<Railway> current, BuildOverlay overlay, Camera3D camera, Func<string[], bool> apply) : ITool
{
    private Railway Railway => current();

    public Tool Kind => Tool.Depots;

    public string Show(BuildPoint point, Vector2 pixel)
    {
        overlay.Mark(Railway.FreeEnds.Select(e => Scenery.On(Railway, e)));
        if (Railway.DepotNear(point) is { } near)
        {
            overlay.ShowProposal(camera, Railway, Scenery.On(Railway, near.At), null, pixel, true, true);
            return $"Depot {near.Id}   /   Click to remove it";
        }
        var (at, error) = Railway.PreviewDepot(point);
        overlay.ShowProposal(camera, Railway, at is { } p ? Scenery.On(Railway, p) : null, null, pixel, error == null, false);
        if (at != null) return error ?? "Click to place a depot";
        return Railway.OpenEnds.Any() ? "Click an open end of track, marked with a ring" : "Lay track first. A depot stands at an open end";
    }

    public void Press(BuildPoint point, Vector2 pixel) =>
        apply(Railway.DepotNear(point) is { } near ? ["depot", "remove", $"{near.Id}"] : ["depot", "add", $"{point.X}", $"{point.Y}"]);
}
