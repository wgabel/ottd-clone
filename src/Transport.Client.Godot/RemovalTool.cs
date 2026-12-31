using Godot;
using System;
using System.Collections.Immutable;
using System.Linq;
using Transport.Simulation;

// The tool that removes track. A click takes a part and a drag a stretch.
internal sealed class RemovalTool(Func<Railway> current, BuildOverlay overlay, Camera3D camera, Func<string[], bool> apply) : ITool
{
    private Railway Railway => current();
    // Where the left button went down.
    private (BuildPoint From, Vector2 Pixel)? cut;

    public Tool Kind => Tool.Remove;
    public bool Works => cut != null;
    public string? Undoes => cut != null ? "cancels this piece" : null;

    public string Show(BuildPoint point, Vector2 pixel)
    {
        var from = Dragged(pixel);
        var gone = from is { } begun ? Railway.PreviewRemoval(begun, point) : Railway.PreviewRemoval(point);
        var parts = gone.Parts.Select(p => Scenery.Of(Railway.Tracks[p.Track].Part(p.FromMm, p.ToMm))).ToImmutableArray();
        var place = from is { } start ? Railway.Locate(start) : gone.Parts.IsEmpty ? null : new TrackPoint(gone.Parts[0].Track, gone.Parts[0].FromMm);
        overlay.ShowTracks(camera, Railway, place is { } at ? Scenery.On(Railway, at) : null, parts, pixel, gone.Error == null, false);
        if (parts.IsEmpty && from == null) return "Point at track";
        if (gone.Error is { } error) return error;
        string signals = gone.Signals.Length switch { 0 => "", 1 => " and 1 signal", var n => $" and {n} signals" };
        string length = $"{gone.LengthMm / 1000.0:F1} m of track{signals}";
        return from != null ? $"Release to remove {length}" : $"Click to remove {length}, or drag along it to choose a stretch";
    }

    public void Press(BuildPoint point, Vector2 pixel) => cut = (point, pixel);

    public void Release(BuildPoint point, Vector2 pixel)
    {
        if (cut is not { From: var from }) return;
        string[] end = Dragged(pixel) != null ? [$"{point.X}", $"{point.Y}"] : [];
        cut = null;
        apply(["track", "remove", $"{from.X}", $"{from.Y}", .. end]);
    }

    public bool Back()
    {
        bool begun = cut != null;
        cut = null;
        return begun;
    }

    public void Forget() => cut = null;

    // Where the stretch began, or null if the pointer has not moved far enough for one.
    private BuildPoint? Dragged(Vector2 pixel) => cut is { } start && start.Pixel.DistanceTo(pixel) >= Pointing.DragFrom ? start.From : null;
}
