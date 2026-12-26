using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

// Launch options, scripted demos and the smoke check. They use the same input as a player.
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
        // For pictures of one place: --view X Z HEIGHT.
        int view = Array.IndexOf(args, "--view");
        if (view >= 0) Look(int.Parse(args[view + 1]), int.Parse(args[view + 2]), float.Parse(args[view + 3], System.Globalization.CultureInfo.InvariantCulture));
        if (!args.Contains("--smoke")) return;
        bool ok = Smoke();
        GD.Print($"Smoke check {(ok ? "passed" : "failed")}");
        GetTree().Quit(ok ? 0 : 1);
    }

    // The line of examples/hills.rail. It fits the land of this one map, which has no lakes.
    private static readonly (int X, int Z)[] Hills = [(7834, 10387), (7965, 10349), (8091, 10324), (8233, 10356), (8320, 10438), (8386, 10577), (8461, 10712)];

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
        opening = (8450, 10080, 850);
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

    private bool SmokeCurves(Func<string, bool, bool> passed)
    {
        CurveDemo();
        var tracks = railway.Tracks;
        bool built = tracks.Length == 8 && tracks[3].End == new TrackPoint(0, 0) && tracks.Take(4).All(t => t.Path.Spans.All(s => Math.Abs(1 / s.Curvature - 50) < 0.01)) &&
            tracks[5].Path.LengthMm == tracks[7].Path.LengthMm && tracks[7] is { Start.Track: 4, End.Track: 5 };
        if (!passed("Draw a circle and a symmetrical junction", built)) return false;

        // The waiting bend shows both lines. Right click goes back one step at a time and builds nothing.
        string before = game.ToJson();
        bool steps = caption.Text.Contains("50 m, then 80 m") && caption.Text.Contains("Radius 31 to 128 m") && overlay.StepsShown == 13 && bar.IsLit(Laying.Curved) && !bar.IsLit(Laying.Free);
        Point(120, 90);
        steps &= caption.Text.Contains("Minimum radius 30 m. Here it would be 25 m");
        Click(120, 90);
        steps &= game.ToJson() == before && corner != null;
        Click(0, 0, MouseButton.Right);
        steps &= corner == null && anchor != null;
        Point(120, 190);
        steps &= overlay.StepsShown == 5 && caption.Text.Contains("fix the first line");
        Click(0, 0, MouseButton.Right);
        steps &= anchor == null && building;
        bar.Press(Picture.Free);
        Click(70, 190);
        Point(97, 193);
        steps &= overlay.StepsShown == 0 && caption.Text.Contains("27.2 m") && bar.Explains(Picture.Curved).Contains("90 degrees");
        // A place without any track to show, because a depot stands there.
        Apply("depot", "add", "-150", "0");
        before = game.ToJson();
        Click(0, 0, MouseButton.Right);
        bar.Press(Picture.Straight);
        Click(-150, 0);
        Point(-250, 0);
        steps &= caption.Text.Contains("A depot stands") && overlay.Proposed == 0;
        bar.Press(Picture.Free);
        Take(null);
        return passed("Guiding lines snap, warn and go back", steps && game.ToJson() == before && !bar.IsLit(Laying.Free));
    }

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

    private bool Smoke()
    {
        bool Passed(string name, bool ok) { GD.Print($"{name} {ok}"); return ok; }
        int tracks = PineCrossing.Line.Spans.Length;
        paused = true;
        var home = camera.Transform;

        // Tiles together hold exactly the trees of one large sample, with and without the railway.
        bool Matches()
        {
            ShowScenery(true);
            var paths = showRails ? railway.Tracks.Select(Scenery.Of) : [];
            return scenery.Trees == ForestGenerator.Sample(Preview.World(game.Seed, true, [.. paths]), scenery.Bounds).Count();
        }
        bool tiled = Matches();
        int trees = scenery.Trees;
        Press(Key.R);
        tiled &= Matches() && scenery.Trees > trees;
        Press(Key.R);
        if (!Passed("Scenery tiles match one large sample", tiled && Matches() && scenery.Trees == trees && railway.Tracks.Length == tracks)) return false;

        // A small move keeps what is there. An edit replaces only the tiles it touches.
        int built = scenery.Builds;
        focus += new Vector3(1, 0, 0);
        PositionCamera();
        ShowScenery(true);
        bool kept = scenery.Builds == built;
        Apply("track", "build", "0", "60", "20", "60");
        ShowScenery(true);
        kept &= scenery.Builds > built && scenery.Builds - built <= 4;
        Apply("track", "undo");
        kept &= Matches() && scenery.Trees == trees;
        focus = Vector3.Zero;
        PositionCamera();
        if (!Passed("Scenery is rebuilt only where it changed", kept)) return false;

        if (!Passed("Objects on the ground stay few", scenery.Extras > 0 && scenery.Extras <= SceneryTiles.MostExtras)) return false;

        // Switching a layer of the picture never touches the game.
        string untouched = game.ToJson();
        bool switched = true;
        foreach (var key in new[] { Key.F1, Key.F2, Key.F4, Key.F5, Key.F6, Key.F8 })
        {
            Press(key);
            switched &= notice!.EndsWith("off");
            Press(key);
            switched &= notice!.EndsWith("on");
        }
        // These step through several choices and come back to the first.
        foreach (var (key, choices) in new[] { (Key.F3, 3), (Key.F7, 5), (Key.F9, WorldMaps.All.Count + 1), (Key.F10, MapStyles.Count) })
        {
            var kinds = new List<string>();
            for (int i = 0; i < choices * 2; i++) { Press(key); kinds.Add(notice!); }
            switched &= kinds.Distinct().Count() == choices && kinds.Take(choices).SequenceEqual(kinds.Skip(choices));
        }
        if (!Passed("Layers of the picture switch off and on", switched && game.ToJson() == untouched)) return false;

        // One second at normal speed is twenty ticks and at 10x two hundred. A long stall is dropped.
        Elapse(0.5);
        bool paced = game.Tick == 0;
        Press(Key.Space);
        Elapse(0.2);
        paced &= game.Tick == 4;
        Press(Key.Key4);
        Elapse(0.2);
        paced &= game.Tick == 44 && speed == 10;
        Elapse(100);
        paced &= game.Tick == 94;
        Press(Key.Key1);
        Press(Key.Space);
        Elapse(0.2);
        if (!Passed("Pause and speed controls", paced && paused && speed == 1 && game.Tick == 94)) return false;

        // Every tool can be taken and put down in the toolbar, one at a time. The keys do the same.
        bool Lit(Tool? only) => Enum.GetValues<Tool>().All(t => bar.IsLit(t) == (t == only)) && tool == only;
        bool handy = Lit(null) && !bar.Press(Picture.Station);
        foreach (var (icon, wanted, key) in new[] { (Picture.Track, Tool.Track, Key.B), (Picture.Signal, Tool.Signals, Key.S), (Picture.Depot, Tool.Depots, Key.D), (Picture.Remove, Tool.Remove, Key.X) })
        {
            handy &= bar.Press(icon) && Lit(wanted);
            Press(key);
            handy &= Lit(null);
        }
        handy &= bar.Press(Picture.Signal) && bar.Press(Picture.Depot) && Lit(Tool.Depots);
        Click(0, 0, MouseButton.Right);
        handy &= Lit(null) && bar.Press(Picture.Options) && optionPanel.Visible && bar.Press(Picture.Options) && !optionPanel.Visible;
        Look(50, 50, 100);
        handy &= bar.Press(Picture.Map) && zoom > 500 && bar.Press(Picture.Home) && zoom == 65 && bar.Press(Picture.Pause) && !paused && bar.Press(Picture.Pause) && paused;
        handy &= bar.Hint == "" && bar.Explains(Picture.Depot).Contains("Depots (D)");
        if (!Passed("Take tools and move the view with the toolbar", handy)) return false;

        // Nothing on the screen looks as if time ran while it stands still, and a report opens as the same game.
        Refresh();
        bool stands = pausePanel.Visible && !bar.IsSpeedLit;
        bar.Press(Picture.Pause);
        Refresh();
        stands &= !pausePanel.Visible && bar.IsSpeedLit;
        bar.Press(Picture.Pause);
        string? written = WriteReport();
        if (written != null)
        {
            string text = File.ReadAllText(written);
            stands &= Session.FromJson(text).ToJson() == game.ToJson() && !text.Contains(OS.GetUserDataDir()) && ErrorLog.WithoutFolders(@"at X in C:\Users\Some One\a\Main.cs:3") == "at X in Main.cs:3" &&
                ErrorLog.WithoutFolders("(/home/some/Main.cs:3) 1 / 2") == "(Main.cs:3) 1 / 2";
            File.Delete(written);
        }
        if (!Passed("Pause is plain and a report holds the game", stands && written != null)) return false;

        // Moving the mouse shows what a click would do and changes nothing.
        Press(Key.B);
        Look(0, 60, 160);
        string before = game.ToJson();
        Click(-50, 55);
        void Hover(int x, int z) { lastCursor = null; PreviewBuild(camera.UnprojectPosition(new Vector3(x, LandHeight(x, z), z))); }
        Hover(-10, 55);
        bool preview = caption.Text.Contains("40.0 m");
        Hover(-46, 55);
        preview &= caption.Text.Contains("Minimum length");
        if (!Passed("Preview explains without building", preview && game.ToJson() == before)) return false;
        Click(-46, 55);
        bool refused = railway.Tracks.Length == tracks && notice!.Contains("Minimum length");
        Click(-10, 55);
        Click(30, 75);
        bool chained = railway.Tracks.Length == tracks + 2 && railway.Tracks[^1].Start != null && railway.Tracks[^1].Path.Spans[0].Curvature != 0;
        Press(Key.Z);
        Press(Key.Z);
        if (!Passed("Lay connected track and undo it", refused && chained && game.ToJson() == before)) return false;

        BuildLoop();
        Hover(0, 200);
        bool one = railway.Tracks.Length == tracks + 5 && railway.Map.BlockCount == 2 && overlay.ColorsShown == 2;
        SignalLoop();
        Hover(0, 200);
        bool four = railway.Signals.Length == 4 && posts.Showing == 4 && railway.Map.BlockCount == 5 && overlay.ColorsShown == 5;
        if (!Passed("Signals turn one passing loop into four blocks", one && four)) return false;

        // Two-way, one-way, the other way, gone. Exactly in place, even if the next click is a little off.
        var at = railway.Signals[0].At;
        bool Is(SignalWay way) => railway.Signals.Any(s => s.At == at && s.Way == way);
        bool cycle = Is(SignalWay.Both);
        Click(-74, 201);
        cycle &= Is(SignalWay.Forward);
        Click(-76, 199);
        cycle &= Is(SignalWay.Backward) && railway.Signals.Length == 4;
        Click(-75, 200);
        cycle &= railway.Signals.Length == 3 && posts.Showing == 3;
        Click(-75, 200);
        Click(-130, 200);
        bool junction = notice != null && notice.Contains("junction") && railway.Signals.Length == 4;
        if (!Passed("Clicks change and remove a signal", cycle && junction)) return false;

        // Signals protect the track under them until they are removed.
        var last = railway.Tracks[^1].Path;
        var spot = last.PointAt(last.LengthMm / 2);
        void ClickLast() => Click((int)Math.Round(spot.X), (int)Math.Round(spot.Y));
        ClickLast();
        int count = railway.Tracks.Length;
        bool locked = railway.Signals.Length == 5;
        Press(Key.Z);
        locked &= railway.Tracks.Length == count && notice!.Contains("Remove the signals");
        ClickLast();
        ClickLast();
        ClickLast();
        if (!Passed("Track with a signal cannot be undone", locked && railway.Signals.Length == 4)) return false;

        if (!SmokeTrains(Hover, Passed)) return false;

        // Construction does not depend on the scenery around the starting line.
        Press(Key.Escape);
        Press(Key.B);
        Press(Key.M);
        var screen = GetViewport().GetVisibleRect();
        foreach (int x in new[] { -PineCrossing.HalfWidth, PineCrossing.HalfWidth })
            foreach (int z in new[] { -PineCrossing.HalfHeight, PineCrossing.HalfHeight })
                if (!screen.HasPoint(camera.UnprojectPosition(new Vector3(x, LandHeight(x, z), z)))) return Passed("Map overview", false);
        Click(-550, 300);
        Click(550, 300);
        bool far = railway.Tracks[^1].Path.LengthMm == 1100000;
        Press(Key.Z);
        Look(3000, 1200, 260);
        Click(2900, 1200);
        Click(3100, 1200);
        ShowScenery(true);
        far &= railway.Tracks[^1].Path.LengthMm == 200000 && scenery.Bounds.Left > 600;
        Press(Key.Z);
        if (!Passed("Map overview, long track and remote construction", far && railway.Tracks.Length == count)) return false;

        // The same file format as the CLI, opened over a different game.
        string file = Path.Combine(Path.GetTempPath(), $"smoke-{Guid.NewGuid():N}.rail.json");
        try
        {
            SaveGame(file);
            string expected = game.ToJson();
            (game, stale) = (Session.PineCrossing(Seed, style: MapStyle.AutumnSteppe), true);
            Refresh();
            bool changed = posts.Showing == 0 && models.Vehicles == 0;
            // A game opens in its own style, whatever was shown before.
            Press(Key.F10);
            bool previewed = shown != game.Style;
            OpenGame(file);
            bool restored = game.ToJson() == expected && previewed && shown == game.Style && posts.Showing == 4 && paused && !building;
            File.WriteAllText(file, "{}");
            OpenGame(file);
            captionDue = 0;
            _Process(0);
            if (!Passed("Save, open and reject a broken file", changed && restored && game.ToJson() == expected &&
                caption.Text.Contains("not a railway save"))) return false;
        }
        finally { File.Delete(file); }

        Press(Key.Home);
        bool reset = camera.Transform.IsEqualApprox(home) && camera.Size == 65;
        _UnhandledInput(new InputEventMouseButton { Pressed = true, Position = new Vector2(400, 250), ButtonIndex = MouseButton.WheelUp });
        return Passed("Zoom and reset", reset && camera.Size < 65) && SmokeCurves(Passed) && SmokeMountains(Passed) && SmokeLakes(Passed) && SmokeGame(Passed) && SmokeWorkshop(Passed) && SmokeCraters(Passed);
    }

    private bool SmokeMountains(Func<string, bool, bool> passed)
    {
        OpenMountains("medium");
        bool opened = railway.Tracks.Length == 6 && scenery.Top > 40 &&
            scenery.Trees == ForestGenerator.Sample(Preview.World(game.Seed, false, rails.Paths, railway.Rules.Land), scenery.Bounds, railway.Land).Count();

        // A point under the mouse is the land that is seen there, and turning keeps it in the middle.
        foreach (float turn in new[] { -0.57f, 1, 2.6f, 4.2f })
            foreach (var (x, z) in new[] { (8233, 10356), (7965, 10349), (8420, 10560), (8150, 10600) })
            {
                Look(x, z, 300, turn);
                var middle = camera.UnprojectPosition(new Vector3(x, LandHeight(x, z), z));
                opened &= middle.DistanceTo(GetViewport().GetVisibleRect().GetCenter()) < 1 && OnLand(middle).DistanceTo(new(x, z)) < 0.5f;
            }
        // Nothing sticks out of the picture towards the camera.
        Look(8420, 10000, 1200);
        ShowScenery(true);
        opened &= camera.Position.DistanceTo(focus) - camera.Near >= zoom * 0.44f + top / Away.Normalized().Y;
        // Both ways to reset the view lead back to the mountains.
        foreach (var key in new[] { Key.Home, Key.M })
        {
            Look(0, 0, 100);
            Press(key);
            ShowScenery(true);
            var middle = OnLand(GetViewport().GetVisibleRect().GetCenter());
            opened &= middle.DistanceTo(new(opening.X, opening.Y)) < 1 && scenery.Top > 100;
        }
        if (!passed("Open mountains and point at slopes", opened)) return false;

        Look(8233, 10356, 300);
        ShowScenery(true);
        string before = game.ToJson();
        Press(Key.B);
        void Hover(int x, int z) { lastCursor = null; PreviewBuild(camera.UnprojectPosition(new Vector3(x, LandHeight(x, z), z))); }
        Click(8300, 10000);
        Hover(8420, 10000);
        bool built = caption.Text.Contains("Rock. Go");
        Click(0, 0, MouseButton.Right);
        Click(8000, 10420);
        Hover(8090, 10390);
        built &= caption.Text.Contains("Climbs 3.7 m") && game.ToJson() == before;
        Click(8090, 10390);
        var last = railway.Tracks[^1];
        built &= railway.Tracks.Length == 7 && last.StartHeightMm == railway.Land.HeightMm(8000, 10420) && last.EndHeightMm == railway.Land.HeightMm(8090, 10390);
        Press(Key.Z);
        Take(null);
        if (!passed("Build on hills and not on rock", built && railway.Tracks.Length == 6)) return false;

        Advance(900);
        bool climbed = models.Highest > 5 && models.Steepest > 0.01f;
        Advance(4000);
        return passed("A train crosses the hill", climbed && trains[0].Depot != null && trains[0].Depot != railway.Depots[0].Id);
    }

    private bool SmokeLakes(Func<string, bool, bool> passed)
    {
        // The lake of examples/lakes.rail. Track goes round it and nothing grows in it.
        NewGame(Seed, "medium", "none");
        Look(-400, -2200, 700);
        ShowScenery(true);
        var land = railway.Land;
        var grown = ForestGenerator.Sample(Preview.World(game.Seed, false, rails.Paths, railway.Rules.Land), scenery.Bounds, land).ToArray();
        bool wet = land.At(-400, -2200).Water && grown.Length > 0 && !grown.Any(t => land.At(t.X, t.Y).Water);
        void Hover(int x, int z) { lastCursor = null; PreviewBuild(camera.UnprojectPosition(new Vector3(x, LandHeight(x, z), z))); }
        string before = game.ToJson();
        Press(Key.B);
        Click(-700, -2200);
        Hover(-650, -2060);
        wet &= !caption.Text.Contains("Water");
        Hover(-200, -2200);
        wet &= caption.Text.Contains("Water. Go around it");
        Click(-200, -2200);
        wet &= game.ToJson() == before;
        Click(0, 0, MouseButton.Right);
        Take(null);
        return passed("Refuse track across a lake", wet);
    }

    private bool SmokeCraters(Func<string, bool, bool> passed)
    {
        OpenWorkshop(WorkshopKind.Craters, Mountains.Flat, Seed);
        ShowScenery(true);
        var shop = workshop!;
        // The cross in the middle of the picture lies on the land, also far below the plain.
        var land = Land;
        var (x, y, deep) = Enumerable.Range(0, 40000).Select(i => (X: opening.X + (i % 200 - 100) * 8, Y: opening.Y + (i / 200 - 100) * 8)).Select(p => (p.X, p.Y, land.At(p.X, p.Y).Height)).MinBy(p => p.Height);
        Look((int)x, (int)y, 200);
        ShowScenery(true);
        var seen = OnLand(GetViewport().GetVisibleRect().Size / 2);
        bool ok = deep < -12 && seen.DistanceTo(new((float)x, (float)y)) < 1 && railway.Land.IsFlat && !shop.Kind.Steps.Any(s => s.Knobs.Any(k => k.Get(shop.Design) < k.From || k.Get(shop.Design) > k.To));
        if (!passed("Look into a crater", ok)) return false;
        bool turned = shop.Kind.Steps.All(s => !s.Set(CraterDesign.Usual, !s.Get(CraterDesign.Usual)).Equals(CraterDesign.Usual) && s.Knobs.All(k =>
        {
            double was = k.Get(CraterDesign.Usual), to = was == k.To ? k.From : k.To;
            var next = k.Set(CraterDesign.Usual, to);
            return k.Get(next) == to && k.Set(next, was).Equals(CraterDesign.Usual) && shop.Kind.Read(shop.Kind.Write(next)).Equals(next);
        }));
        // Mountains have files of their own.
        try { shop.Kind.Read(WorkshopKind.Mountains.Write(MountainDesign.Usual)); turned = false; } catch (InvalidDataException) { }
        if (!passed("Sliders for craters", turned)) return false;
        shop.Use(new CraterDesign(CraterRecipe.Usual with { Impacts = false }));
        ShowScenery(true);
        bool flat = scenery.Top == 0 && Land.At(x, y).Height == 0;
        shop.Use(CraterDesign.Usual);
        Press(Key.C);
        Press(Key.M);
        ShowScenery(true);
        flat &= Land.At(x, y).Height == deep && scenery.InWideView && scenery.Top > 0;
        NewGame(Seed);
        ShowScenery(true);
        return passed("New games have craters", flat && workshop == null && ReferenceEquals(Land, railway.Land) && Land.Lowest < 0);
    }

    private bool SmokeWorkshop(Func<string, bool, bool> passed)
    {
        OpenWorkshop(WorkshopKind.Mountains, Mountains.Medium, Seed);
        ShowScenery(true);
        string before = game.ToJson();
        var shop = workshop!;
        // Compare shows exactly the land of the rules.
        shop.Compare();
        ShowScenery(true);
        float old = scenery.Top;
        bool Old() => Enumerable.Range(0, 400).All(i => Land.At(opening.X + i % 20 * 40, opening.Y + i / 20 * 40) == railway.Land.At(opening.X + i % 20 * 40, opening.Y + i / 20 * 40));
        bool same = old > 40 && Old();
        shop.Compare();
        ShowScenery(true);
        float usual = scenery.Top;
        // Every slider and switch changes only its own number, and a design survives its file.
        bool turned = same && !Old() && usual > 100 && shop.Kind.Steps.All(s => !s.Set(MountainDesign.Usual, !s.Get(MountainDesign.Usual)).Equals(MountainDesign.Usual) && s.Knobs.All(k =>
        {
            double was = k.Get(MountainDesign.Usual), to = was == k.To ? k.From : k.To;
            var next = k.Set(MountainDesign.Usual, to);
            return was >= k.From && was <= k.To && k.Get(next) == to && k.Set(next, was).Equals(MountainDesign.Usual) && shop.Kind.Read(shop.Kind.Write(next)).Equals(next);
        }));
        if (!passed("Sliders of the workshop", turned)) return false;

        var low = MountainDesign.Usual with { Land = MassifRecipe.Usual with { Height = 100 } };
        shop.Use(low);
        ShowScenery(true);
        bool changed = scenery.Top < usual - 20;
        float lower = scenery.Top;
        shop.Compare();
        ShowScenery(true);
        changed &= scenery.Top > lower && Old() && shop.Design.Equals(low);
        shop.Compare();
        ShowScenery(true);
        changed &= scenery.Top < old && !Old();
        if (!passed("Change and compare a design", changed)) return false;

        string file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.mountains.json");
        try
        {
            SaveDesign(file);
            shop.Use(MountainDesign.Usual);
            OpenDesign(file);
            bool kept = shop.Design.Equals(low);
            foreach (string wrong in new[] { "{}", "nonsense", shop.Kind.Write(low).Replace("\"BumpSize\": 165", "\"BumpSize\": 0"), shop.Kind.Write(low).Replace("BumpSize", "Bumpsize") })
            {
                File.WriteAllText(file, wrong);
                OpenDesign(file);
                kept &= shop.Design.Equals(low) && notice != null && notice.StartsWith("Could not open");
            }
            if (!passed("Save and open a design", kept)) return false;
        }
        finally { File.Delete(file); }

        // Only the workshop shows whole ranges. Trees and fine rock are left out there, and come back.
        Press(Key.M);
        ShowScenery(true);
        bool far = zoom > 5000 && scenery.InWideView && scenery.WideTriangles is > 10000 and < 1500000 && scenery.Top > 0;
        shop.Compare();
        ShowScenery(true);
        far &= scenery.InWideView && scenery.Top > 40;
        shop.Compare();
        Press(Key.Home);
        ShowScenery(true);
        far &= !scenery.InWideView && scenery.Trees > 0;
        if (!passed("See whole mountain ranges", far)) return false;

        // The rules never see the design, and nobody can build.
        Press(Key.B);
        bool apart = !building && game.ToJson() == before && railway.Land.Recipe == MountainRecipe.Game;
        Press(Key.N);
        ShowScenery(true);
        apart &= scenery.Top > 0;
        uint seed = game.Seed;
        NextSeed();
        apart &= game.Seed != seed && workshop!.Design.Equals(low) && Land.Recipe == low.Land;
        OpenMountains("low");
        ShowScenery(true);
        return passed("The workshop stays apart from the game", apart && workshop == null && ReferenceEquals(Land, railway.Land));
    }

    // The line of examples/game.rail from the first station to a coal mine and a steelworks. It fits the land of this one map, which has no lakes.
    private static readonly (int X, int Z)[] CoalLine = [(-244, -2110), (-899, -2613), (-925, -2628), (-1588, -2918)];

    // The first line of the game, built with the tools and buttons of the player.
    private void GameDemo()
    {
        NewGame(Seed, "none", "none");
        Press(Key.B);
        Look(-900, -2500, 1500);
        foreach (var (x, z) in CoalLine) Click(x, z);
        Click(0, 0, MouseButton.Right);
        Press(Key.T);
        Look(-870, -2591, 300);
        Click(-870, -2591);
        Look(-1560, -2906, 300);
        Click(-1560, -2906);
        Press(Key.D);
        Click(-1588, -2918);
        Take(null);
        inspector.Choose(trains[0].Id, null);
        Refresh();
        foreach (string button in new[] { "Add stop", "Add stop", "Add stop", "Use route", "Start" }) { inspector.Press(button); Refresh(); }
        Look(-870, -2570, 260);
    }

    private bool SmokeGame(Func<string, bool, bool> passed)
    {
        // Nothing grows where actors stand.
        NewGame(Seed, "none", "none");
        var sites = railway.Industry.Actors.Select(a => new Site(a.X, a.Y, Industry.Footprint)).ToArray();
        var wild = ForestGenerator.Sample(Preview.World(game.Seed, false, rails.Paths, railway.Rules.Land), scenery.Bounds, railway.Land).ToArray();
        bool begun = scenery.Trees == wild.Count(t => !sites.Any(s => s.Holds(t.X, t.Y))) && scenery.Trees < wild.Length;
        begun &= goalPanel.Visible && minimap.Visible && places.Actors == 13 && places.Stations == 1 && models.Sheds == 1 && goal.Text.Contains("0 / 10") && goal.Text.Contains("40 t");
        if (!passed("Start the game beside the own farm", begun)) return false;

        // The price stands beside the pointer, and track that is too dear stays a preview.
        void Hover(int x, int z) { lastCursor = null; PreviewBuild(camera.UnprojectPosition(new Vector3(x, LandHeight(x, z), z))); }
        string before = game.ToJson();
        Press(Key.B);
        Look(-1500, -3300, 5000);
        Click(-244, -2110);
        Hover(-899, -2613);
        bool priced = overlay.Price == "9" && overlay.Affordable && caption.Text.Contains("Click to place");
        Hover(-3846, -4876);
        priced &= !overlay.Affordable;
        Click(-3846, -4876);
        priced &= game.ToJson() == before;
        Click(0, 0, MouseButton.Right);
        Take(null);
        if (!passed("Show the price of track beside the pointer", priced)) return false;

        GameDemo();
        var industry = railway.Industry;
        bool routed = places.Stations == 3 && railway.Tracks.Length == 4 && trains[0] is { Mode: TrainMode.Running, Cars: [2, 1, 0] } &&
            trains[0].Route.Select(Session.TextOf).SequenceEqual(["1+food", "2-food+coal", "3-coal-iron-scrap+steel"]);
        for (int i = 0; i < 700 && models.Loaded == 0; i++) Advance(10);
        routed &= models.Loaded == 2 && trains[0].Cargo.SequenceEqual([40, 0, 0, 0, 0]);
        // Clicks open the mine and the station beside it.
        Look(-940, -2550, 50);
        Release(-940, -2550);
        routed &= inspector.Actor == 2 && inspector.Text.Contains("Makes 20 t of coal");
        var stock = railway.PoseAt(railway.Stations[0].At);
        Look((int)stock.X, (int)stock.Y, 100);
        Release((int)stock.X, (int)stock.Y);
        routed &= inspector.Station == 1 && inspector.Actor == null;
        if (!passed("Trade food for coal with typed wagons", routed)) return false;

        // A larger city shows a bar for each need, looks different and tells when it grows. A locomotive costs steel.
        string small = game.ToJson();
        var larger = System.Text.Json.Nodes.JsonNode.Parse(small)!;
        var town = larger["Railway"]!["Industry"]!["Actors"]![4]!;
        (town["Size"], town["Fed"]![0]) = (5, 5900);
        town["Fed"]![3] = 5900;
        Start(Session.FromJson(larger.ToJsonString()));
        inspector.Choose(null, null, 5);
        Refresh();
        bool grows = inspector.Text.Contains("Has grown 5 times") && inspector.Text.Contains("59 of 60 t of coal") && !inspector.Text.Contains("steel") && places.Smoking == 3 && notice?.Contains("has grown") != true;
        (town["Size"], town["Fed"]![0]) = (6, 0);
        town["Fed"]![3] = 0;
        Start(Session.FromJson(larger.ToJsonString()));
        inspector.Choose(null, null, 5);
        Refresh();
        grows &= inspector.Text.Contains("0 of 20 t of steel") && places.Smoking == 3;
        Start(Session.FromJson(small));
        Apply("train", "create", "1");
        inspector.Choose(trains[^1].Id, null);
        Refresh();
        int saved = railway.SteelFrom(0);
        grows &= inspector.Press("Engine") == saved >= Railway.LocomotiveSteel && railway.SteelFrom(0) == saved - (saved >= Railway.LocomotiveSteel ? Railway.LocomotiveSteel : 0);
        Refresh();
        Start(Session.FromJson(small));
        Refresh();
        industry = railway.Industry;
        if (!passed("Show a growing city and the price of a locomotive", grows)) return false;

        // One stop of the route gets other orders, and a wagon costs steel.
        Apply("train", "send", "1", "1");
        for (int i = 0; i < 1000 && trains[0].Mode != TrainMode.Idle; i++) Advance(10);
        inspector.Choose(1, null);
        Refresh();
        int steel = railway.SteelFrom(0);
        foreach (string button in new[] { "MoreFlat", "Change", "Coal mine" }) { inspector.Press(button); Refresh(); }
        bool ordered = trains[0].Cars.SequenceEqual([2, 1, 1]) && railway.SteelFrom(0) == steel - Railway.WagonSteel;
        foreach (string button in new[] { "S2 Coal mine", "UnloadFood", "LoadIron", "Use route" }) { ordered &= inspector.Press(button); Refresh(); }
        ordered &= Session.TextOf(trains[0].Route[1]) == "2+coal+iron" && trains[0].Mode == TrainMode.Idle;
        if (!passed("Buy a wagon and change what a stop does", ordered)) return false;

        // A new contract announces itself and is accepted in the panel.
        for (int i = 0; i < 2000 && industry.Contracts.IsEmpty; i++) Advance(10);
        bool told = contracts.Announced && !contracts.Open && contracts.Press("Show");
        Refresh();
        told &= contracts.Open && !contracts.Announced && contracts.Press("Accept") && industry.Contracts[0].Stage == ContractStage.Taken;
        Refresh();
        told &= contracts.Press(industry.Find(industry.Contracts[0].Actor)!.Kind.Title()) && inspector.Actor == industry.Contracts[0].Actor;
        Press(Key.C);
        told &= !contracts.Open;
        if (!passed("Announce, list and accept a contract", told)) return false;

        // Two cards from the hand of a changed save. A wrong target explains itself and keeps the card.
        var node = System.Text.Json.Nodes.JsonNode.Parse(game.ToJson())!;
        node["Railway"]!["Industry"]!["Hand"] = new System.Text.Json.Nodes.JsonArray("People", "Wagons");
        node["Railway"]!["Industry"]!["Offers"] = System.Text.Json.Nodes.JsonNode.Parse("""[{"Cards":["Track","Faster","Longer"]}]""");
        node["Railway"]!["Industry"]!["OffersMade"] = 1;
        Start(Session.FromJson(node.ToJsonString()));
        Refresh();
        industry = railway.Industry;
        bool played = cards.OnOffer == 3 && cards.InHand == 2;
        cards.Take(1);
        played &= cards.OnOffer == 0 && cards.InHand == 3;
        void Drop(int card, int x, int z) { Look(x, z, 50); cards.Drag(card, camera.UnprojectPosition(new Vector3(x, LandHeight(x, z) + 4, z))); }
        Drop(1, -90, -1993);
        played &= cards.InHand == 3 && notice!.Contains("Drop this card");
        Drop(1, -940, -2550);
        played &= cards.InHand == 2 && industry.Find(2)!.People == 1 && goal.Text.Contains("1 / 10");
        Drop(1, -90, -1993);
        played &= cards.Asking && cards.InHand == 2;
        cards.Pick(WagonKind.Covered);
        played &= !cards.Asking && cards.InHand == 1 && industry.SpareWagons.SequenceEqual([0, 2, 0]) && goal.Text.Contains("2 covered wagons");
        Drop(1, -90, -1993);
        played &= cards.InHand == 0 && goal.Text.Contains("1,020 m of track");
        if (!passed("Choose a card and drag cards onto their targets", played)) return false;

        // Remove track anywhere. A drag takes only a stretch and the right button lets go without removing anything.
        Press(Key.B);
        Look(1700, 1600, 900);
        foreach (var (x, z) in new[] { (1500, 1300), (1700, 1300), (1900, 1350) }) Click(x, z);
        Click(0, 0, MouseButton.Right);
        Press(Key.X);
        Hover(1600, 1300);
        bool removed = railway.Tracks.Length == 6 && caption.Text.Contains("Click to remove 200.0 m");
        void Drag(int x, int u, int z, bool finish)
        {
            Click(x, z);
            Hover(u, z);
            removed &= caption.Text.Contains("Release to remove");
            if (!finish) { Click(u, z, MouseButton.Right); return; }
            _UnhandledInput(new InputEventMouseButton { Pressed = false, ButtonIndex = MouseButton.Left, Position = camera.UnprojectPosition(new Vector3(u, LandHeight(u, z), z)) });
        }
        long all = industry.SpareTrackMm;
        Drag(1540, 1640, 1300, false);
        removed &= industry.SpareTrackMm == all && tool == Tool.Remove;
        Look(1600, 1300, 250);
        Drag(1540, 1640, 1300, true);
        removed &= railway.Tracks.Length == 7 && Math.Abs(industry.SpareTrackMm - all - 100_000) < 8000;
        // Track that leads to a station gives back steel.
        Look(-570, -2360, 400);
        Click(-571, -2362);
        Hover(-400, -2230);
        removed &= overlay.Price == "+2";
        Click(0, 0, MouseButton.Right);
        Look(-870, -2591, 300);
        Release(-870, -2591);
        removed &= railway.Tracks.Length == 7 && notice!.Contains("station");
        Press(Key.T);
        Hover(-870, -2591);
        removed &= overlay.CirclesShown == 13 && caption.Text.Contains("Click to remove it");
        Click(-870, -2591);
        removed &= railway.Stations.Length == 3 && notice!.Contains("Train 1 stops here");
        Take(null);
        var middle = GetViewport().GetVisibleRect().GetCenter();
        minimap._GuiInput(new InputEventMouseButton { Pressed = true, ButtonIndex = MouseButton.Left, Position = new(118, 118) });
        removed &= OnLand(middle).DistanceTo(new(-870, -2591)) > 1000;
        string state = game.ToJson();
        for (int i = 0; i < 5; i++) Refresh();
        return passed("Remove track and stations, and look around on the small map", removed && game.ToJson() == state && Session.FromJson(state).ToJson() == state);
    }

    // Starts and ends in the builder with the loop from BuildLoop and no depots.
    private bool SmokeTrains(Action<int, int> hover, Func<string, bool, bool> passed)
    {
        string before = game.ToJson();
        if (tool != Tool.Depots) Press(Key.D);
        hover(0, 200);
        bool placed = caption.Text.Contains("open end") && overlay.MarksShown == railway.OpenEnds.Count() && overlay.MarksShown >= 2;
        hover(-180, 200);
        placed &= caption.Text.Contains("Click to place a depot") && game.ToJson() == before;
        Click(-180, 200);
        Click(180, 200);
        hover(180, 200);
        placed &= railway.Depots.Length == 2 && models.Sheds == 2 && caption.Text.Contains("Click to remove it");
        Click(180, 200);
        placed &= railway.Depots.Length == 1 && models.Sheds == 1;
        Click(180, 200);
        Take(null);
        if (!passed("Place and remove depots", placed && railway.Depots.Length == 2 && models.Sheds == 2)) return false;

        // A click opens a depot, a drag does not.
        Look(0, 214, 260);
        Release(-174, 200);
        int west = railway.Depots[0].Id, east = railway.Depots[1].Id;
        bool opened = inspector.Depot == west && inspector.Visible && inspector.Text.Contains("Empty");
        Release(0, 120);
        opened &= inspector.Depot == null && !inspector.Visible;
        bool sent = Assemble(west, 2) && Assemble(east, 2);
        int first = trains[^2].Id, second = trains[^1].Id;
        if (!passed("Assemble and send trains", opened && sent && trains.All(t => t is { Mode: TrainMode.Running, Locomotive: true, Wagons: 2 }))) return false;

        // The picture follows the trains, between ticks as well, and never moves them.
        Advance(500);
        var view = trains.Single(t => t.Id == first);
        bool shown = models.Vehicles == 6 && posts.Red > 0 && inspector.Train == second && inspector.Text.Contains("km/h");
        string still = game.ToJson();
        var spot = railway.PoseInTrain(first, 6500)!.Value;
        Release((int)Math.Round(spot.X), (int)Math.Round(spot.Y));
        shown &= inspector.Train == first && game.ToJson() == still && view.SpeedUm > 0;
        shown &= inspector.Press("Stop");
        Advance(400);
        shown &= inspector.Text.Contains("Stopped") && trains.Single(t => t.Id == first).SpeedUm == 0;
        Press(Key.S);
        Click(75, 200);
        shown &= notice != null && notice.Contains("occupies") && railway.Signals.Length == 4;
        Press(Key.Escape);
        inspector.Choose(first, null);
        Refresh();
        shown &= inspector.Press("Start");
        Advance(4000);
        if (!passed("Trains move, stop, continue and arrive", shown && models.Vehicles == 0 && posts.Red == 0 &&
            trains.Single(t => t.Id == first).Depot == east && trains.Single(t => t.Id == second).Depot == west)) return false;

        // Removing asks twice.
        foreach (int id in new[] { first, second })
        {
            inspector.Choose(id, null);
            Refresh();
            bool asked = inspector.Press("Remove train") && trains.Any(t => t.Id == id);
            Refresh();
            if (!asked || !inspector.Press("Remove for good?")) return passed("Remove trains", false);
        }
        Press(Key.D);
        Click(-180, 200);
        Click(180, 200);
        Press(Key.S);
        return passed("Remove trains and depots", railway.TrainCount == 0 && railway.Depots.IsEmpty && !inspector.Visible && models.Sheds == 0);
    }
}
