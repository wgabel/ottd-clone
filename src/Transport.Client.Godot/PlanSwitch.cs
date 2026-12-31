using Godot;
using System;

// Moves between the usual view and the plan view. That one shows the railway as a flat drawing from straight above, always the same way
// round as the small map.
internal sealed class PlanSwitch(WorldCamera camera, Pointing pointing)
{
    public const float Seconds = 0.5f;

    // Whether the player wants the plan view, and whether the drawing shows. It does as long as the camera is not back.
    public bool Chosen { get; private set; }
    public bool Shown => Chosen || swing > 0;
    // Whether the usual view has perspective. The plan view has none, so it comes back afterwards.
    public bool Perspective => camera.Perspective || later;
    // From 0 in the usual view to 1.
    private float swing;
    private bool later;

    // The drawing begins or ends.
    public event Action<bool>? Drawn;

    public void Toggle()
    {
        Chosen = !Chosen;
        if (!Chosen) return;
        if (camera.Perspective) { camera.TogglePerspective(pointing.Middle); later = true; }
        Draw(true);
    }

    public void TogglePerspective()
    {
        if (Shown) later = !later; else camera.TogglePerspective(pointing.Middle);
    }

    // Moves the camera a little further. The land in the middle of the picture stays there.
    public void Advance(double seconds)
    {
        float goal = Chosen ? 1 : 0;
        if (swing == goal) return;
        var at = pointing.Middle;
        swing = Mathf.MoveToward(swing, goal, (float)seconds / Seconds);
        camera.Raise(Mathf.SmoothStep(0, 1, swing), at);
        if (Shown) return;
        Draw(false);
        if (!later) return;
        later = false;
        camera.TogglePerspective(pointing.Middle);
    }

    private void Draw(bool on)
    {
        Drawn?.Invoke(on);
        camera.Position();
    }
}
