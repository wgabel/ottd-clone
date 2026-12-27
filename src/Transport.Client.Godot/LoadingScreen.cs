using Godot;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

// Covers everything while a world is prepared. Each step has a line of its own with the time it took. Times are only for
// people to read and never reach the game.
internal partial class LoadingScreen : CanvasLayer
{
    private sealed class Step(string text)
    {
        public string Text = text;
        public readonly long Began = Stopwatch.GetTimestamp();
        public long? Ended;
        public double Seconds => Stopwatch.GetElapsedTime(Began, Ended ?? Stopwatch.GetTimestamp()).TotalSeconds;
    }

    // Workers begin steps too, so the list is only used under its lock.
    private readonly List<Step> steps = [];
    private readonly List<(Label Name, Label Time)> rows = [];
    private readonly VBoxContainer lines = new();
    private readonly Label heading = Ui.Label(Ui.Heading, "");
    private readonly Label total;
    private long opened;

    public string Title { set => heading.Text = value; }

    public LoadingScreen()
    {
        // The rest of the client stands still behind it.
        (Layer, ProcessMode, Visible) = (100, ProcessModeEnum.Always, false);
        var back = new ColorRect { Color = Ui.Dark, Theme = Ui.Theme, MouseFilter = Control.MouseFilterEnum.Stop };
        AddChild(back);
        back.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var column = new VBoxContainer { CustomMinimumSize = new(460, 0) };
        back.AddChild(column);
        Ui.Pin(column, Control.LayoutPreset.CenterTop, down: 100);
        column.AddChild(heading);
        column.AddChild(Ui.Rule(false));
        column.AddChild(lines);
        column.AddChild(Ui.Rule(false));
        total = Row(column, "Total").Time;
    }

    public void Open(string title)
    {
        lock (steps) steps.Clear();
        foreach (var row in lines.GetChildren()) { lines.RemoveChild(row); row.QueueFree(); }
        rows.Clear();
        (Title, opened) = (title, Stopwatch.GetTimestamp());
        Show();
    }

    // Ends the last step and starts another one. Any thread may call this.
    public void Begin(string text)
    {
        lock (steps)
        {
            End();
            steps.Add(new(text));
        }
    }

    // Changes the words of the running step.
    public void Say(string text) { lock (steps) steps[^1].Text = text; }

    // Hides the screen and leaves the times in the log of the game.
    public void Close()
    {
        Hide();
        lock (steps)
        {
            End();
            GD.Print($"{heading.Text}: {string.Concat(steps.Select(s => $"{s.Text} {Seconds(s.Seconds)}. "))}Total {Seconds(Stopwatch.GetElapsedTime(opened).TotalSeconds)}");
        }
    }

    private void End() { if (steps.Count > 0) steps[^1].Ended ??= Stopwatch.GetTimestamp(); }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        lock (steps)
            for (int i = 0; i < steps.Count; i++)
            {
                if (i == rows.Count) rows.Add(Row(lines, ""));
                var (name, time) = rows[i];
                (name.Text, time.Text) = (steps[i].Text, Seconds(steps[i].Seconds));
                name.Modulate = time.Modulate = steps[i].Ended == null ? Colors.White : new(1, 1, 1, 0.65f);
            }
        total.Text = Seconds(Stopwatch.GetElapsedTime(opened).TotalSeconds);
    }

    private static (Label Name, Label Time) Row(Container into, string text)
    {
        var row = new HBoxContainer();
        Label name = Ui.Label(text), time = Ui.Label("");
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(name);
        row.AddChild(time);
        into.AddChild(row);
        return (name, time);
    }

    private static string Seconds(double seconds) => $"{seconds.ToString("0.0", CultureInfo.InvariantCulture)} s";
}
