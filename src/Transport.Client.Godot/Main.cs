using Godot;
using System;
using System.Linq;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

public partial class Main : Node3D
{
    private readonly Camera3D camera = new() { Projection = Camera3D.ProjectionType.Orthogonal, Far = 4000 };
    private readonly Label caption = new();
    private readonly TrackBuilder builder = new(new RailScenario { TimberLine = true });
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
    private readonly System.Diagnostics.Stopwatch clock = new();
    private readonly FreightShuttle service = FreightShuttle.PineCrossing;
    private Node3D train = null!;
    private Node3D extra = null!;
    private readonly LoopSignals posts = new();
    private Node3D opposite = null!;
    private string? notice;
    private bool follow = true;
    private long lastDisplay = -1;
    private long startMs = 9000; // Open in the middle of the outbound run.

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
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color("142638ed"), ContentMarginLeft = 16, ContentMarginRight = 16,
            ContentMarginTop = 10, ContentMarginBottom = 10,
            CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10
        });
        panel.AddChild(caption);
        AddChild(overlay);
        AddChild(panel);
        train = Diorama.CreateTrain(service.Rules);
        AddChild(train);
        extra = Diorama.CreateTrain(builder.Rules);
        extra.Name = "BuiltLine";
        AddChild(extra);
        opposite = Diorama.CreateTrain(builder.Rules, true);
        opposite.Name = "Opposing";
        AddChild(opposite);
        AddChild(posts);
        posts.Setup();
        int count = ShowScene(true);
        var args = OS.GetCmdlineUserArgs();
        if (args is ["--at-ms", var value] && long.TryParse(value, out long tick) && tick >= 0)
            startMs = tick % FreightShuttle.CycleMs;
        else
            clock.Start();
        Display(startMs);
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
            void BuildLoop(bool delay = false)
            {
                focus = new Vector3(0, 0, 210);
                yaw = -0.24f;
                zoom = 250;
                PositionCamera();
                Click(-180, 200);
                Click(180, 200);
                Press(Key.L);
                Click(0, 202);
                _UnhandledInput(new InputEventKey { Pressed = true, Keycode = Key.P, ShiftPressed = delay });
            }
            if (signalDemo || args.Contains("--loop-demo"))
            {
                BuildLoop(signalDemo);
                startMs = builder.DispatchedAtMs + (signalDemo ? 17500 : 13500);
                clock.Restart();
                zoom = 120;
                PositionCamera();
                Display(startMs + clock.ElapsedMilliseconds);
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
            if (!args.Contains("--build-demo"))
            {
                _UnhandledInput(new InputEventKey { Pressed = true, Keycode = Key.T });
                Display(builder.DispatchedAtMs + 1500);
                if (builder.Active == null || !extra.Visible || building ||
                    extra.GetChild<Node3D>(2).Position.Z <= 55)
                {
                    GetTree().Quit(1);
                    return;
                }
                GD.Print("Built line dispatch True");
            }
            if (args.Contains("--smoke"))
            {
                _UnhandledInput(new InputEventKey { Pressed = true, Keycode = Key.T });
                ToggleBuilder();
                bool built = builder.Paths.Length == 2 && builder.Active == null && !extra.Visible;
                for (int i = 0; i < 2; i++)
                    _UnhandledInput(new InputEventKey { Pressed = true, Keycode = Key.Z });
                if (!built || !builder.Paths.IsEmpty) { GetTree().Quit(1); return; }
                GD.Print("Construction and undo True");
                BuildFork();
                Press(Key.C);
                bool main = builder.RouteCount == 2 && !builder.IsBranch && builder.LatestLengthMm == 130000;
                Press(Key.C);
                Press(Key.T);
                Display(builder.DispatchedAtMs + 4700);
                if (!main || !builder.IsBranch || builder.Active == null || extra.GetChild<Node3D>(2).Position.Z < 61)
                {
                    GetTree().Quit(1);
                    return;
                }
                Press(Key.T);
                Press(Key.B);
                Press(Key.Z);
                Press(Key.Z);
                if (!builder.Paths.IsEmpty) { GetTree().Quit(1); return; }
                GD.Print("Turnout selection and dispatch True");
                Press(Key.M);
                var screen = GetViewport().GetVisibleRect();
                foreach (int x in new[] { -PineCrossing.HalfWidth, PineCrossing.HalfWidth })
                foreach (int z in new[] { -PineCrossing.HalfHeight, PineCrossing.HalfHeight })
                {
                    var corner = new Vector3(x, 0, z);
                    if (!screen.HasPoint(camera.UnprojectPosition(corner)) || camera.IsPositionBehind(corner))
                    {
                        GetTree().Quit(1);
                        return;
                    }
                }
                Click(-550, 300);
                Click(550, 300);
                if (builder.LatestLengthMm != 1100000) { GetTree().Quit(1); return; }
                Press(Key.Z);
                focus = new Vector3(3000, 0, 1200);
                PositionCamera();
                Click(2900, 1200);
                Click(3100, 1200);
                if (builder.LatestLengthMm != 200000 || scenery.Left <= 600) { GetTree().Quit(1); return; }
                Press(Key.Z);
                Press(Key.M);
                GD.Print("Map overview, long track and remote construction True");
                BuildLoop();
                Display(builder.DispatchedAtMs + 15000);
                if (builder.Opposing == null || !opposite.Visible || building ||
                    Math.Abs(opposite.GetChild<Node3D>(2).Position.Z - 200) > 0.01f ||
                    Math.Abs(extra.GetChild<Node3D>(2).Position.Z - 220) > 0.01f)
                {
                    GetTree().Quit(1);
                    return;
                }
                Press(Key.T);
                Press(Key.B);
                Press(Key.Z);
                Press(Key.Z);
                if (!builder.Paths.IsEmpty || opposite.Visible) { GetTree().Quit(1); return; }
                GD.Print("Passing loop and opposing trains True");
                BuildLoop(true);
                Display(builder.DispatchedAtMs + 18000);
                bool held = posts.Visible && caption.Text.Contains("Red waiting") &&
                    Math.Abs(extra.GetChild<Node3D>(2).Position.X) < 0.01f;
                Display(builder.DispatchedAtMs + 23750);
                bool released = caption.Text.Contains("Exits clear") &&
                    Math.Abs(extra.GetChild<Node3D>(2).Position.X - 10) < 0.01f;
                Press(Key.T);
                Press(Key.B);
                Press(Key.Z);
                Press(Key.Z);
                if (!held || !released || posts.Visible) { GetTree().Quit(1); return; }
                GD.Print("Signal stop and release True");
                Press(Key.Home);
                ToggleBuilder();
                focus = Vector3.Zero;
                PositionCamera();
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
            Display(18000);
            var middle = train.GetChild<Node3D>(2);
            bool arrived = Math.Abs(middle.Position.X - service.Line.PointAt(FreightShuttle.EastMm).X) < 0.001;
            Display(30000);
            bool moved = arrived && middle.Position.Length() < 0.001f &&
                Math.Abs(middle.Rotation.Y - train.GetChild<Node3D>(0).Rotation.Y) > 0.2f;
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
        var snapshot = Preview.Scene(Seed, show);
        if (show) snapshot = snapshot with { Built = builder.Paths };
        int count = Diorama.Build(scene, snapshot, scenery);
        train.Visible = railway;
        posts.Visible = railway && builder.Opposing != null;
        opposite.Visible = railway && builder.Opposing != null;
        extra.Visible = railway && builder.Active != null;
        lastDisplay = -1;
        return count;
    }

    private void Display(long tick)
    {
        var pose = service.At(tick);
        Diorama.PlaceTrain(train, service, pose.CentreMm);
        var line = service.Line;
        if (builder.Active is { } active)
        {
            pose = active.At(tick);
            line = active.Line;
            Diorama.PlaceTrain(extra, active, pose.CentreMm);
        }
        TrainPose blue = default;
        if (builder.Opposing is { } other)
        {
            blue = other.At(tick);
            Diorama.PlaceTrain(opposite, other, blue.CentreMm, true);
            posts.Display(pose, blue);
        }
        var point = line.PointAt(pose.CentreMm);
        if (follow && railway)
        {
            focus = new Vector3((float)point.X, 0, (float)point.Y);
            PositionCamera();
        }
        if (building || tick / 100 == lastDisplay) return;
        lastDisplay = tick / 100;
        string state = !railway ? "Forest view" :
            pose.Stopped ? $"At {pose.Terminal}   •   Departing in {pose.UntilChangeMs / 1000.0:F1}s" :
            $"To {pose.Terminal}   •   {Math.Abs(pose.SpeedMmPerSecond) * 0.0036:F0} km/h   •   {pose.UntilChangeMs / 1000.0:F1}s";
        if (railway && builder.Opposing != null)
        {
            if (pose.WaitingForSignal || blue.WaitingForSignal)
            {
                string reason = pose.WaitingForSignal ? "Red waiting for blue" : "Blue waiting for red";
                long wait = pose.WaitingForSignal ? pose.UntilChangeMs : blue.UntilChangeMs;
                state = $"{reason} to clear the line    {wait / 1000.0:F1}s";
            }
            else if (pose.ClearedExit != null) state = "Exits clear   /   Both trains passing";
        }
        string title = builder.Opposing != null ? "PASSING LOOP    T recall both" : builder.Active == null ? "PINE CROSSING" : "YOUR LINE    T recall";
        caption.Text = $"{title}     /     {state}\n" +
            $"B build    Space {(clock.IsRunning ? "pause" : "resume")}    F follow {(follow ? "on" : "off")}    Q/E rotate    R rail    M map    Home reset";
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
        if (lastCursor != null) notice = null;
        lastCursor = pixel;
        var point = GroundPoint(pixel);
        overlay.Route = builder.Active?.Line ?? builder.SelectedRoute;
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
            var (pose, parent) = builder.Anchor(point);
            overlay.ShowProposal(camera, pose, null, pixel, true, parent >= 0);
            status = anchor != null ? "Move to extend" : parent >= 0 ? "Snap to endpoint" : "Click to start";
        }
        string route = builder.IsLoop ? "Loop" : builder.IsBranch ? "Branch" : "Line";
        string choice = builder.RouteCount > 1 ? $"   C next route ({builder.RouteNumber}/{builder.RouteCount})" : "";
        string action = builder.Active != null ? "T recall train" :
            $"{route} {builder.LatestLengthMm / 1000} m   T dispatch (min {builder.Rules.MinimumRouteMm / 1000d:g} m){choice}   J turnout   L loop";
        if (builder.CanDispatchPair) action += "   P pair   Shift+P delay blue";
        caption.Text = $"{(loopTool ? "PASSING LOOP" : turnout ? "TURNOUT" : "BUILD RAIL")}   /   {notice ?? status}\n{action}\nRight click cancel    Z undo    Middle drag pan    M map    B exit";
    }

    private void ToggleBuilder()
    {
        notice = null;
        building = !building;
        loopTool = turnout = false;
        anchor = null;
        lastCursor = null;
        lastDisplay = -1;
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
            bool pair = building && key.Keycode == Key.P;
            if (pair && !builder.CanDispatchPair)
            {
                lastCursor = null;
                notice = builder.Active != null ? "Recall with T first" : "Choose a loop on a single straight with C";
                return true;
            }
            if (pair || key.Keycode == Key.T && (building || builder.Active != null))
            {
                notice = null;
                lastCursor = null;
                lastDisplay = -1;
                if (builder.Active != null)
                {
                    builder.Recall();
                    extra.Hide();
                    opposite.Hide();
                    posts.Hide();
                    follow = false;
                }
                else if (pair ? builder.DispatchPair(startMs + clock.ElapsedMilliseconds, key.ShiftPressed ? 8000 : 0) :
                         builder.Dispatch(startMs + clock.ElapsedMilliseconds))
                {
                    ToggleBuilder();
                    follow = true;
                    extra.Show();
                    opposite.Visible = pair;
                    if (pair)
                    {
                        posts.PositionPosts(builder.Active!.Line, builder.Opposing!.Line, builder.Rules.SignalMm);
                        posts.Show();
                    }
                    Display(builder.DispatchedAtMs);
                }
                else notice = $"Build a connected line of at least {builder.Rules.MinimumRouteMm / 1000d:g} m";
                return true;
            }
            if (!building) return false;
            if (key.Keycode is Key.R or Key.F) return true;
            if (key.Keycode is Key.J or Key.C or Key.L)
            {
                lastCursor = null;
                anchor = null;
                notice = null;
                loopTool = key.Keycode == Key.L && !loopTool && builder.Active == null;
                turnout = key.Keycode == Key.J && !turnout && builder.Active == null;
                if (builder.Active != null) notice = "Recall the train with T first";
                else if (key.Keycode == Key.C && !builder.CycleRoute()) notice = "No other route yet";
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
                notice = builder.UndoBlocked ? "Recall the train with T before removing this track" : null;
                if (builder.Undo()) ShowScene(true);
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
                if (builder.PlaceLoop(point))
                {
                    loopTool = false;
                    ShowScene(true);
                }
            }
            else if (anchor is not { } from)
            {
                if (!turnout || builder.TurnoutAnchor(point) != null) anchor = point;
            }
            else if (builder.Place(from, point, turnout))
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

    public override void _UnhandledInput(InputEvent input)
    {
        if (BuildInput(input)) return;
        if (input is InputEventMouseMotion motion &&
            motion.ButtonMask.HasFlag(building ? MouseButtonMask.Middle : MouseButtonMask.Left))
        {
            follow = false;
            lastDisplay = -1;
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
            if (key.Keycode == Key.Space)
            {
                if (clock.IsRunning) clock.Stop(); else clock.Start();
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
            lastDisplay = -1;
        }
        else return;
        PositionCamera();
    }

    public override void _Process(double delta)
    {
        Display(startMs + clock.ElapsedMilliseconds);
        if (building) PreviewBuild(GetViewport().GetMousePosition());
        int turn = (Input.IsKeyPressed(Key.E) ? 1 : 0) - (Input.IsKeyPressed(Key.Q) ? 1 : 0);
        if (turn == 0) return;
        yaw += turn * (float)delta;
        PositionCamera();
    }
}
