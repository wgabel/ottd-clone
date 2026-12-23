using Godot;
using System;
using System.Linq;
using Transport.Presentation;

public partial class Main : Node3D
{
    private readonly Camera3D camera = new() { Projection = Camera3D.ProjectionType.Orthogonal, Far = 800 };
    private readonly Label caption = new();
    private Node3D? scene;
    private bool railway = true;
    private float yaw = -0.57f, zoom = 65;
    private Vector3 focus;
    private const uint Seed = 12345;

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
        int count = ShowScene(true);
        if (OS.GetCmdlineUserArgs().Contains("--smoke"))
        {
            var savedPose = camera.Transform;
            _UnhandledInput(new InputEventMouseButton { Pressed = true, Position = new Vector2(400, 250),
                ButtonIndex = MouseButton.WheelUp });
            bool zoomed = camera.Size < 65;
            _UnhandledInput(new InputEventKey { Pressed = true, Keycode = Key.Home });
            bool reset = camera.Transform.IsEqualApprox(savedPose) && camera.Size == 65;
            int restored = ShowScene(false);
            int repeated = ShowScene(true);
            bool ok = zoomed && reset && count == 579 && restored == 655 && repeated == count;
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
        caption.Text = $"PINE CROSSING     /     {count} trees     /     Seed {Seed}\n" +
            "Drag to pan    Wheel to zoom    Q/E rotate    R rail    Home reset";
        return count;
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
            focus += Ground(motion.Position - motion.Relative) - Ground(motion.Position);
        else if (input is InputEventMouseButton { Pressed: true } button &&
                 button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            var anchor = Ground(button.Position);
            zoom = Mathf.Clamp(zoom * (button.ButtonIndex == MouseButton.WheelUp ? 0.88f : 1 / 0.88f), 24, 230);
            camera.Size = zoom;
            focus += anchor - Ground(button.Position);
        }
        else if (input is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.R) ShowScene(!railway);
            if (key.Keycode == Key.Home) { focus = Vector3.Zero; yaw = -0.57f; zoom = 65; }
        }
        else return;
        PositionCamera();
    }

    public override void _Process(double delta)
    {
        int turn = (Input.IsKeyPressed(Key.E) ? 1 : 0) - (Input.IsKeyPressed(Key.Q) ? 1 : 0);
        if (turn == 0) return;
        yaw += turn * (float)delta;
        PositionCamera();
    }
}
