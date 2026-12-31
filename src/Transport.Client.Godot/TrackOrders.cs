using System;
using Transport.Simulation;
using Transport.World;

// Turns clicks into orders for new track. Apply sends an order and says whether the game took it.
internal sealed class TrackOrders(BegunTrack piece, Func<Railway> current, Func<string[], bool> apply)
{
    private Railway Railway => current();
    private string[] Grid => piece.Snapping ? ["--grid"] : [];
    private string[] Follow => piece.Following ? ["--follow"] : [];

    public void Click(BuildPoint point)
    {
        point = piece.Raised(point);
        if (piece.Way == Laying.Free && piece.Snapping) point = Railway.OnGrid(point);
        if (piece.From is not { } from) { piece.Begin(point); return; }
        switch (piece.Way)
        {
            case Laying.Free: LayFree(from, point); break;
            case Laying.Beside:
                if (apply(["track", "beside", .. Place(from), .. Place(point)])) piece.Forget();
                break;
            case Laying.Circle:
                if (apply(["track", "circle", .. Place(from), .. Place(point), .. Grid])) piece.Forget();
                break;
            case Laying.Loop: LayLoop(from, point); break;
            default: LayGuided(from, point); break;
        }
    }

    private void LayFree(BuildPoint from, BuildPoint to)
    {
        // On the grid the end can lie a few metres from the pointer.
        var last = Railway.Preview(from, to, piece.Snapping, piece.Following).Path is { } laid ? laid.PointAt(laid.LengthMm) : new(to.X, to.Y, 0);
        if (apply(["track", "build", .. Place(from), .. Place(to), .. Heights(from, to), .. Grid, .. Follow])) piece.Begin(Laid(last));
    }

    private void LayLoop(BuildPoint from, BuildPoint point)
    {
        if (piece.Corner is not { } other) { piece.Turn(point); return; }
        if (apply(["track", "loop", .. Place(from), .. Place(other), $"{Railway.LoopWidth(from, other, point)}"])) piece.Forget();
    }

    private void LayGuided(BuildPoint from, BuildPoint to)
    {
        if (piece.Way == Laying.Curved && piece.Corner == null) { piece.Turn(to); return; }
        var end = piece.Guided(Railway, from, to).Path is { } path ? path.PointAt(path.LengthMm) : new(0, 0, 0);
        string[] kind = piece.Twice ? ["double"] : [];
        string[] order = piece.Corner is { } corner ? ["curve", .. Place(from), .. Place(corner), .. Place(to)] : ["straight", .. Place(from), .. Place(to)];
        if (!apply(["track", .. kind, .. order, .. Heights(from, to), .. Grid, .. Follow])) return;
        piece.Begin(Laid(end));
        piece.Turn(null);
    }

    // The next piece goes on from the rails where this one ends, whether their height was chosen or that of other track.
    private BuildPoint Laid(RailPose end)
    {
        var next = new BuildPoint((int)Math.Round(end.X), (int)Math.Round(end.Y));
        return next with { Up = (int)Math.Round((Railway.Tracks[^1].EndHeightMm - Railway.Land.HeightMm(next.X, next.Y)) / 1000d) };
    }

    private static string[] Place(BuildPoint point) => [$"{point.X}", $"{point.Y}"];

    private static string[] Heights(BuildPoint from, BuildPoint to) =>
        [.. from.Up != 0 ? new[] { "--start-height", $"{from.Up}" } : [], .. to.Up != 0 ? new[] { "--height", $"{to.Up}" } : []];
}
