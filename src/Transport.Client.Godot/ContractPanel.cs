using Godot;
using System;
using System.Linq;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;

// Tells about new contracts and lists all of them. Holds no game state.
internal partial class ContractPanel : Control
{
    // Raised with a command for the game, and with the actor that the player wants to see.
    public Func<string[], bool> Order = _ => false;
    public event Action<int>? Shown;
    private readonly PanelContainer news = new() { Visible = false }, list = new() { Visible = false };
    private readonly VBoxContainer rows = new();
    private readonly ScrollContainer scroll = new() { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
    private readonly Label text = new();
    private string built = "";
    private int? known;
    public bool Open => list.Visible;
    public bool Announced => news.Visible;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        var gold = GameBar.Panel("142638f4", 16, 10);
        gold.BorderColor = new("ffda66");
        gold.SetBorderWidthAll(2);
        news.AddThemeStyleboxOverride("panel", gold);
        news.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop, LayoutPresetMode.Minsize, 70);
        news.GrowHorizontal = GrowDirection.Both;
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 10);
        line.AddChild(text);
        line.AddChild(GameBar.Button("Show", "Open the list of contracts", 60, () => { news.Hide(); list.Show(); }));
        line.AddChild(GameBar.Button("Later", "It stays in the list of contracts", 60, news.Hide));
        news.AddChild(line);
        AddChild(news);
        list.AddThemeStyleboxOverride("panel", GameBar.Panel("142638ed", 16, 12));
        list.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterLeft, LayoutPresetMode.Minsize, 18);
        list.GrowVertical = GrowDirection.Both;
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 8);
        var top = new HBoxContainer();
        var title = new Label { Text = "Contracts", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        title.AddThemeFontSizeOverride("font_size", 20);
        top.AddChild(title);
        top.AddChild(GameBar.Button("Close", "Close this panel (C)", 44, list.Hide));
        column.AddChild(top);
        rows.AddThemeConstantOverride("separation", 6);
        rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(rows);
        column.AddChild(scroll);
        list.AddChild(column);
        AddChild(list);
    }

    public void Toggle()
    {
        list.Visible = !list.Visible;
        if (list.Visible) news.Hide();
    }

    // For another game.
    public void Forget()
    {
        (known, built) = (null, "");
        news.Hide();
        list.Hide();
    }

    public void Display(Industry industry)
    {
        var all = industry.Contracts;
        // A game that was just opened tells nothing. Its contracts stand in the list.
        if (known is { } before && all.Length > before)
        {
            text.Text = $"New contract from the {industry.Find(all[^1].Actor)!.Kind.Title().ToLowerInvariant()}";
            news.Visible = !list.Visible;
            Callable.From(news.ResetSize).CallDeferred();
        }
        known = all.Length;
        if (!all.Any(c => c.Stage == ContractStage.Offered)) news.Hide();
        if (!list.Visible) return;
        string wanted = string.Join(';', all);
        if (built == wanted) return;
        built = wanted;
        foreach (var child in rows.GetChildren()) { rows.RemoveChild(child); child.QueueFree(); }
        foreach (var (stage, name) in new[] { (ContractStage.Offered, "Available"), (ContractStage.Taken, "Taken"), (ContractStage.Completed, "Completed") })
        {
            var some = all.Where(c => c.Stage == stage).ToArray();
            var head = new Label { Text = $"{name}   {some.Length}" };
            head.AddThemeColorOverride("font_color", new("ffda66"));
            rows.AddChild(head);
            foreach (var c in some) rows.AddChild(Row(industry, c));
        }
        scroll.CustomMinimumSize = new(360, Math.Min(420, 3 * 32 + all.Length * 42));
        Callable.From(list.ResetSize).CallDeferred();
    }

    private HBoxContainer Row(Industry industry, Contract c)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        var place = GameBar.Button(industry.Find(c.Actor)!.Kind.Title(), "Show this place", 130, () => Shown?.Invoke(c.Actor));
        row.AddChild(place);
        row.AddChild(new GoodsIcon(c.Resource));
        row.AddChild(new Label { Text = c.Stage == ContractStage.Offered ? $"{c.Amount} t" : $"{c.Delivered} / {c.Amount} t", SizeFlagsHorizontal = SizeFlags.ExpandFill });
        if (c.Stage == ContractStage.Offered) row.AddChild(GameBar.Button("Accept", "Only what arrives from now on counts", 70, () => Order(["contract", "accept", $"{c.Id}"])));
        return row;
    }

    // For checks. Presses the button with this text as a player would.
    public bool Press(string text)
    {
        if (FindChildren("*", "Button", true, false).OfType<Button>().FirstOrDefault(b => b.Text == text && b.IsVisibleInTree()) is not { } button) return false;
        button.EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }
}
