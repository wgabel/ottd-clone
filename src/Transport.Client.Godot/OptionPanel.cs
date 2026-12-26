using Godot;
using System;
using System.Collections.Generic;

// One thing about the picture that the player can change. It never touches the game.
internal sealed record Option(string Name, Key Key, string Hint, Func<string> State, Action Step);

// All options of the picture. A click steps to the next choice.
internal partial class OptionPanel : PanelContainer
{
    private readonly List<(Option Option, Button Button)> rows = [];

    public OptionPanel(IEnumerable<Option> options, Action<Option> step)
    {
        AddThemeStyleboxOverride("panel", GameBar.Panel("142638f4", 12, 12));
        Theme = GameBar.Hints;
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 4);
        AddChild(column);
        foreach (var option in options)
        {
            var row = new HBoxContainer();
            row.AddChild(new Label { Text = option.Name, CustomMinimumSize = new(150, 0) });
            var button = GameBar.Button("", $"{option.Hint} ({option.Key})", 190, () => step(option));
            // Long names of a map must not widen the panel.
            button.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            row.AddChild(button);
            column.AddChild(row);
            rows.Add((option, button));
        }
        Hide();
    }

    // Opens above the button that belongs to it.
    public void Toggle(Control button)
    {
        Visible = !Visible;
        if (!Visible) return;
        Size = GetCombinedMinimumSize();
        var over = button.GetGlobalRect();
        Position = new(Mathf.Max(18, over.End.X - Size.X), over.Position.Y - 16 - Size.Y);
    }

    public void Display()
    {
        if (!Visible) return;
        foreach (var (option, button) in rows)
            if (option.State() is var state && button.Text != state) button.Text = state;
    }
}
