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
    private uint seed = DetailRecipe.Home;
    private DetailRecipe shown;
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
        var tricks = DetailTrick.Without(After("--without") ?? "none");
        if (Array.IndexOf(args, "--folded") >= 0) tricks |= DetailTricks.Folded;
        if (Array.IndexOf(args, "--branching") >= 0) tricks |= DetailTricks.Branching;
        screen.AddChild(panel = new(new(Tricks: tricks, Zoomed: Array.IndexOf(args, "--same-size") < 0,
            Graded: Array.IndexOf(args, "--even-distance") < 0,
            High: double.Parse(After("--strength") ?? "1", CultureInfo.InvariantCulture),
            SnowLine: double.Parse(After("--snow-line") ?? "0.4", CultureInfo.InvariantCulture),
            Depth: double.Parse(After("--depth") ?? "1", CultureInfo.InvariantCulture))));
        screen.AddChild(new FrameMeter());
        var help = Ui.Label("Wheel zoom    Drag pan    Middle or right drag rotate", Ui.SmallSize);
        screen.AddChild(help);
        Ui.Pin(help, Control.LayoutPreset.CenterBottom);
        panel.SeedRequested += () => seed++;
        // Only draws pictures into a folder and stops: --pictures FOLDER, and --heights 80,10 for other heights than usual.
        if (After("--pictures") is { } folder) { SetProcess(false); DetailPictures.Draw(this, folder, After("--heights") ?? DetailPictures.Usual); }
    }

    public override void _Process(double delta) => Step((float)delta, panel.Choice);

    private void Step(float seconds, DetailChoice choice)
    {
        var recipe = new DetailRecipe(seed, choice.High, choice.Strength, choice.Depth, choice.Tricks.OfTiles());
        if (recipe.Seed != shown.Seed || ((recipe.Tricks ^ shown.Tricks) & (DetailTricks.Drawn | DetailTricks.Instead)) != 0) camera.Seek(recipe.Land());
        else if (recipe != shown) camera.Visit(recipe.Land());
        shown = recipe;
        var now = camera.Advance(seconds);
        light.Reach(camera.Away, now.Range);
        if (!choice.Frozen || seen.Sides == null) seen = now;
        DetailModels.Paint(choice.Lined, choice.Tinted, choice.Tricks);
        tiles.Models.Dyes.Show(choice);
        tiles.Aim(new(recipe, choice.Size(camera.View), choice.Graded ? camera.Away * 0.6f : float.MaxValue, choice.Finest, choice.Slides), seen, seconds);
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

    // Whether all tricks are on.
    internal bool Whole => panel.Choice.Whole;

    // For pictures. Goes to a height at once, and tells what it shows if nothing is missing.
    internal DetailCount? At(float height, bool levels)
    {
        camera.Jump(height);
        Step(0.25f, panel.Choice with { Lined = levels, Tinted = levels });
        return tiles.Complete ? tiles.Count : null;
    }
}
