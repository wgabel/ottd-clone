using Godot;
using System;
using Transport.Persistence;
using Transport.Presentation;
using Transport.World;

// Runs one visit to a workshop for mountains, craters or tears, a development tool. It shows an empty world, and in place of the land of its
// rules the land of the design in the panel. Enter puts another empty world into the picture and go moves the view to a place.
internal sealed class WorkshopVisit
{
    private readonly Func<Session> world;
    private readonly Action<Session> enter;
    private readonly Action<(int X, int Y, float Size)> go;
    private readonly Draft draft;
    private readonly Workshop panel;
    private readonly DesignStore store;
    private readonly DesignedLand land;
    private readonly PlaceSearch places;

    public WorkshopVisit(WorkshopKind kind, Func<Session> world, Action<Session> enter, Action<(int X, int Y, float Size)> go, ShownLand shown,
        WorldCamera camera, Action<string> tell)
    {
        (this.world, this.enter, this.go) = (world, enter, go);
        draft = new(kind);
        panel = new(draft);
        store = new(draft, tell);
        land = new(draft, world, shown, camera);
        places = new(draft, world, shown);
    }

    public float Widest => draft.Kind.Widest;
    public GullyRecipe Gullies => draft.Gullies;
    // The keys, for the line of help.
    public string Help => $"N next place{(draft.Kind.Old == null ? "" : "    C compare")}    G gray    Middle drag rotate    Drag pan    Wheel zoom    F1 look";

    public static Session Empty(Mountains height, uint seed) =>
        Session.Create(["--seed", $"{seed}", "--mountains", height.ToString().ToLowerInvariant(),
            "--hills", "none", "--lakes", "none", "--craters", "none", "--land-height", "100"]);

    public void Begin(Control screen, FileWindow files)
    {
        screen.AddChild(panel);
        panel.Head(world().Seed, world().Railway.Rules.Land.Mountains);
        panel.PlaceRequested += NextPlace;
        panel.SeedRequested += NextSeed;
        panel.OpenRequested += () => files.Ask(false);
        panel.SaveRequested += () => files.Ask(true);
        panel.GrayRequested += ToggleGray;
        files.Expect("design", $"my.{draft.Kind.Extension}", $"*.{draft.Kind.Extension};{draft.Kind.Title} designs");
        draft.Changed += Reshape;
        land.Show();
        NextPlace();
    }

    public void End()
    {
        panel.GetParent().RemoveChild(panel);
        panel.QueueFree();
        land.Remove();
    }

    public void Open(string file) => store.Open(file);
    public void Save(string file) => store.Save(file);

    public void ToggleGray()
    {
        land.ToggleGray();
        panel.ShowGray(land.Gray);
    }

    // True if the key has a meaning here or must not reach the game.
    public bool Press(InputEventKey key)
    {
        if (key.Keycode == Key.C) draft.Compare();
        else if (key.Keycode == Key.G && !key.CtrlPressed) ToggleGray();
        else if (key.Keycode == Key.N) { if (key.ShiftPressed) NextSeed(); else NextPlace(); }
        // Nothing can be built here and time does not matter.
        else return !key.CtrlPressed && key.Keycode is (Key.B or Key.S or Key.D or Key.T or Key.X or Key.H or Key.J or Key.Z or Key.R or Key.Space);
        return true;
    }

    // The view stays where it is, unless ranges take the place of craters or the other way round.
    private void Reshape()
    {
        land.Show();
        if (places.Outdated) NextPlace();
    }

    private void NextPlace() => go(places.Next());

    private void NextSeed()
    {
        var height = world().Railway.Rules.Land.Mountains;
        enter(Empty(height, unchecked(world().Seed + 1)));
        panel.Head(world().Seed, height);
        land.Renew();
        places.Restart();
        NextPlace();
    }
}
