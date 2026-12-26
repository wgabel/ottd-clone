using Godot;

// Frames per second and the time the processor and the graphics card need for one frame. Sits in the lower left corner.
internal partial class FrameMeter : PanelContainer
{
    private readonly Label text = new() { Text = "– FPS" };
    private double since;
    private int frames;

    public override void _Ready()
    {
        AddThemeStyleboxOverride("panel", Ui.Mist(new(Ui.Panel, 0.6f), 40, 4, 0));
        text.AddThemeFontSizeOverride("font_size", 14);
        AddChild(text);
        Ui.Pin(this, LayoutPreset.BottomLeft, 12);
        MouseFilter = MouseFilterEnum.Ignore;
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), true);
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
