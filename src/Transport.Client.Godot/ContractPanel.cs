using Godot;
using System;
using System.Linq;
using Transport.Simulation;

// Tells about new contracts and lists all of them. Holds no game state.
internal partial class ContractPanel : Control
{
    // Raised with a command for the game, and with the actor that the player wants to see.
    public Func<string[], bool> Order = _ => false;
    public event Action<int>? Shown;
    private readonly PopupWindow news = new(closable: false), list = new("Contracts");
    // The button that the list hangs on.
    public required Control Host { get; init; }
    private readonly VBoxContainer rows = new();
    private readonly ScrollContainer scroll = new() { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
    private readonly Label text = new();
    private string built = "";
    private int? known;
    public bool Open => list.Visible;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        news.AddThemeStyleboxOverride("panel", Ui.Box(Ui.Panel, edge: Ui.Lit, width: 2));
        var line = new HBoxContainer();
        line.AddThemeConstantOverride("separation", 10);
        line.AddChild(text);
        line.AddChild(Ui.Button("Show", "Open the list of contracts", 60, () => { news.Close(); list.OpenAt(Host, true); }));
        line.AddChild(Ui.Button("Later", "It stays in the list of contracts", 60, news.Close));
        news.Body.AddChild(line);
        AddChild(news);
        Ui.Pin(news, LayoutPreset.CenterTop, 170);
        rows.AddThemeConstantOverride("separation", 6);
        rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(rows);
        list.Body.AddChild(scroll);
        AddChild(list);
    }

    public void Toggle()
    {
        list.Toggle(Host, true);
        if (list.Visible) news.Close();
    }

    // For another game.
    public void Forget()
    {
        (known, built) = (null, "");
        news.Close();
        list.Close();
    }

    public void Display(Industry industry)
    {
        var all = industry.Contracts;
        // A game that was just opened tells nothing. Its contracts stand in the list.
        if (known is { } before && all.Length > before)
        {
            text.Text = $"New contract from the {industry.Find(all[^1].Actor)!.Kind.Title().ToLowerInvariant()}";
            if (!list.Visible) news.Open();
        }
        known = all.Length;
        if (!all.Any(c => c.Stage == ContractStage.Offered)) news.Close();
        if (!list.Visible) return;
        string wanted = string.Join(';', all);
        if (built == wanted) return;
        built = wanted;
        foreach (var child in rows.GetChildren()) { rows.RemoveChild(child); child.QueueFree(); }
        foreach (var (stage, name) in new[] { (ContractStage.Offered, "Available"), (ContractStage.Taken, "Taken"), (ContractStage.Completed, "Completed") })
        {
            var some = all.Where(c => c.Stage == stage).ToArray();
            rows.AddChild(Ui.Label($"{name}   {some.Length}", 0, Ui.Lit));
            foreach (var c in some) rows.AddChild(Row(industry, c));
        }
        scroll.CustomMinimumSize = new(360, Math.Min(420, 3 * 32 + all.Length * 42));
    }

    private HBoxContainer Row(Industry industry, Contract c)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        var place = Ui.Button(industry.Find(c.Actor)!.Kind.Title(), "Show this place", 130, () => Shown?.Invoke(c.Actor));
        row.AddChild(place);
        row.AddChild(new PictureView(c.Resource));
        row.AddChild(new Label { Text = c.Stage == ContractStage.Offered ? $"{c.Amount} t" : $"{c.Delivered} / {c.Amount} t", SizeFlagsHorizontal = SizeFlags.ExpandFill });
        if (c.Stage == ContractStage.Offered) row.AddChild(Ui.Button("Accept", "Only what arrives from now on counts", 70, () => Order(["contract", "accept", $"{c.Id}"])));
        return row;
    }
}
