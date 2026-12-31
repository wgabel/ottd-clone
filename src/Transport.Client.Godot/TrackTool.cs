using Godot;
using System;
using Transport.Simulation;

// The tool that lays track.
internal sealed class TrackTool(BegunTrack piece, TrackPreview preview, TrackOrders orders, Func<Railway> current) : ITool
{
    public Tool Kind => Tool.Track;

    public string Show(BuildPoint point, Vector2 pixel) => preview.Show(point, pixel);
    public void Press(BuildPoint point, Vector2 pixel) => orders.Click(point);

    public bool Raise(int step)
    {
        if (!piece.Raises) return false;
        piece.Raise(step, current().Rules.MaxDigging);
        return true;
    }

    public string? Undoes => piece.Corner != null ? "goes back one step" : piece.From != null ? "cancels this piece" : null;

    // First the corner of a curve, then the whole piece.
    public bool Back()
    {
        if (piece.From == null && piece.Corner == null) return false;
        if (piece.Corner != null) piece.Turn(null); else piece.Forget();
        return true;
    }

    // The height stays until the player puts the tool down.
    public void Forget() => piece.Forget();
    public void Clear() => piece.Clear();
}
