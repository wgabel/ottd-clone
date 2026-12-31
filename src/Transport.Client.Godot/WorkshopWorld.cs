using Godot;
using System;
using System.IO;
using System.Linq;
using Transport.Persistence;
using Transport.World;

// The workshops for mountains, craters and tears, development tools. They show an empty world, and in place of the land of its rules the land of the
// design in the panel.
public partial class Main
{
    private Workshop? workshop;
    private int place;
    // What the tear workshop shows, to notice when the player picks the other one.
    private TearPlace? tear;
    // Whether the land is a gray relief.
    private bool gray;

    private Session Empty(Mountains height, uint seed) =>
        Session.Create(["--seed", $"{seed}", "--mountains", height.ToString().ToLowerInvariant(), "--hills", "none", "--lakes", "none", "--craters", "none", "--land-height", "100"]);

    private void OpenWorkshop(WorkshopKind kind, Mountains height, uint seed)
    {
        Start(Empty(height, seed));
        bar.Hide();
        upper.Hide();
        workshop = new(kind);
        screen.AddChild(workshop);
        workshop.Head(seed, height);
        workshop.PlaceRequested += NextPlace;
        workshop.SeedRequested += NextSeed;
        workshop.OpenRequested += () => AskForFile(false);
        workshop.SaveRequested += () => AskForFile(true);
        files.Filters = [$"*.{kind.Extension};{kind.Title} designs"];
        files.CurrentFile = "";
        workshop.Changed += Reshape;
        workshop.GrayRequested += ToggleGray;
        Reshape();
        place = 0;
        NextPlace();
    }

    private void CloseWorkshop()
    {
        if (workshop == null) return;
        screen.RemoveChild(workshop);
        workshop.QueueFree();
        (workshop, shown.Shaped, tear, gray) = (null, null, null, false);
        Ink.Relief(null);
        files.Filters = gameFiles;
        files.CurrentFile = "";
        bar.Show();
        upper.Show();
    }

    // The camera stays where it is, unless ranges take the place of craters or the other way round.
    private void Reshape()
    {
        var recipe = workshop!.Land;
        if (shown.Shaped == null || shown.Shaped.Recipe != recipe) shown.Shaped = new(game.Seed, railway.Rules.Land, recipe);
        // The camera must see down to the lowest land.
        worldCamera.Place();
        Ink.Rock(workshop.Rock, Land);
        Ink.Relief(gray ? Land : null);
        if (workshop.Design is TearDesign design && design.Shown != tear)
        {
            (tear, place) = (design.Shown, 0);
            NextPlace();
        }
    }

    // Goes deep into another region of mountains or craters. The best of some random places always is in one. Giants are rare, so
    // finding a summit takes more of them.
    private void NextPlace()
    {
        var random = new Random(place++);
        var (x, y) = Enumerable.Range(0, workshop!.Design.View > 850 ? 400 : 40).Select(_ => (X: random.Next(-20000, 20000), Y: random.Next(-20000, 20000)))
            .MaxBy(p => workshop!.Design.Region(game.Seed, p.X, p.Y));
        // Some land knows better where there is something to see.
        if (Land.Sight(x, y) is { } sight) (x, y) = ((int)sight.X, (int)sight.Y);
        opening = (x, y, workshop!.Design.View);
        ShowStart();
    }

    private void ToggleGray()
    {
        gray = !gray;
        workshop!.ShowGray(gray);
        Ink.Relief(gray ? Land : null);
    }

    private void NextSeed()
    {
        var height = railway.Rules.Land.Mountains;
        Start(Empty(height, unchecked(game.Seed + 1)), true);
        workshop!.Head(game.Seed, height);
        shown.Shaped = null;
        Reshape();
        place = 0;
        NextPlace();
    }

    private bool WorkshopInput(InputEventKey key)
    {
        if (workshop == null) return false;
        if (key.Keycode == Key.C) { if (workshop.Kind.Old != null) workshop.Compare(); }
        else if (key.Keycode == Key.G && !key.CtrlPressed) ToggleGray();
        else if (key.Keycode == Key.N) { if (key.ShiftPressed) NextSeed(); else NextPlace(); }
        // Nothing can be built here and time does not matter.
        else return !key.CtrlPressed && key.Keycode is (Key.B or Key.S or Key.D or Key.T or Key.X or Key.H or Key.J or Key.Z or Key.R or Key.Space);
        return true;
    }

    private void SaveDesign(string file)
    {
        try
        {
            File.WriteAllText(file, workshop!.Kind.Write(workshop.Design));
            Tell($"Saved {Path.GetFileName(file)}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell($"Could not save. {e.Message}"); }
    }

    private void OpenDesign(string file)
    {
        try
        {
            workshop!.Use(workshop.Kind.Read(File.ReadAllText(file)));
            Tell($"Opened {Path.GetFileName(file)}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { Tell($"Could not open {Path.GetFileName(file)}. {e.Message}"); }
    }
}
