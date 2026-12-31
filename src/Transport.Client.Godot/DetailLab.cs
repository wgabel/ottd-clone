using Godot;
using System;
using System.Diagnostics;
using System.Globalization;
using Transport.World;

// Development tool for trying land that gets more vertices and finer noise as the camera comes closer. It is a scene of its own with simple
// land from DetailLand.cs, and games never read it. DetailTiles.cs chooses and draws the tiles and DetailPanel.cs has the controls.
public partial class DetailLab : Node3D
{
    private readonly DetailLight light = new();
    private readonly Control screen = new() { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Ui.Theme };
    private readonly DetailCamera camera = new();
    private DetailTiles tiles = null!;
    private DetailPanel panel = null!;
    private uint seed = 12345;
    private DetailView seen;
    private double since, ready;
    // Since when something is missing in the picture.
    private readonly Stopwatch waiting = new();

    public override void _Ready()
    {
        string[] args = OS.GetCmdlineUserArgs();
        string? After(string name) => Array.IndexOf(args, name) is >= 0 and var at && at + 1 < args.Length ? args[at + 1] : null;
        if (After("--seed") is { } given) seed = uint.Parse(given, CultureInfo.InvariantCulture);
        AddChild(light);
        AddChild(camera);
        camera.Current = true;
        AddChild(tiles = new());
        AddChild(screen);
        screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        screen.AddChild(panel = new(new()));
        screen.AddChild(new FrameMeter());
        var help = Ui.Label("Wheel zoom    Drag pan    Middle or right drag rotate", Ui.SmallSize);
        screen.AddChild(help);
        Ui.Pin(help, Control.LayoutPreset.CenterBottom);
        panel.SeedRequested += () => camera.Visit(new(++seed));
        camera.Visit(new(seed));
        // Only draws pictures at several heights into a folder and stops: --pictures FOLDER.
        if (After("--pictures") is { } folder) { SetProcess(false); DetailPictures.Draw(this, folder); }
    }

    public override void _Process(double delta) => Step((float)delta, panel.Choice);

    private void Step(float seconds, DetailChoice choice)
    {
        var now = camera.Advance(seconds);
        light.Reach(camera.Away, now.Range);
        if (!choice.Frozen || seen.Sides == null) seen = now;
        tiles.Paint(choice.Lined, choice.Tinted);
        tiles.Aim(new(seed, choice.Strength, choice.Pixels, choice.Finest, choice.Slides), seen, seconds);
        Tell(seconds);
    }

    private void Tell(float seconds)
    {
        if (tiles.Complete) waiting.Reset(); else waiting.Start();
        if (waiting.IsRunning) ready = waiting.Elapsed.TotalSeconds;
        since += seconds;
        if (since < 0.2) return;
        since = 0;
        panel.Show(tiles.Count, camera.View, ready);
    }

    // For pictures. Goes to a height at once, and tells what it shows if nothing is missing.
    internal DetailCount? At(float height, bool levels)
    {
        camera.Jump(height);
        Step(0.25f, panel.Choice with { Lined = levels, Tinted = levels });
        return tiles.Complete ? tiles.Count : null;
    }
}
