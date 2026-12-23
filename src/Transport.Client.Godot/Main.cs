using Godot;
using System;
using System.Linq;
using Transport.Presentation;
using Transport.Simulation;

public partial class Main : Node3D
{
    private readonly Camera3D camera = new() { Projection = Camera3D.ProjectionType.Orthogonal, Far = 800 };
    private readonly Label caption = new();
    private Node3D? scene;
    private bool railway = true;
    private float yaw = -0.57f, zoom = 65;
    private Vector3 focus;
    private const uint Seed = 12345;
    private readonly System.Diagnostics.Stopwatch clock = new();
    private readonly FreightShuttle service = FreightShuttle.PineCrossing;
    private Node3D train = null!;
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
        AddChild(panel);
        train = Diorama.CreateTrain();
        AddChild(train);
        int count = ShowScene(true);
        var args = OS.GetCmdlineUserArgs();
        if (args is ["--at-ms", var value] && long.TryParse(value, out long tick) && tick >= 0)
            startMs = tick % FreightShuttle.CycleMs;
        else
            clock.Start();
        Display(startMs);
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
            bool ok = moved && zoomed && reset && count == 584 && restored == 655 && repeated == count;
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
        int count = Diorama.Build(scene, Preview.Scene(Seed, show));
        train.Visible = railway;
        lastDisplay = -1;
        return count;
    }

    private void Display(long tick)
    {
        var pose = service.At(tick);
        var point = service.Line.PointAt(pose.CentreMm);
        Diorama.PlaceTrain(train, service.Line, pose.CentreMm);
        if (follow && railway)
        {
            focus = new Vector3((float)point.X, 0, (float)point.Y);
            PositionCamera();
        }
        if (tick / 100 == lastDisplay) return;
        lastDisplay = tick / 100;
        string state = !railway ? "Forest view" :
            pose.Stopped ? $"At {pose.Terminal}   •   Departing in {pose.UntilChangeMs / 1000.0:F1}s" :
            $"To {pose.Terminal}   •   {Math.Abs(pose.SpeedMmPerSecond) * 0.0036:F0} km/h   •   {pose.UntilChangeMs / 1000.0:F1}s";
        caption.Text = $"PINE CROSSING     /     {state}\n" +
            $"Space {(clock.IsRunning ? "pause" : "resume")}    F follow {(follow ? "on" : "off")}    Q/E rotate    R rail    Home reset";
    }

    private void PositionCamera()
    {
        focus.X = Mathf.Clamp(focus.X, -96, 96);
        focus.Z = Mathf.Clamp(focus.Z, -76, 76);
        camera.Size = zoom;
        camera.Position = focus + new Vector3(0, 140, 124).Rotated(Vector3.Up, yaw);
        camera.LookAt(focus);
    }

    private Vector3 Ground(Vector2 pixel)
    {
        Vector3 origin = camera.ProjectRayOrigin(pixel);
        Vector3 ray = camera.ProjectRayNormal(pixel);
        return origin - ray * (origin.Y / ray.Y);
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (input is InputEventMouseMotion motion && motion.ButtonMask.HasFlag(MouseButtonMask.Left))
        {
            follow = false;
            lastDisplay = -1;
            focus += Ground(motion.Position - motion.Relative) - Ground(motion.Position);
        }
        else if (input is InputEventMouseButton { Pressed: true } button &&
                 button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            var anchor = Ground(button.Position);
            zoom = Mathf.Clamp(zoom * (button.ButtonIndex == MouseButton.WheelUp ? 0.88f : 1 / 0.88f), 24, 230);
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
            if (key.Keycode == Key.Home) { follow = false; focus = Vector3.Zero; yaw = -0.57f; zoom = 65; }
            lastDisplay = -1;
        }
        else return;
        PositionCamera();
    }

    public override void _Process(double delta)
    {
        Display(startMs + clock.ElapsedMilliseconds);
        int turn = (Input.IsKeyPressed(Key.E) ? 1 : 0) - (Input.IsKeyPressed(Key.Q) ? 1 : 0);
        if (turn == 0) return;
        yaw += turn * (float)delta;
        PositionCamera();
    }
}
