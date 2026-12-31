using Godot;
using System;
using Transport.Simulation;

// How wide the brush for land is, in metres. All tools for land share it.
internal sealed class BrushWidth
{
    public int Metres { get; set; } = Railway.UsualBrush;
    public void Step(int step) =>
        Metres = Railway.BrushSizes[Math.Clamp(Railway.BrushSizes.IndexOf(Metres) + step, 0, Railway.BrushSizes.Length - 1)];
}

// A tool that shapes the land with a brush, for as long as the left button is down.
internal sealed class BrushTool(Tool kind, LandBrush brush, BrushWidth width, Func<Railway> current, BuildOverlay overlay, Camera3D camera,
    Pointing pointing, Notices notices, Func<string[], bool> apply) : ITool
{
    // Seconds between two steps.
    private const double Pause = 0.5;
    private Railway Railway => current();
    // The seconds since the last step, or null while the button is up.
    private double? stroke;

    public Tool Kind => kind;
    public bool Works => stroke != null;

    public string Show(BuildPoint point, Vector2 pixel)
    {
        overlay.Borders(Railway);
        var plan = Railway.PreviewBrush(brush, point, width.Metres);
        overlay.Brush(Railway, point, width.Metres, plan.Valid);
        if (Railway.Rules.Industry && plan.WorthMm != 0)
            overlay.Tag(($"{(plan.WorthMm > 0 ? "+" : "\u2212")}{Railway.TrackUseOf(Math.Abs(plan.WorthMm)):0.000} a day", true));
        overlay.ShowProposal(camera, Railway, null, null, pixel, plan.Valid, false);
        double height = Railway.Land.At(point.X, point.Y).Height, shift = height - Railway.Natural.At(point.X, point.Y).Height;
        string moved = Math.Abs(shift) < 0.05 ? "" : $", {Math.Abs(shift):F1} m {(shift > 0 ? "above" : "below")} the natural land";
        string action = brush switch { LandBrush.Higher => "raise", LandBrush.Lower => "lower", _ => "smooth" };
        return $"{height:F1} m high{moved}   /   {plan.Error ?? $"Hold the left button to {action} the land"}";
    }

    public void Press(BuildPoint point, Vector2 pixel)
    {
        stroke = 0;
        Step(point);
    }

    public void Release(BuildPoint point, Vector2 pixel) => stroke = null;
    public void Clear() => stroke = null;

    // The pointer may rest or move. Above a panel the brush waits.
    public bool Elapse(double seconds)
    {
        if (stroke is not { } since) return false;
        if (!Input.IsMouseButtonPressed(MouseButton.Left)) { stroke = null; return false; }
        stroke = since + seconds;
        var screen = camera.GetViewport();
        if (stroke < Pause || screen.GuiGetHoveredControl() != null) return false;
        stroke = 0;
        Step(pointing.At(screen.GetMousePosition()));
        return true;
    }

    // The stroke goes on over land that cannot move.
    private void Step(BuildPoint point)
    {
        if (apply(["land", $"{brush}".ToLowerInvariant(), $"{point.X}", $"{point.Y}", $"{width.Metres}"])) notices.Clear();
    }
}
