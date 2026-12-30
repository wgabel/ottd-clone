using Godot;
using System;
using System.Linq;

// Every window, menu and message of the interface. It fits its content, scrolls when it is too tall and fades in.
// A window is paper that fades into the land, with an optional picture at the left. All windows that the player can
// close open at the same place, one at a time. A dark one hangs on a button of a bar. Fill Body to use it.
internal partial class PopupWindow : PanelContainer
{
    private const string Hanging = "hanging menus", Windows = "windows";
    private const int Gap = 14, Slide = 12, Left = 66, Top = 30, Wide = 300;
    private readonly bool closable, dark;
    private readonly HBoxContainer head = new();
    private readonly Label title = Ui.Label(Ui.Heading, ""), subtitle = Ui.Label(Ui.Kind, "");
    private readonly ColorRect rule = Ui.Rule();
    private readonly TextureRect picture = new()
    {
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, SizeFlagsVertical = SizeFlags.ShrinkBegin, MouseFilter = MouseFilterEnum.Ignore, Visible = false
    };
    private readonly ScrollContainer scroll = new() { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
    private string shownPicture = "";
    private Control? host;
    private bool above;
    // Grows from 0 to 1 while the window opens.
    private float shown = 1;
    private Tween? opening;
    public VBoxContainer Body { get; } = new();
    // By the player or by the game.
    public event Action? Closed;

    public PopupWindow(string name = "", bool closable = true, bool dark = false)
    {
        (this.closable, this.dark) = (closable, dark);
        Theme = dark ? Ui.Theme : Ui.PaperTheme;
        var mist = dark ? Ui.Mist(Ui.Panel, 60, 10, 8) : Ui.Mist(Ui.Paper, 110, 10, 2);
        // The last line keeps away from where the paper gets thin.
        if (!dark) mist.ContentMarginBottom = 20;
        AddThemeStyleboxOverride("panel", mist);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddThemeConstantOverride("separation", 16);
        head.AddChild(title);
        if (closable) head.AddChild(new IconButton(Picture.Close, "Close (Esc)", Close, Shape.Round, 28) { SizeFlagsVertical = SizeFlags.ShrinkCenter });
        Body.AddThemeConstantOverride("separation", 8);
        Body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(Body);
        var words = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        words.AddThemeConstantOverride("separation", 6);
        foreach (var part in new Control[] { head, rule, subtitle, scroll }) words.AddChild(part);
        var all = new HBoxContainer();
        all.AddThemeConstantOverride("separation", 18);
        all.AddChild(picture);
        all.AddChild(words);
        AddChild(all);
        (Title, Subtitle, Visible) = (name, "", false);
        // The wheel must not zoom the map behind the window.
        MouseForcePassScrollEvents = false;
        if (closable) Ui.Pin(this, LayoutPreset.TopLeft, Left, TopBar.Tall + Top - Left);
    }

    public string Title
    {
        set
        {
            if (title.Text != value) title.Text = value;
            head.Visible = rule.Visible = closable || value != "";
        }
    }

    public string Subtitle
    {
        set
        {
            if (subtitle.Text != value) subtitle.Text = value;
            subtitle.Visible = value != "";
        }
    }

    // The name of a file in the folder of pictures. These are placeholders until every place has its own.
    public string Image
    {
        set
        {
            if (shownPicture == value) return;
            shownPicture = value;
            picture.Texture = Ui.Image(value);
            var size = picture.Texture.GetSize();
            (picture.CustomMinimumSize, picture.Visible) = (new(Wide, Wide * size.Y / size.X), true);
        }
    }

    public void Open()
    {
        if (Visible) return;
        if (closable)
        {
            foreach (var other in GetTree().GetNodesInGroup(Windows).OfType<PopupWindow>()) other.Close();
            AddToGroup(Windows);
        }
        Show();
        opening?.Kill();
        opening = CreateTween();
        opening.TweenMethod(Callable.From<float>(Appear), 0f, 1f, 0.14).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        Appear(0);
    }

    public void Toggle() { if (Visible) Close(); else Open(); }

    // Slides out of a button, upwards or downwards.
    public void OpenAt(Control button, bool upwards)
    {
        if (Visible && host == button) return;
        foreach (var other in GetTree().GetNodesInGroup(Hanging).OfType<PopupWindow>()) if (other != this) other.Close();
        (host, above) = (button, upwards);
        AddToGroup(Hanging);
        ZIndex = 5;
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
        foreach (string group in new[] { Hanging, Windows }) if (IsInGroup(group)) RemoveFromGroup(group);
        host = null;
        Closed?.Invoke();
    }

    // Closes what hangs on buttons, and the window too unless only menus are asked for. Returns whether there was any.
    public static bool Dismiss(SceneTree tree, bool menusOnly = false)
    {
        PopupWindow[] open = [.. tree.GetNodesInGroup(Hanging).Concat(menusOnly ? [] : tree.GetNodesInGroup(Windows)).OfType<PopupWindow>()];
        foreach (var window in open) window.Close();
        return open.Length > 0;
    }

    public static bool HangsOn(Control button) => button.GetTree().GetNodesInGroup(Hanging).OfType<PopupWindow>().Any(w => w.host == button);

    // A window makes room while the player chooses something on the map behind it.
    protected bool ShowsPicture { set => picture.Visible = value && shownPicture != ""; }

    // The most height for the body. A window ends above the bar at the bottom.
    protected virtual float Tallest => GetViewport().GetVisibleRect().Size.Y - TopBar.Tall - Top - 90 - GameBar.Tall;
    // Where a menu stands when it hangs on a button and this is its size.
    protected virtual Vector2 PlaceAt(Rect2 button, Vector2 screen, bool upwards) =>
        new(Mathf.Clamp(button.GetCenter().X - Size.X / 2, 8, Mathf.Max(8, screen.X - 8 - Size.X)), upwards ? button.Position.Y - Gap - Size.Y : button.End.Y + Gap);

    private void Fit()
    {
        var size = new Vector2(0, Mathf.Min(Tallest, Body.GetCombinedMinimumSize().Y));
        if (scroll.CustomMinimumSize != size) scroll.CustomMinimumSize = size;
        // What was moved keeps its size, so it has to be told to shrink.
        if (Size != GetCombinedMinimumSize()) ResetSize();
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
        float late = (1 - shown) * Slide;
        GlobalPosition = PlaceAt(host.GetGlobalRect(), GetViewport().GetVisibleRect().Size, above) + new Vector2(0, above ? late : -late);
    }

    public override void _Process(double delta) { if (Visible) Place(); }
}

// A list of small buttons that slides out of a larger one. It is vertical, or one row of pictures if it is flat. A click on the land closes it.
internal partial class SlideMenu : PopupWindow
{
    protected override float Tallest => Mathf.Min(400, base.Tallest);
    private readonly HBoxContainer? flat;
    public bool Flat => flat != null;

    // A flat menu hides as little of the map as possible, because it stays open while the player builds.
    public SlideMenu(bool wide = false) : base(closable: false, dark: true)
    {
        Body.AddThemeConstantOverride("separation", 0);
        if (!wide) return;
        AddThemeStyleboxOverride("panel", Ui.Mist(Ui.Panel, 16, 4, 4));
        flat = new();
        flat.AddThemeConstantOverride("separation", 0);
        Body.AddChild(flat);
    }

    // A flat menu stands above the middle of the bar. Beside its button it could cover the text at the lower left.
    protected override Vector2 PlaceAt(Rect2 button, Vector2 screen, bool upwards)
    {
        var place = base.PlaceAt(button, screen, upwards);
        return Flat ? place with { X = Mathf.Max(8, (screen.X - Size.X) / 2) } : place;
    }

    // The menu closes after a click, unless it stays for the next one. Inset moves a row to the right, below the one that it belongs to.
    public IconButton Add(Picture picture, string text, string key, string hint, Action action, bool stays = false, int inset = 0)
    {
        var row = new IconButton(picture, hint, () => { if (!stays) Close(); action(); }, Shape.Row, 32, text, key);
        if (inset == 0) { ((Container?)flat ?? Body).AddChild(row); return row; }
        var moved = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
        moved.AddThemeConstantOverride("margin_left", inset);
        moved.AddChild(row);
        Body.AddChild(moved);
        return row;
    }

    public void Note(string text) => Body.AddChild(Ui.Label(text, 0, Ui.Quiet));

    public void Clear() { foreach (var child in Body.GetChildren()) { Body.RemoveChild(child); child.QueueFree(); } }
}
