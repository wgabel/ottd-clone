using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

public partial class Main : Node3D
{
    private readonly Camera3D camera = new() { Projection = Camera3D.ProjectionType.Orthogonal, Far = 4000 };
    private readonly Label caption = new();
    private Session game = Session.PineCrossing(Seed);
    private TrackBuilder builder => game.Tracks;
    private Transport.World.Window scenery = Preview.Bounds;
    private readonly BuildOverlay overlay = new() { Visible = false };
    private bool building, turnout, loopTool, openedConstruction;
    private BuildPoint? anchor;
    private Vector2? lastCursor;
    private Node3D? scene;
    private bool railway = true;
    private float yaw = -0.57f, zoom = 65;
    private Vector3 focus;
    private const uint Seed = 12345;
    // Elapsed real time becomes whole ticks. The remainder only places trains between two ticks for drawing.
    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    private double fraction;
    private bool paused;
    private int speed = 1;
    private ImmutableArray<TrainView> trains = [];
    private readonly Dictionary<int, Node3D> models = new();
    private readonly LoopSignals posts = new();
    private readonly GameBar bar = new();
    private FileDialog files = null!;
    private int followed = 1;
    private string? notice;
    private ulong noticeUntil;
    private bool follow = true;
    // Whether the player has done anything in this game, and whether that is saved.
    private bool touched, edited;
    private long keptTick;
    private readonly ConfirmationDialog confirm = new() { Title = "Unsaved game", OkButtonText = "Continue without saving" };
    private Action? leaving;
    private ulong captionDue;

    public override void _Ready()
    {
        AddChild(camera);
        camera.Current = true;
        PositionCamera();
        var sun = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-44, 62, 0), ShadowEnabled = true,
            LightColor = new Color("ffe6bf"), LightEnergy = 1.35f, DirectionalShadowMaxDistance = 360
        };
        AddChild(sun);
        AddChild(new WorldEnvironment { Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("c6e5ec"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("dceaff"), AmbientLightEnergy = 0.37f,
            SsaoEnabled = true, SsaoRadius = 1.6f, GlowEnabled = true,
            TonemapMode = Godot.Environment.ToneMapper.Aces, TonemapExposure = 0.62f
        }});
        var panel = new PanelContainer { Position = new Vector2(18, 18) };
        panel.AddThemeStyleboxOverride("panel", GameBar.Panel("142638ed"));
        panel.AddChild(caption);
        AddChild(overlay);
        AddChild(panel);
        AddChild(posts);
        AddChild(bar);
        bar.PauseToggled += () => paused = !paused;
        bar.SpeedChosen += chosen => { speed = chosen; paused = false; };
        bar.OpenRequested += AskToOpen;
        bar.TrainToggled += ToggleTrain;
        bar.SaveRequested += () => AskForFile(true);
        files = new FileDialog { Access = FileDialog.AccessEnum.Filesystem, Filters = ["*.rail.json;Railway saves", "*.json;JSON files"], UseNativeDialog = true };
        files.FileSelected += file => { if (files.FileMode == FileDialog.FileModeEnum.SaveFile) SaveGame(file); else OpenGame(file); };
        AddChild(files);
        AddChild(confirm);
        confirm.Confirmed += () => leaving?.Invoke();
        GetTree().AutoAcceptQuit = false;
        // Open in the middle of the first journey.
        game.Run(223);
        int count = ShowScene(true);
        var args = OS.GetCmdlineUserArgs();
        if (args is ["--open", var saved]) OpenGame(saved);
        if (args is ["--at-tick", var value] && long.TryParse(value, out long tick) && tick >= 0)
        {
            game = Session.PineCrossing(Seed);
            paused = true;
            Advance(tick);
        }
        if (args.Contains("--overview"))
            _UnhandledInput(new InputEventKey { Pressed = true, Keycode = Key.M });
        bool signalDemo = args.Contains("--signals-demo");
        if (signalDemo || args.Contains("--loop-demo") || args.Contains("--turnout-demo") || args.Contains("--build-demo") || args.Contains("--dispatch-demo") || args.Contains("--smoke"))
        {
            void Click(int x, int z) => _UnhandledInput(new InputEventMouseButton
            {
                Pressed = true, ButtonIndex = MouseButton.Left,
                Position = camera.UnprojectPosition(new Vector3(x, 0, z))
            });
            ToggleBuilder();
            focus = new Vector3(-10, 0, 40);
            PositionCamera();
            void Press(Key key) => _UnhandledInput(new InputEventKey { Pressed = true, Keycode = key });
            void BuildLoop()
            {
                focus = new Vector3(0, 0, 210);
                yaw = -0.24f;
                zoom = 250;
                PositionCamera();
                Click(-180, 200);
                Click(180, 200);
                Press(Key.L);
                Click(0, 198);
            }
            if (signalDemo || args.Contains("--loop-demo"))
            {
                BuildLoop();
                Apply("train", "add");
                int first = game.Tracks.Traffic.Trains[^1].Id;
                if (signalDemo) Apply("train", "add", "--at", "end", "--delay-ticks", "160");
                else Apply("train", "add", "--at", "end");
                Press(Key.B);
                (followed, follow) = (first, true);
                zoom = 120;
                Advance(signalDemo ? 350 : 270);
                return;
            }
            if (args.Contains("--turnout-demo"))
            {
                BuildFork();
                return;
            }
            void BuildFork()
            {
                focus = new Vector3(0, 0, 60);
                zoom = 110;
                PositionCamera();
                Click(-65, 60);
                Click(65, 60);
                Press(Key.J);
                Click(0, 60);
                Click(40, 80);
                _UnhandledInput(new InputEventMouseButton { Pressed = true, ButtonIndex = MouseButton.Right });
            }
            Click(-50, 55);
            Click(-10, 55);
            Click(30, 75);
            if (args.Contains("--build-demo")) return;
            if (args.Contains("--dispatch-demo"))
            {
                Press(Key.T);
                Press(Key.B);
                follow = true;
                return;
            }
            if (!Smoke()) { GetTree().Quit(1); return; }

            bool Smoke()
            {
                bool Passed(string name, bool ok) { GD.Print($"{name} {ok}"); return ok; }
                Node3D Middle(int id) => models[id].GetChild<Node3D>(2);
                TrainView Train(int id) => trains.Single(t => t.Id == id);
                paused = true;
                fraction = 0;
                var steady = models[1].GetChild<Node3D>(2).Position;
                _Process(0.5);
                if (!Passed("Pause stops every tick", game.Tick == 223 && Middle(1).Position == steady)) return false;

                // Drawing between ticks moves the picture and nothing else.
                string before = game.ToJson();
                fraction = 0.5;
                Refresh();
                float half = Middle(1).Position.DistanceTo(steady);
                bool interpolated = Math.Abs(half - 0.25f) < 0.01f && game.ToJson() == before;
                fraction = 0;
                Advance(1);
                interpolated &= Math.Abs(Middle(1).Position.DistanceTo(steady) - 0.5f) < 0.01f;
                if (!Passed("Smooth movement between ticks", interpolated)) return false;

                // One second at normal speed is twenty ticks and at 10x two hundred.
                long start = game.Tick;
                paused = false;
                Elapse(0.2);
                bool paced = game.Tick - start == 4;
                Press(Key.Key4);
                Elapse(0.2);
                paced &= game.Tick - start == 44 && speed == 10;
                // A long stall is dropped instead of being simulated in one frame.
                Elapse(100);
                paced &= game.Tick - start == 44 + 50;
                Press(Key.Space);
                Elapse(0.2);
                paced &= paused && game.Tick - start == 94;
                Press(Key.Key1);
                Press(Key.Space);
                fraction = 0;
                if (!Passed("Speed controls", paced && paused && speed == 1)) return false;

                // A 118 m line with a second train.
                Press(Key.T);
                Advance(30);
                if (!Passed("Train on a built line", builder.Paths.Length == 6 && trains.Length == 2 && building &&
                    Train(2).State == TrainState.Moving && Middle(2).Position.Z > 55)) return false;
                Press(Key.Z);
                bool locked = Unsaved && builder.Paths.Length == 6 && notice != null;
                Press(Key.X);
                Press(Key.Z);
                Press(Key.Z);
                if (!Passed("Construction, recall and undo", locked && builder.Paths.Length == 4 && models.Count == 1)) return false;
                BuildFork();
                Press(Key.C);
                Press(Key.C);
                bool main = builder.RouteCount == 3 && builder.LatestLengthMm == 130000;
                Press(Key.C);
                bool branch = builder.LatestLengthMm < 120000;
                Press(Key.T);
                Advance(94);
                if (!Passed("Train on a branch", main && branch && trains.Length == 2 && Middle(3).Position.Z > 61)) return false;
                Press(Key.X);
                Press(Key.Z);
                Press(Key.Z);
                Press(Key.M);
                var screen = GetViewport().GetVisibleRect();
                foreach (int x in new[] { -PineCrossing.HalfWidth, PineCrossing.HalfWidth })
                foreach (int z in new[] { -PineCrossing.HalfHeight, PineCrossing.HalfHeight })
                {
                    var corner = new Vector3(x, 0, z);
                    if (!screen.HasPoint(camera.UnprojectPosition(corner)) || camera.IsPositionBehind(corner)) return false;
                }
                Click(-550, 300);
                Click(550, 300);
                bool long1 = builder.LatestLengthMm == 1100000;
                Press(Key.Z);
                focus = new Vector3(3000, 0, 1200);
                PositionCamera();
                Click(2900, 1200);
                Click(3100, 1200);
                bool remote = builder.LatestLengthMm == 200000 && scenery.Left > 600;
                Press(Key.Z);
                Press(Key.M);
                if (!Passed("Map overview, long track and remote construction", long1 && remote && builder.Paths.Length == 4)) return false;

                BuildLoop();
                Apply("train", "add");
                Apply("train", "add", "--at", "end", "--delay-ticks", "160");
                bool full = trains.Length == 3 && !Apply("train", "add") && notice!.Contains("in the way");
                // Train 4 needs 147.5 m, or 295 ticks, to the middle of the loop.
                Advance(295);
                bool held = posts.Showing == 2 && posts.Clear == 0 && Train(4).State == TrainState.Waiting &&
                    Math.Abs(Middle(4).Position.X) < 0.01f && Math.Abs(Middle(4).Position.Z - 200) < 0.01f;
                while (Train(4).State == TrainState.Waiting && game.Tick < 5000) Advance(1);
                bool released = posts.Clear == 1 && Middle(5).Position.Z < 190;
                if (!Passed("Several trains, waiting and signals", full && held && released)) return false;

                // Stop a train, build around it and send it over the longer railway.
                (followed, follow) = (4, false);
                Press(Key.S);
                var parked = Middle(4).Position;
                Advance(400);
                bool stays = Train(4).State == TrainState.Held && Middle(4).Position == parked;
                Click(180, 200);
                Click(300, 200);
                bool grown = builder.LatestLengthMm == 480000 && builder.Paths.Length == 7;
                Press(Key.G);
                Press(Key.S);
                Advance(60);
                bool sent = Train(4).State != TrainState.Held && Train(4).Path.LengthMm > 250000;
                Apply("train", "remove", "5");
                Advance(3000);
                if (!Passed("Stop a train, build around it and send it on", stays && grown && sent && Train(4).Trips > 0)) return false;

                // The same file format as the CLI, opened over a different game.
                string file = Path.Combine(Path.GetTempPath(), $"smoke-{Guid.NewGuid():N}.rail.json");
                try
                {
                    SaveGame(file);
                    string expected = game.ToJson();
                    Press(Key.X);
                    Advance(50);
                    bool changed = trains.Length == 1 && Unsaved;
                    OpenGame(file);
                    bool restored = game.ToJson() == expected && trains.Length == 2 && !Unsaved && paused && models[4].Visible;
                    File.WriteAllText(file, "{}");
                    OpenGame(file);
                    captionDue = 0;
                    _Process(0);
                    bool told = paused && caption.Text.Contains("not a railway save");
                    if (!Passed("Save, open and reject a broken file", changed && restored && game.ToJson() == expected && told)) return false;
                }
                finally { File.Delete(file); }
                game = Session.PineCrossing(Seed);
                (followed, follow) = (1, false);
                notice = null;
                ShowScene(true);
                if (building) Press(Key.B);
                Press(Key.Home);
                return true;
            }
        }
        if (args.Contains("--smoke"))
        {
            var savedPose = camera.Transform;
            _UnhandledInput(new InputEventMouseButton { Pressed = true, Position = new Vector2(400, 250),
                ButtonIndex = MouseButton.WheelUp });
            bool zoomed = camera.Size < 65;
            _UnhandledInput(new InputEventKey { Pressed = true, Keycode = Key.Home });
            bool reset = camera.Transform.IsEqualApprox(savedPose) && camera.Size == 65;
            int restored = ShowScene(false);
            int repeated = ShowScene(true);
            // The 223 m journey takes 446 ticks, followed by 60 at the platform.
            var middle = models[1].GetChild<Node3D>(2);
            Advance(446);
            bool arrived = trains[0].State == TrainState.Stopped &&
                Math.Abs(middle.Position.X - PineCrossing.Line.PointAt(255500).X) < 0.001;
            captionDue = 0;
            _Process(0);
            arrived &= caption.Text.Contains("Departs in 3.0s");
            Advance(60 + 223);
            bool moved = arrived && middle.Position.Length() < 0.001f &&
                Math.Abs(middle.Rotation.Y - models[1].GetChild<Node3D>(0).Rotation.Y) > 0.2f;
            GD.Print($"Train arrival and return {moved}");
            bool ok = moved && zoomed && reset && count == 3092 && restored == 3163 && repeated == count;
            GD.Print($"Preview trees {count} / {restored} / {repeated}, zoom {zoomed}, reset {reset}");
            GetTree().Quit(ok ? 0 : 1);
        }
    }

    private int ShowScene(bool show)
    {
        railway = show;
        if (scene != null) { RemoveChild(scene); scene.QueueFree(); }
        scene = new Node3D();
        AddChild(scene);
        var world = Preview.World(game.Seed, builder.Rules.PineForest, show ? builder.Paths : []);
        // Platforms belong to the starting line and disappear with it.
        bool station = show && builder.Rules.PineForest && builder.Paths.Length >= PineCrossing.Line.Spans.Length &&
            builder.Paths.Take(PineCrossing.Line.Spans.Length).Select(p => p.Spans[0]).SequenceEqual(PineCrossing.Line.Spans);
        int count = Diorama.Build(scene, world, scenery, station ? builder.Rules.HalfTrainMm : null);
        Refresh();
        return count;
    }

    // Turns real time into whole ticks. A frame never makes up for more than a quarter of a second.
    private void Elapse(double seconds)
    {
        // The panel and trains still answer to the player while the game is paused.
        if (paused) { Refresh(); return; }
        fraction += Math.Min(seconds, 0.25) * speed * GameTime.TicksPerSecond;
        // Tolerate binary rounding so that 0.2 s is exactly four ticks.
        long ticks = (long)(fraction + 1e-9);
        fraction = Math.Max(0, fraction - ticks);
        Advance(ticks);
    }

    private void Advance(long ticks)
    {
        if (ticks > 0) game.Run(ticks);
        Refresh();
    }

    // Matches the picture to the game. Reads only.
    private void Refresh()
    {
        trains = builder.Traffic.Trains;
        foreach (int id in models.Keys.Where(id => trains.All(t => t.Id != id)).ToArray())
        {
            models[id].QueueFree();
            models.Remove(id);
        }
        foreach (var train in trains)
        {
            if (!models.TryGetValue(train.Id, out var model))
            {
                models.Add(train.Id, model = Diorama.CreateTrain(train.Id, builder.Rules.Cars));
                AddChild(model);
            }
            model.Visible = railway;
            Diorama.PlaceTrain(model, builder.Rules, train.Path, train.CentreAt(fraction));
        }
        posts.Display(builder.Traffic.Signals);
        posts.Visible = railway;
        bar.Display(paused, speed, game.Tick, trains.FirstOrDefault(t => t.Id == followed)?.State);
        if (follow && railway && trains.FirstOrDefault(t => t.Id == followed) is { } target)
        {
            var point = target.Path.PointAt(target.CentreAt(fraction));
            focus = new Vector3((float)point.X, 0, (float)point.Y);
            PositionCamera();
        }
        if (!building) ShowStatus();
    }

    private void ShowStatus()
    {
        if (noticeUntil < Time.GetTicksMsec()) notice = null;
        else if (notice == null) noticeUntil = 0;
        if (Time.GetTicksMsec() < captionDue) return;
        captionDue = Time.GetTicksMsec() + 100;
        string state = "No trains yet   /   B to build and add one";
        if (!railway) state = "Forest view";
        else if (trains.FirstOrDefault(t => t.Id == followed) is { } train)
        {
            string place = train.To is var end && builder.Segments.FirstOrDefault(t => t.Id == end.Track) is { } track &&
                track.Path.PointAt(end.AtEnd ? track.Path.LengthMm : 0) is var tip ? $"{tip.X:F0}, {tip.Y:F0}" : "a removed station";
            string seconds = $"{(train.UntilChange ?? 0) / (double)GameTime.TicksPerSecond:F1}s";
            state = $"Train {train.Id}   /   " + train.State switch
            {
                TrainState.Stopped => $"At a station   /   Departs in {seconds}",
                TrainState.Moving => $"To {place}   /   {builder.Rules.SpeedMps * 3.6:F0} km/h   /   {seconds}",
                TrainState.Held => "Stopped by you   /   S to start",
                _ when train.Jammed => $"Jammed   /   {train.Reason}   /   Add a loop or remove a train",
                _ => $"Waiting   /   {train.Reason}"
            };
        }
        else if (trains.Length > 0) state = $"{trains.Length} trains   /   Tab to choose one";
        caption.Text = $"{notice ?? state}\n" +
            $"B build    Tab next train    S stop or start    F follow {(follow ? "on" : "off")}    Q/E rotate    R rail    M map    Home reset";
    }

    private void Tell(string message)
    {
        notice = message;
        noticeUntil = Time.GetTicksMsec() + 5000;
        lastCursor = null;
        captionDue = 0;
    }

    // Player actions run the same commands as the CLI. Returns false and explains when one is refused.
    private bool Apply(params string[] command)
    {
        try { game.Apply(command); }
        catch (InvalidDataException e) { Tell(e.Message); return false; }
        touched = edited = true;
        Refresh();
        return true;
    }

    // Time passing in the untouched starting world is nothing to lose.
    private bool Unsaved => touched && (edited || game.Tick != keptTick);

    private void Kept() => (touched, edited, keptTick) = (true, false, game.Tick);

    // Runs the action at once, or after the player agrees to lose what is not saved.
    private void Leave(string question, Action action)
    {
        if (!Unsaved) { action(); return; }
        leaving = action;
        confirm.DialogText = $"{question}\nEverything since the last save will be lost.";
        confirm.PopupCentered();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) Leave("Quit without saving?", () => GetTree().Quit());
    }

    private void AskToOpen() => Leave("Open another game?", () => AskForFile(false));

    private void ToggleTrain()
    {
        if (trains.FirstOrDefault(t => t.Id == followed) is not { } train) { Tell("Tab chooses a train"); return; }
        bool start = train.State == TrainState.Held;
        if (Apply("train", start ? "start" : "stop", $"{followed}")) Tell(start ? $"Train {followed} continues" : $"Train {followed} stopped. You can build around it");
    }

    private void AskForFile(bool save)
    {
        files.FileMode = save ? FileDialog.FileModeEnum.SaveFile : FileDialog.FileModeEnum.OpenFile;
        files.Title = save ? "Save game" : "Open game";
        if (save && string.IsNullOrEmpty(files.CurrentFile)) files.CurrentFile = "railway.rail.json";
        files.PopupCentered(new Vector2I(820, 520));
    }

    private void SaveGame(string file)
    {
        try
        {
            game.Write(file);
            Kept();
            Tell($"Saved {Path.GetFileName(file)}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell($"Could not save. {e.Message}"); }
    }

    // The current game stays untouched if the file cannot be read.
    private void OpenGame(string file)
    {
        Session opened;
        try { opened = Session.Read(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Tell($"Could not open {Path.GetFileName(file)}. {e.Message}");
            return;
        }
        if (building) ToggleBuilder();
        game = opened;
        Kept();
        fraction = 0;
        paused = true;
        foreach (var model in models.Values) model.QueueFree();
        models.Clear();
        var first = builder.Traffic.Trains.FirstOrDefault();
        (followed, follow) = (first?.Id ?? 0, first != null);
        if (first == null && builder.SelectedRoute is { } route && route.PointAt(route.LengthMm / 2) is var middle)
        {
            focus = new Vector3((float)middle.X, 0, (float)middle.Y);
            PositionCamera();
        }
        ShowScene(true);
        Tell($"Opened {Path.GetFileName(file)}. Press Space to start.");
    }

    private void PositionCamera()
    {
        lastCursor = null;
        // Rebuild scenery in coarse steps without constraining the construction coordinates.
        int x = (int)Math.Round(focus.X / 600) * 600;
        int y = (int)Math.Round(focus.Z / 480) * 480;
        var viewport = GetViewport().GetVisibleRect().Size;
        float reach = zoom * 0.5f * new Vector2(viewport.X / viewport.Y, 1.35f).Length();
        int padding = Math.Max(0, (int)Math.Ceiling((reach - 240) / 256)) * 256;
        var home = Preview.Bounds;
        var next = new Transport.World.Window(x + home.Left - padding, y + home.Bottom - padding,
            x + home.Right + padding, y + home.Top + padding);
        if (next != scenery)
        {
            scenery = next;
            if (scene != null) ShowScene(railway);
        }
        camera.Size = zoom;
        // Back away at wide orthographic zoom so the near plane stays above the ground.
        camera.Position = focus + new Vector3(0, 140, 124).Rotated(Vector3.Up, yaw) * Mathf.Max(1f, zoom / 240f);
        camera.LookAt(focus);
    }

    private BuildPoint GroundPoint(Vector2 pixel)
    {
        var p = Ground(pixel);
        return new(Mathf.RoundToInt(p.X), Mathf.RoundToInt(p.Z));
    }

    private void PreviewBuild(Vector2 pixel)
    {
        if (lastCursor == pixel) return;
        if (noticeUntil < Time.GetTicksMsec()) notice = null;
        lastCursor = pixel;
        var point = GroundPoint(pixel);
        overlay.Route = builder.SelectedRoute;
        string status;
        if (loopTool)
        {
            var proposal = builder.PreviewLoop(point);
            overlay.ShowProposal(camera, proposal.Start, proposal.Path, pixel, proposal.Valid, proposal.Snapped);
            status = proposal.Error ?? "Click to place   /   Move across rail to flip side";
        }
        else if (anchor is { } from && from != point)
        {
            var proposal = builder.Preview(from, point, turnout);
            overlay.ShowProposal(camera, proposal.Start, proposal.Path, pixel, proposal.Valid, proposal.Snapped);
            status = proposal.Error ?? $"{proposal.Path!.LengthMm / 1000.0:F1} m   /   Click to place";
        }
        else if (turnout)
        {
            var snap = builder.TurnoutAnchor(point);
            overlay.ShowProposal(camera, snap ?? new(point.X, point.Y, 0), null, pixel, snap != null, snap != null);
            status = anchor != null ? "Move along the track and to one side" :
                snap != null ? "Click to start turnout" : $"Choose a straight at least {builder.Rules.MinTrack} m from a segment end";
        }
        else
        {
            var (pose, snapped) = builder.Anchor(point);
            overlay.ShowProposal(camera, pose, null, pixel, true, snapped);
            status = anchor != null ? "Move to extend" : snapped ? "Snap to endpoint" : "Click to start";
        }
        string choice = builder.RouteCount > 1 ? $"   C next route ({builder.RouteNumber}/{builder.RouteCount})" : "";
        string action = $"Route {builder.LatestLengthMm / 1000} m   T add train   Shift+T add at far end   G send train {followed} here   X recall trains{choice}   J turnout   L loop";
        caption.Text = $"{(loopTool ? "PASSING LOOP" : turnout ? "TURNOUT" : "BUILD RAIL")}   /   {notice ?? status}\n{action}\nRight click cancel    Z undo    Del remove track    S stop or start train {followed}    Middle drag pan    M map    B exit";
    }

    private void ToggleBuilder()
    {
        notice = null;
        building = !building;
        loopTool = turnout = false;
        anchor = null;
        lastCursor = null;
        captionDue = 0;
        if (!building) { overlay.Hide(); return; }
        follow = false;
        if (!openedConstruction)
        {
            openedConstruction = true;
            zoom = Mathf.Max(zoom, 230f);
            PositionCamera();
        }
        if (!railway) ShowScene(true);
        PreviewBuild(GetViewport().GetMousePosition());
    }

    private bool BuildInput(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.B) { ToggleBuilder(); return true; }
            if (!building) return false;
            if (key.Keycode is Key.R or Key.F) return true;
            if (key.Keycode is Key.T or Key.X)
            {
                lastCursor = null;
                notice = null;
                if (key.Keycode == Key.X)
                {
                    if (Apply("train", "recall", "--selected")) Tell("Recalled the trains on this railway");
                }
                else if (Apply("train", "add", "--at", key.ShiftPressed ? "end" : "start"))
                {
                    followed = trains[^1].Id;
                    Tell($"Added train {followed}");
                }
                return true;
            }
            if (key.Keycode == Key.G)
            {
                if (Apply("train", "assign", $"{followed}")) Tell($"Train {followed} now runs on the marked route");
                return true;
            }
            if (key.Keycode == Key.Delete)
            {
                var spot = GroundPoint(GetViewport().GetMousePosition());
                if (builder.TrackAt(spot) is not { } track) Tell("Point at the track to remove");
                else if (Apply("track", "remove", $"{track}")) ShowScene(true);
                return true;
            }
            if (key.Keycode is Key.J or Key.C or Key.L)
            {
                lastCursor = null;
                anchor = null;
                notice = null;
                loopTool = key.Keycode == Key.L && !loopTool;
                turnout = key.Keycode == Key.J && !turnout;
                if (key.Keycode == Key.C) Apply("route", "next");
                return true;
            }
            if (key.Keycode == Key.Escape)
            {
                if (anchor == null && !turnout && !loopTool) ToggleBuilder();
                else { anchor = null; loopTool = turnout = false; lastCursor = null; notice = null; }
                return true;
            }
            if (key.Keycode == Key.Z)
            {
                anchor = null;
                lastCursor = null;
                loopTool = turnout = false;
                notice = null;
                if (Apply("track", "undo")) ShowScene(true);
                return true;
            }
        }
        if (!building || input is not InputEventMouseButton { Pressed: true } button) return false;
        notice = null;
        if (button.ButtonIndex == MouseButton.Right) { anchor = null; loopTool = turnout = false; }
        else if (button.ButtonIndex == MouseButton.Left)
        {
            var point = GroundPoint(button.Position);
            if (loopTool)
            {
                if (Apply("track", "loop", $"{point.X}", $"{point.Y}"))
                {
                    loopTool = false;
                    ShowScene(true);
                }
            }
            else if (anchor is not { } from)
            {
                if (!turnout || builder.TurnoutAnchor(point) != null) anchor = point;
            }
            else if (Apply("track", turnout ? "turnout" : "build", $"{from.X}", $"{from.Y}", $"{point.X}", $"{point.Y}"))
            {
                loopTool = turnout = false;
                ShowScene(true);
                anchor = point;
            }
        }
        else return false;
        lastCursor = null;
        PreviewBuild(button.Position);
        return true;
    }

    private Vector3 Ground(Vector2 pixel)
    {
        Vector3 origin = camera.ProjectRayOrigin(pixel);
        Vector3 ray = camera.ProjectRayNormal(pixel);
        return origin - ray * (origin.Y / ray.Y);
    }

    // These work the same while building.
    private bool PlaybackInput(InputEventKey key)
    {
        if (key.CtrlPressed && key.Keycode is (Key.S or Key.O)) { if (key.Keycode == Key.S) AskForFile(true); else AskToOpen(); }
        else if (key.Keycode == Key.Space) paused = !paused;
        else if (key.Keycode == Key.S) ToggleTrain();
        else if (key.Keycode is >= Key.Key1 and <= Key.Key4)
        {
            speed = GameBar.Speeds[key.Keycode - Key.Key1];
            paused = false;
        }
        else return false;
        Refresh();
        return true;
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Echo: false } press && PlaybackInput(press)) return;
        if (BuildInput(input)) return;
        if (input is InputEventMouseMotion motion &&
            motion.ButtonMask.HasFlag(building ? MouseButtonMask.Middle : MouseButtonMask.Left))
        {
            follow = false;
            captionDue = 0;
            focus += Ground(motion.Position - motion.Relative) - Ground(motion.Position);
        }
        else if (input is InputEventMouseButton { Pressed: true } button &&
                 button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            var anchor = Ground(button.Position);
            zoom = Mathf.Clamp(zoom * (button.ButtonIndex == MouseButton.WheelUp ? 0.88f : 1 / 0.88f), 24, 1600);
            camera.Size = zoom;
            if (!follow || !railway) focus += anchor - Ground(button.Position);
        }
        else if (input is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.R) ShowScene(!railway);
            if (key.Keycode == Key.F) follow = !follow;
            if (key.Keycode == Key.Tab && trains.Length > 0)
            {
                followed = (trains.FirstOrDefault(t => t.Id > followed) ?? trains[0]).Id;
                follow = !building;
            }
            if (key.Keycode == Key.M)
            {
                follow = false;
                focus = Vector3.Zero;
                yaw = 0;
                var size = GetViewport().GetVisibleRect().Size;
                zoom = 1.15f * Mathf.Max(2 * PineCrossing.HalfWidth * size.Y / size.X, 2 * PineCrossing.HalfHeight);
            }
            if (key.Keycode == Key.Home) { follow = false; focus = Vector3.Zero; yaw = -0.57f; zoom = 65; }
            captionDue = 0;
        }
        else return;
        PositionCamera();
    }

    public override void _Process(double delta)
    {
        double elapsed = clock.Elapsed.TotalSeconds;
        clock.Restart();
        Elapse(elapsed);
        if (building) PreviewBuild(GetViewport().GetMousePosition());
        int turn = (Input.IsKeyPressed(Key.E) ? 1 : 0) - (Input.IsKeyPressed(Key.Q) ? 1 : 0);
        if (turn == 0) return;
        yaw += turn * (float)delta;
        PositionCamera();
    }
}
