using Godot;
using System;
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
        Pressed = true, ButtonIndex = button, Position = camera.UnprojectPosition(new Vector3(x, 0, z))
    });

    private void Look(int x, int z, float size, float turn = -0.24f)
    {
        (focus, zoom, yaw) = (new Vector3(x, 0, z), size, turn);
        PositionCamera();
    }

    private void RunArguments(string[] args)
    {
        if (args is ["--open", var saved]) OpenGame(saved);
        if (args.Contains("--overview")) Press(Key.M);
        if (args.Contains("--loop-demo"))
        {
            ToggleBuilder();
            BuildLoop();
            SignalLoop();
        }
        if (!args.Contains("--smoke")) return;
        bool ok = Smoke();
        GD.Print($"Smoke check {(ok ? "passed" : "failed")}");
        GetTree().Quit(ok ? 0 : 1);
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

    private void SignalLoop()
    {
        Press(Key.S);
        foreach (var (x, z) in new[] { (-75, 200), (75, 200), (-45, 228), (45, 228) }) Click(x, z);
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
            var paths = showRails ? railway.Tracks.Select(t => t.Path) : [];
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

        // Moving the mouse shows what a click would do and changes nothing.
        ToggleBuilder();
        Look(0, 60, 160);
        string before = game.ToJson();
        Click(-50, 55);
        void Hover(int x, int z) { lastCursor = null; PreviewBuild(camera.UnprojectPosition(new Vector3(x, 0, z))); }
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

        // Construction does not depend on the scenery around the starting line.
        Press(Key.Escape);
        Press(Key.M);
        var screen = GetViewport().GetVisibleRect();
        foreach (int x in new[] { -PineCrossing.HalfWidth, PineCrossing.HalfWidth })
            foreach (int z in new[] { -PineCrossing.HalfHeight, PineCrossing.HalfHeight })
                if (!screen.HasPoint(camera.UnprojectPosition(new Vector3(x, 0, z)))) return Passed("Map overview", false);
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
            game = Session.PineCrossing(Seed);
            Refresh();
            bool changed = posts.Showing == 0;
            OpenGame(file);
            bool restored = game.ToJson() == expected && posts.Showing == 4 && paused && !building;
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
        return Passed("Zoom and reset", reset && camera.Size < 65);
    }
}
