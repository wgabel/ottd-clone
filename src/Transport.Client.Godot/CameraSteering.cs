using Godot;

// Moves the camera the way the player drags, turns and zooms. Land below the pointer stays below it.
internal sealed class CameraSteering
{
    private readonly WorldCamera camera;
    private readonly Pointing pointing;
    private readonly ShownLand land;
    private readonly PlanSwitch plan;
    // How high the land is that the player drags.
    private float grabbed;
    // The land that stays in the middle while the player turns the camera.
    private Vector2? pivot;

    public CameraSteering(WorldCamera camera, Pointing pointing, ShownLand land, PlanSwitch plan)
    {
        (this.camera, this.pointing, this.land, this.plan) = (camera, pointing, land, plan);
        camera.Centred += Release;
    }

    public void Release() => pivot = null;

    // The player begins to drag here.
    public void Grab(Vector2 pixel)
    {
        if (camera.Perspective && pointing.OnLand(pixel) is var at) grabbed = land.HeightAt(at.X, at.Y);
    }

    public void Drag(Vector2 from, Vector2 to)
    {
        pivot = null;
        camera.Shift(pointing.Ground(from, grabbed) - pointing.Ground(to, grabbed));
    }

    // The width of the window is half a turn.
    public void DragAround(Vector2 from, Vector2 to)
    {
        var way = (to - from) * (Mathf.Pi / camera.Node.GetViewport().GetVisibleRect().Size.X);
        var at = pivot ?? pointing.Middle;
        Turn(-way.X, way.Y, at);
        pivot = at;
    }

    public void Turn(float turn) => Turn(turn, 0, pointing.Middle);

    // The plan view does not turn.
    private void Turn(float turn, float raise, Vector2 at)
    {
        if (!plan.Chosen) camera.Turn(turn, raise, at);
    }

    // The angle changes with the zoom, so the land below the pointer is held and not the plain below that.
    public void Zoom(Vector2 pixel, bool closer)
    {
        float next = camera.Allowed(camera.Zoom * (closer ? 0.88f : 1 / 0.88f));
        if (next == camera.Zoom) return;
        var at = pointing.OnLand(pixel);
        float height = land.HeightAt(at.X, at.Y);
        var before = pointing.Ground(pixel, height);
        if (camera.Perspective) camera.Approach(pointing.Middle);
        camera.ZoomTo(next);
        pivot = null;
        camera.Shift(before - pointing.Ground(pixel, height));
    }
}
