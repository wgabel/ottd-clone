using Godot;
using System;
using System.Linq;

// Every window, menu and message of the interface. It has an optional title, fits its content, scrolls when it is
// too tall and fades in. It either
// stands where Ui.Pin puts it, or slides out of the button that it belongs to. Only one window hangs on a button at
// a time. Fill Body to use it.
internal partial class PopupWindow : PanelContainer
{
    private const string Hanging = "hanging windows";
    private const int Gap = 14, Slide = 12;
    private readonly bool closable;
    private readonly HBoxContainer head = new();
    private readonly Label title = Ui.Label("", Ui.TitleSize);
    private readonly ScrollContainer scroll = new() { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
    private Control? host;
    private bool above;
    // Grows from 0 to 1 while the window opens.
    private float shown = 1;
    private Tween? opening;
    public VBoxContainer Body { get; } = new();
    // By the player or by the game.
    public event Action? Closed;

    public PopupWindow(string name = "", bool closable = true)
    {
        this.closable = closable;
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddThemeConstantOverride("separation", 16);
        head.AddChild(title);
        if (closable) head.AddChild(new IconButton(Picture.Close, "Close (Esc)", Close, Shape.Round, 28));
        Body.AddThemeConstantOverride("separation", 8);
        Body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(Body);
        var all = new VBoxContainer();
        all.AddThemeConstantOverride("separation", 8);
        all.AddChild(head);
        all.AddChild(scroll);
        AddChild(all);
        Title = name;
        Visible = false;
        // The wheel must not zoom the map behind the window.
        MouseForcePassScrollEvents = false;
    }

    public string Title
    {
        set
        {
            if (title.Text != value) title.Text = value;
            head.Visible = closable || value != "";
        }
    }

    public void Open()
    {
        if (Visible) return;
        Show();
        opening?.Kill();
        opening = CreateTween();
        opening.TweenMethod(Callable.From<float>(Appear), 0f, 1f, 0.14).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        Appear(0);
    }

    // Slides out of a button, upwards or downwards.
    public void OpenAt(Control button, bool upwards)
    {
        if (Visible && host == button) return;
        foreach (var other in GetTree().GetNodesInGroup(Hanging).OfType<PopupWindow>()) if (other != this) other.Close();
        (host, above) = (button, upwards);
        AddToGroup(Hanging);
        Open();
        Place();
    }

    public void Toggle(Control button, bool upwards)
    {
        if (Visible && host == button) Close(); else OpenAt(button, upwards);
    }

    public void Close()
    {
        if (!Visible) return;
        Hide();
        if (host != null) RemoveFromGroup(Hanging);
        host = null;
        Closed?.Invoke();
    }

    // Closes what hangs on buttons, or only the menus, which have no button to close them. Returns whether there was any.
    public static bool Dismiss(SceneTree tree, bool menusOnly = false)
    {
        PopupWindow[] open = [.. tree.GetNodesInGroup(Hanging).OfType<PopupWindow>().Where(w => !menusOnly || !w.closable)];
        foreach (var window in open) window.Close();
        return open.Length > 0;
    }

    public static bool HangsOn(Control button) => button.GetTree().GetNodesInGroup(Hanging).OfType<PopupWindow>().Any(w => w.host == button);

    // The most height for the body. A window leaves room for the bar at the top, its own title and the edges.
    protected virtual float Tallest => GetViewport().GetVisibleRect().Size.Y - TopBar.Tall - 2 * Ui.Margin - 60;

    private void Fit()
    {
        var size = new Vector2(0, Mathf.Min(Tallest, Body.GetCombinedMinimumSize().Y));
        if (scroll.CustomMinimumSize != size) scroll.CustomMinimumSize = size;
    }

    private void Appear(float share)
    {
        shown = share;
        Modulate = new(1, 1, 1, share);
        Place();
    }

    // The button can move and the content can change its size, so the place is found again for every frame.
    private void Place()
    {
        Fit();
        if (host == null) return;
        // What was moved keeps its size, so it has to be told to shrink.
        if (Size != GetCombinedMinimumSize()) ResetSize();
        var at = host.GetGlobalRect();
        var screen = GetViewport().GetVisibleRect().Size;
        float x = Mathf.Clamp(at.GetCenter().X - Size.X / 2, 8, Mathf.Max(8, screen.X - 8 - Size.X)), late = (1 - shown) * Slide;
        GlobalPosition = new(x, above ? at.Position.Y - Gap - Size.Y + late : at.End.Y + Gap - late);
    }

    public override void _Process(double delta) { if (Visible) Place(); }
}

// A vertical list of small buttons that slides out of a larger one. A click on the land closes it.
internal partial class SlideMenu : PopupWindow
{
    protected override float Tallest => 340;

    public SlideMenu() : base(closable: false)
    {
        AddThemeStyleboxOverride("panel", Ui.Box(Ui.Panel, 6, 6, 8, Ui.Line));
        Body.AddThemeConstantOverride("separation", 2);
    }

    // The menu closes after a click, unless it stays for the next one.
    public IconButton Add(Picture picture, string text, string key, string hint, Action action, bool stays = false)
    {
        var row = new IconButton(picture, hint, () => { if (!stays) Close(); action(); }, Shape.Row, 34, text, key);
        Body.AddChild(row);
        return row;
    }

    public void Note(string text) => Body.AddChild(Ui.Label(text, 0, Ui.Quiet));

    public void Clear() { foreach (var child in Body.GetChildren()) { Body.RemoveChild(child); child.QueueFree(); } }
}
