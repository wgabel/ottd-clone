using Godot;
using System;
using Transport.Simulation;

// The tool that places, turns and removes signals.
internal sealed class SignalTool(Func<Railway> current, BuildOverlay overlay, Camera3D camera, Func<string[], bool> apply) : ITool
{
    private Railway Railway => current();

    public Tool Kind => Tool.Signals;
    // Whether new signals are path signals.
    public bool Paths { get; set; }

    public string Show(BuildPoint point, Vector2 pixel)
    {
        int near = Railway.SignalNear(point);
        if (near >= 0)
        {
            var signal = Railway.Signals[near];
            overlay.ShowProposal(camera, Railway, Scenery.On(Railway, signal.At), null, pixel, true, true);
            return (signal.Way, signal.Kind) switch
            {
                (SignalWay.Forward, SignalKind.Path) => "Path signal   /   Click to turn it round",
                (_, SignalKind.Path) => "Path signal   /   Click to make it one-way",
                (SignalWay.Forward, SignalKind.OneWayPath) => "One-way path signal   /   Click to turn it round",
                (_, SignalKind.OneWayPath) => "One-way path signal   /   Click to remove it",
                (SignalWay.Both, _) => "Two-way signal   /   Click to make it one-way",
                (SignalWay.Forward, _) => "One-way signal   /   Click to turn it round",
                _ => "One-way signal   /   Click to remove it"
            };
        }
        var (at, error) = Railway.PreviewSignal(point);
        overlay.ShowProposal(camera, Railway, at is { } p ? Scenery.On(Railway, p) : null, null, pixel, error == null, false);
        return at == null ? "Point at track" : error ?? (Paths ? "Click to place a path signal" : "Click to place a signal");
    }

    // Each click on a signal moves it on to the next kind. The last one removes it.
    public void Press(BuildPoint point, Vector2 pixel)
    {
        int near = Railway.SignalNear(point);
        // A path signal needs a side. The first click takes the direction in which the track was built.
        if (near < 0 && Paths && Railway.PreviewSignal(point).At is { } at)
        {
            var pose = Railway.PoseAt(at);
            apply(["signal", "add", $"{point.X}", $"{point.Y}", "--path", "--towards",
                $"{(int)Math.Round(pose.X + 100 * Math.Cos(pose.Angle))}", $"{(int)Math.Round(pose.Y + 100 * Math.Sin(pose.Angle))}"]);
            return;
        }
        string action = near < 0 ? "add" : Railway.Signals[near] is { Way: SignalWay.Backward, Kind: not SignalKind.Path } ? "remove" : "turn";
        apply(["signal", action, $"{point.X}", $"{point.Y}"]);
    }
}
