using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

// Launch options and scripted demos. They use the same input as a player.
public partial class Main
{
    private void Press(Key key) => _UnhandledInput(new InputEventKey { Pressed = true, Keycode = key });

    private void Click(int x, int z, MouseButton button = MouseButton.Left) => _UnhandledInput(new InputEventMouseButton
    {
        Pressed = true, ButtonIndex = button, Position = camera.UnprojectPosition(new Vector3(x, LandHeight(x, z), z))
    });

    private void Look(int x, int z, float size, float turn = -0.24f)
    {
        (zoom, yaw) = (size, turn);
        Face(x, z);
        PositionCamera();
    }

    private void RunArguments(string[] args)
    {
        // Players start with the game. Demos and checks begin at Pine Crossing.
        int seed = Array.IndexOf(args, "--seed"), water = Array.IndexOf(args, "--lakes"), impacts = Array.IndexOf(args, "--craters");
        // How much water new worlds have: --lakes none, few, medium or many.
        if (water >= 0) lakes = args[water + 1];
        // The same words for --craters.
        if (impacts >= 0) craters = args[impacts + 1];
        if (args.Length == 0 || seed >= 0 || args is ["--lakes" or "--craters", _] || args.Contains("--game")) NewGame(seed >= 0 ? uint.Parse(args[seed + 1]) : (uint)Random.Shared.Next(1, 1_000_000));
        // The forest line as a world to play in.
        if (args.Contains("--pine")) Start(Session.Create(["--pine-crossing", "--seed", $"{Seed}", "--craters", craters, "--style", "autumn-steppe"]));
        int open = Array.IndexOf(args, "--open");
        if (open >= 0) OpenGame(args[open + 1]);
        // Another map with mountains: --mountains low, medium or tall.
        int mountains = Array.IndexOf(args, "--mountains");
        if (mountains >= 0) OpenMountains(args[mountains + 1]);
        // Development tool: --mountain-workshop low, medium or tall, and --design FILE to start from a saved design.
        int shop = Array.IndexOf(args, "--mountain-workshop");
        if (shop >= 0 && OS.IsDebugBuild())
        {
            OpenWorkshop(WorkshopKind.Mountains, Enum.Parse<Mountains>(args[shop + 1], true), Seed);
            int design = Array.IndexOf(args, "--design");
            if (design >= 0) OpenDesign(args[design + 1]);
        }
        // The same for craters: --crater-workshop.
        if (args.Contains("--crater-workshop") && OS.IsDebugBuild())
        {
            OpenWorkshop(WorkshopKind.Craters, Mountains.Flat, seed >= 0 ? uint.Parse(args[seed + 1]) : Seed);
            int design = Array.IndexOf(args, "--design");
            if (design >= 0) OpenDesign(args[design + 1]);
        }
        int style = Array.IndexOf(args, "--style");
        if (style >= 0) Wear(Enum.Parse<MapStyle>(args[style + 1], true));
        if (args.Contains("--overview")) Press(Key.M);
        if (args.Contains("--loop-demo"))
        {
            Press(Key.B);
            BuildLoop();
            SignalLoop();
        }
        if (args.Contains("--curve-demo")) CurveDemo();
        if (args.Contains("--train-demo")) TrainDemo();
        if (args.Contains("--crowd")) Crowd();
        if (args.Contains("--game-demo")) GameDemo();
        // For pictures of a later moment: --ticks N.
        int later = Array.IndexOf(args, "--ticks");
        if (later >= 0) Advance(int.Parse(args[later + 1]));
        // For pictures of the first actor of a kind, wherever it stands on this map: --actor KIND HEIGHT.
        int actor = Array.IndexOf(args, "--actor");
        if (actor >= 0)
        {
            var kind = Enum.Parse<ActorKind>(args[actor + 1], true);
            var place = railway.Industry.Actors.First(a => a.Kind == kind);
            Look(place.X, place.Y, float.Parse(args[actor + 2], System.Globalization.CultureInfo.InvariantCulture));
        }
        // For pictures of what is left of the old world, wherever it stands: --remains House, Hall or Car HEIGHT, or Pylon HEIGHT.
        int old = Array.IndexOf(args, "--remains");
        if (old >= 0 && Remains() is { } left)
        {
            const int far = 5000;
            var all = left.In(new(-far, -far, far, far), [], []);
            var found = (args[old + 1] == "Pylon" ? all.Pylons.Select(p => (p.X, p.Y)) : all.Ruins.Where(r => r.Kind == Enum.Parse<Relic>(args[old + 1])).Select(r => (r.X, r.Y))).MinBy(p => double.Hypot(p.X - opening.X, p.Y - opening.Y));
            GD.Print($"--view {(int)found.X} {(int)found.Y} {args[old + 2]}");
            Look((int)found.X, (int)found.Y, float.Parse(args[old + 2], System.Globalization.CultureInfo.InvariantCulture));
        }
        // For pictures of one place: --view X Z HEIGHT.
        int view = Array.IndexOf(args, "--view");
        if (view >= 0) Look(int.Parse(args[view + 1]), int.Parse(args[view + 2]), float.Parse(args[view + 3], System.Globalization.CultureInfo.InvariantCulture));
    }

    // The line of examples/hills.rail. It fits the land of this one map, which has no lakes.
    private static readonly (int X, int Z)[] Hills = [(4441, -660), (4555, -704), (4685, -770), (4838, -792), (4968, -775), (5113, -807), (5222, -872)];

    private void OpenMountains(string height)
    {
        Start(Session.Create(["--seed", $"{Seed}", "--mountains", height, "--lakes", lakes, "--craters", craters, "--style", "autumn-steppe"]));
        if (height == "medium")
        {
            foreach (var (from, to) in Hills.Zip(Hills.Skip(1))) Apply("track", "build", $"{from.X}", $"{from.Z}", $"{to.X}", $"{to.Z}");
            foreach (var (x, z) in new[] { Hills[0], Hills[^1] }) Apply("depot", "add", $"{x}", $"{z}");
            Refresh();
            Assemble(railway.Depots[0].Id, 3);
        }
        opening = (4800, -1050, 850);
        Press(Key.Home);
        Refresh();
        ShowScenery(true);
        Tell($"Map with {height} mountains. Press play to let time run.");
    }

    // A straight with a second track 28 m beside it, laid with the track tool alone.
    private void BuildLoop()
    {
        Look(0, 214, 260);
        Click(-180, 200);
        Click(180, 200);
        Click(0, 0, MouseButton.Right);
        Click(-130, 200);
        Click(-90, 214);
        Click(-50, 228);
        Click(50, 228);
        Click(130, 200);
        Click(0, 0, MouseButton.Right);
    }

    // A circle, a symmetrical junction and a bend that waits for its last click, all with the buttons of the player.
    private void CurveDemo()
    {
        Start(Session.Create(["--seed", $"{Seed}", "--mountains", "flat", "--lakes", "none", "--craters", "none"]));
        Press(Key.B);
        Look(0, 110, 420);
        CurveCircle();
        bar.Press(Picture.Straight);
        Click(-150, 0);
        Click(150, 0);
        Click(0, 0, MouseButton.Right);
        bar.Press(Picture.Curved);
        Click(-60, 0);
        Click(0, 0);
        Click(0, 60);
        bar.Press(Picture.Straight);
        Click(0, 90);
        Click(0, 0, MouseButton.Right);
        bar.Press(Picture.Curved);
        Click(60, 0);
        Click(0, 0);
        Click(0, 60);
        Click(0, 0, MouseButton.Right);
        Click(70, 190);
        Click(120, 190);
        Point(120, 110);
    }

    // Clicks beside the exact places, as a player would.
    private void CurveCircle()
    {
        bar.Press(Picture.Curved);
        foreach (var (x, z) in new[] { (-120, 121), (-68, 119), (-71, 172), (-70, 218), (-119, 222), (-168, 219), (-171, 170), (-169, 122), (-120, 120) }) Click(x, z);
        Click(0, 0, MouseButton.Right);
    }

    private void Point(int x, int z) { lastCursor = null; PreviewBuild(camera.UnprojectPosition(new Vector3(x, LandHeight(x, z), z))); }

    private void SignalLoop()
    {
        Press(Key.S);
        foreach (var (x, z) in new[] { (-75, 200), (75, 200), (-45, 228), (45, 228) }) Click(x, z);
    }

    // Two trains that meet on the loop. Everything happens through the tools and buttons of the player.
    private void TrainDemo()
    {
        Press(Key.B);
        BuildLoop();
        SignalLoop();
        Press(Key.D);
        Click(-180, 200);
        Click(180, 200);
        Take(null);
        Look(30, 190, 270);
        Assemble(railway.Depots[^2].Id, 2);
        Assemble(railway.Depots[^1].Id, 2);
    }

    // Fifty trains at once, to measure how fast a busy place is drawn.
    private void Crowd()
    {
        for (int i = 0; i < 50; i++)
        {
            string z = $"{300 + i * 12}";
            foreach (var (x, u) in new[] { ("-1000", "0"), ("0", "1000") }) Apply("track", "build", x, z, u, z);
            Apply("depot", "add", "-1000", z);
            Apply("depot", "add", "1000", z);
            string from = $"{railway.Depots[^2].Id}", to = $"{railway.Depots[^1].Id}";
            Apply("train", "create", from);
            string id = $"{railway.Trains[^1].Id}";
            Apply("train", "attach", id, "locomotive");
            Apply("train", "attach", id, "open", "8");
            Apply("train", "send", id, to);
        }
        // Everything is already moving when the view opens.
        Advance(600);
        Look(-860, 600, 270);
    }

    private bool Assemble(int depot, int wagons)
    {
        bool Do(string button) { bool found = inspector.Press(button); Refresh(); return found; }
        inspector.Choose(null, depot);
        Refresh();
        bool ok = Do("New train") && Do("Add");
        for (int i = 0; i < wagons; i++) ok &= Do("MoreOpen");
        return ok && Do("Go");
    }

    private void Release(int x, int z)
    {
        Click(x, z);
        _UnhandledInput(new InputEventMouseButton { Pressed = false, ButtonIndex = MouseButton.Left, Position = camera.UnprojectPosition(new Vector3(x, LandHeight(x, z), z)) });
    }

    // The line of examples/game.rail from the first station to a coal mine and a steelworks. It fits the land of this one map, which has no lakes.
    private static readonly (int X, int Z)[] CoalLine = [(-244, -2110), (-899, -2613), (-983, -2631), (-2060, -2400)];

    // The first line of the game, built with the tools and buttons of the player.
    private void GameDemo()
    {
        NewGame(Seed, "none", "none");
        Press(Key.B);
        Look(-1150, -2400, 1900);
        foreach (var (x, z) in CoalLine) Click(x, z);
        Click(0, 0, MouseButton.Right);
        Press(Key.T);
        Look(-870, -2591, 300);
        Click(-870, -2591);
        Look(-2020, -2408, 300);
        Click(-2020, -2408);
        Press(Key.D);
        Click(-2060, -2400);
        Take(null);
        inspector.Choose(trains[0].Id, null);
        Refresh();
        foreach (string button in new[] { "Add stop", "Add stop", "Add stop", "Use route", "Start" }) { inspector.Press(button); Refresh(); }
        Look(-870, -2570, 260);
    }

}
