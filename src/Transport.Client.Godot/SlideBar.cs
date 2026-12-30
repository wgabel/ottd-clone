using Godot;
using System;
using System.Collections.Generic;

// A bar at the edge of the screen. Its buttons act at once or slide out a menu, and one hint explains whatever is under
// the pointer.
internal abstract partial class SlideBar : PanelContainer
{
    // Whether menus open upwards, as they do from a bar at the bottom.
    private readonly bool upwards;
    private readonly Dictionary<Picture, IconButton> icons = [];
    private readonly PanelContainer hintPanel = new() { TopLevel = true, ZIndex = 10, Visible = false, MouseFilter = MouseFilterEnum.Ignore };
    private readonly Label hintText = new();
    // The menu is the one that the button is in, if any.
    private (IconButton Button, SlideMenu? Menu)? pointed;
    protected HBoxContainer Row { get; } = new();

    // The color of the bar, for the gaps in its pictures.
    protected virtual Color Ground => new(Ui.Panel, 1);

    protected SlideBar(bool upwards) => this.upwards = upwards;

    protected IconButton this[Picture picture] => icons[picture];

    public override void _Ready()
    {
        MouseForcePassScrollEvents = false;
        // Above the mist of the menus.
        Row.ZIndex = 6;
        AddChild(Row);
        hintPanel.AddThemeStyleboxOverride("panel", Ui.Theme.GetStylebox("panel", "TooltipPanel"));
        hintPanel.AddChild(hintText);
        AddChild(hintPanel);
    }

    protected SlideMenu Menu(bool flat = false)
    {
        var menu = new SlideMenu(flat) { TopLevel = true };
        AddChild(menu);
        return menu;
    }

    protected void Slide(PopupWindow menu, Control button) => menu.Toggle(button, upwards);

    // With a caption the word stands below the button.
    protected IconButton Add(IconButton button, string caption = "", Container? into = null)
    {
        Explain(button, null);
        button.Ground = Ground;
        icons[button.Shown] = button;
        if (caption == "") { (into ?? Row).AddChild(button); return button; }
        var both = new VBoxContainer();
        both.AddThemeConstantOverride("separation", 3);
        button.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        var word = Ui.Label(caption.ToUpperInvariant(), Ui.SmallSize);
        word.HorizontalAlignment = HorizontalAlignment.Center;
        both.AddChild(button);
        both.AddChild(word);
        Row.AddChild(both);
        return button;
    }

    // For a button that stands on a drawing instead of in the row.
    protected IconButton Know(IconButton button)
    {
        icons[button.Shown] = button;
        return Explain(button, null);
    }

    protected IconButton Add(SlideMenu menu, Picture picture, string text, string key, string hint, Action action, bool stays = false) =>
        icons[picture] = Explain(menu.Add(picture, text, key, hint, action, stays), menu);

    protected IconButton Explain(IconButton button, SlideMenu? menu)
    {
        button.Explained = true;
        button.MouseEntered += () => pointed = (button, menu);
        button.MouseExited += () => { if (pointed?.Button == button) pointed = null; };
        return button;
    }

    // Beside a menu, or beyond the bar when no menu is in the way.
    protected void ShowHint()
    {
        if (pointed is { } old && (!IsInstanceValid(old.Button) || !old.Button.IsVisibleInTree())) pointed = null;
        hintPanel.Visible = pointed is { } p && (p.Menu != null || !PopupWindow.HangsOn(p.Button)) && p.Button.Hint != "";
        if (!hintPanel.Visible) return;
        var (button, menu) = pointed!.Value;
        if (hintText.Text != button.Hint) hintText.Text = button.Hint;
        hintPanel.Size = hintPanel.GetCombinedMinimumSize();
        var (at, size, screen) = (button.GetGlobalRect(), hintPanel.Size, GetViewport().GetVisibleRect().Size);
        Vector2 place;
        if (menu is { Flat: true })
        {
            var row = menu.GetGlobalRect();
            place = new(at.GetCenter().X - size.X / 2, upwards ? row.Position.Y - 8 - size.Y : row.End.Y + 8);
        }
        else if (menu != null)
        {
            var beside = menu.GetGlobalRect();
            place = new(beside.End.X + 8 + size.X > screen.X ? beside.Position.X - 8 - size.X : beside.End.X + 8, at.GetCenter().Y - size.Y / 2);
        }
        else place = new(at.GetCenter().X - size.X / 2, upwards ? GlobalPosition.Y - 8 - size.Y : Mathf.Max(GetGlobalRect().End.Y, at.End.Y) + 8);
        hintPanel.Position = place.Clamp(new Vector2(8, 8), new Vector2(Mathf.Max(8, screen.X - 8 - size.X), Mathf.Max(8, screen.Y - 8 - size.Y)));
    }
}
