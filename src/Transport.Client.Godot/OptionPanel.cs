using Godot;
using System;
using System.Collections.Generic;

// One thing about the picture that the player can change. It never touches the game.
internal sealed record Option(string Name, Key Key, string Hint, Func<string> State, Action Step);

// All options of the picture. A click steps to the next choice.
internal partial class OptionPanel : PopupWindow
{
    private readonly List<(Option Option, Button Button)> rows = [];

    public OptionPanel(IEnumerable<Option> options, Action<Option> step) : base("Options")
    {
        Body.AddThemeConstantOverride("separation", 4);
        foreach (var option in options)
        {
            var row = new HBoxContainer();
            row.AddChild(new Label { Text = option.Name, CustomMinimumSize = new(150, 0) });
            var button = Ui.Button("", option.Key == Key.None ? option.Hint : $"{option.Hint} ({option.Key})", 190, () => step(option));
            // Long names of a map must not widen the panel.
            button.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            row.AddChild(button);
            Body.AddChild(row);
            rows.Add((option, button));
        }
    }

    public void Display()
    {
        if (!Visible) return;
        foreach (var (option, button) in rows)
            if (option.State().ToUpperInvariant() is var state && button.Text != state) button.Text = state;
    }
}
