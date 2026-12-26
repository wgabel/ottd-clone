using Godot;

// Frames per second and the time the processor and the graphics card need for one frame. Sits above the playback buttons.
internal partial class FrameMeter : PanelContainer
{
    private readonly Label text = new() { Text = "– FPS" };
    private double since;
    private int frames;

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", GameBar.Panel("142638ed", 10, 5, 6));
        AddChild(text);
        SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, LayoutPresetMode.Minsize, 18);
        GrowVertical = GrowDirection.Begin;
        OffsetTop -= 60;
        OffsetBottom -= 60;
        MouseFilter = MouseFilterEnum.Ignore;
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
    }

    // Makes room for the choices of the track tool.
    private bool raised;
    public void Raise(bool up)
    {
        if (up == raised) return;
        raised = up;
        OffsetTop += up ? -64 : 64;
        OffsetBottom += up ? -64 : 64;
    }

    public override void _Process(double delta)
    {
        since += delta;
        frames++;
        if (since < 0.5) return;
        var view = GetViewport().GetViewportRid();
        // The rate is capped by the screen. The last number shows how much time the graphics card has left.
        text.Text = $"{frames / since:F0} FPS   {since * 1000 / frames:F1} ms   GPU {RenderingServer.ViewportGetMeasuredRenderTimeGpu(view):F1} ms";
        (since, frames) = (0, 0);
    }
}
