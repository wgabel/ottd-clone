using Godot;
using System;
using System.IO;
using System.Linq;
using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

// Playable client. Demos and the smoke check are in Demos.cs.
public partial class Main : Node3D
{
    private readonly Camera3D camera = new() { Projection = Camera3D.ProjectionType.Orthogonal, Far = 4000 };
    private readonly Label caption = new();
    private Session game = Session.PineCrossing(Seed);
    private Railway railway => game.Railway;
    private Transport.World.Window scenery = Preview.Bounds;
    private readonly BuildOverlay overlay = new() { Visible = false };
    private bool building, signalTool, openedConstruction;
    private BuildPoint? anchor;
    private Vector2? lastCursor;
    private Node3D? scene;
    private bool showRails = true;
    private float yaw = -0.57f, zoom = 65;
    private Vector3 focus;
    private const uint Seed = 12345;
    // Elapsed real time becomes whole ticks. The remainder waits for the next frame.
    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    private double fraction;
    private bool paused;
    private int speed = 1;
    private readonly SignalPosts posts = new();
    private readonly GameBar bar = new();
    private FileDialog files = null!;
    private string? notice;
    private ulong noticeUntil;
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
        bar.OpenRequested += () => AskForFile(false);
        bar.SaveRequested += () => AskForFile(true);
        files = new FileDialog { Access = FileDialog.AccessEnum.Filesystem, Filters = ["*.rail.json;Railway saves", "*.json;JSON files"], UseNativeDialog = true };
        files.FileSelected += file => { if (files.FileMode == FileDialog.FileModeEnum.SaveFile) SaveGame(file); else OpenGame(file); };
        AddChild(files);
        ShowScene(true);
        RunArguments(OS.GetCmdlineUserArgs());
    }

    private int ShowScene(bool show)
    {
        showRails = show;
        if (scene != null) { RemoveChild(scene); scene.QueueFree(); }
        scene = new Node3D();
        AddChild(scene);
        var world = Preview.World(game.Seed, railway.Rules.PineForest, show ? [.. railway.Tracks.Select(t => t.Path)] : []);
        int count = Diorama.Build(scene, world, scenery);
        Refresh();
        return count;
    }

    // Turns real time into whole ticks. A frame never makes up for more than a quarter of a second.
    private void Elapse(double seconds)
    {
        // The panel still answers to the player while the game is paused.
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
        posts.Display(railway);
        posts.Visible = showRails;
        bar.Display(paused, speed, game.Tick);
        if (!building) ShowStatus();
    }

    private void ShowStatus()
    {
        if (noticeUntil < Time.GetTicksMsec()) notice = null;
        else if (notice == null) noticeUntil = 0;
        if (Time.GetTicksMsec() < captionDue) return;
        captionDue = Time.GetTicksMsec() + 100;
        string state = showRails ? $"Railway   /   {Counts()}" : "Forest view";
        caption.Text = $"{notice ?? state}\nB build    Q/E rotate    R rail    M map    Home reset";
    }

    private string Counts()
    {
        static string Count(int n, string name) => $"{n} {name}{(n == 1 ? "" : "s")}";
        return $"{Count(railway.Tracks.Length, "track")}   {Count(railway.Signals.Length, "signal")}   {Count(railway.Map.BlockCount, "block")}";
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
        Refresh();
        return true;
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
        fraction = 0;
        paused = true;
        if (!railway.Tracks.IsEmpty)
        {
            var path = railway.Tracks[0].Path;
            var middle = path.PointAt(path.LengthMm / 2);
            focus = new Vector3((float)middle.X, 0, (float)middle.Y);
            PositionCamera();
        }
        ShowScene(true);
        Tell($"Opened {Path.GetFileName(file)}. Press Space to run time.");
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
            if (scene != null) ShowScene(showRails);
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
        string status = signalTool ? PreviewSignal(point, pixel) : PreviewTrack(point, pixel);
        string tools = signalTool ? "S lay track" : "S signals";
        caption.Text = $"{(signalTool ? "SIGNALS" : "BUILD TRACK")}   /   {notice ?? status}\n{Counts()}   Each color is one block\n" +
            $"{tools}    Right click cancel    Z undo track    Middle drag pan    M map    B exit";
    }

    private string PreviewTrack(BuildPoint point, Vector2 pixel)
    {
        if (anchor is { } from && from != point)
        {
            var proposal = railway.Preview(from, point);
            overlay.ShowProposal(camera, railway, Pose(proposal.Start, from), proposal.Path, pixel, proposal.Valid, proposal.Start != null);
            string joins = proposal.End != null ? "   /   Joins track" : "";
            return proposal.Error ?? $"{proposal.Path!.LengthMm / 1000.0:F1} m{joins}   /   Click to place";
        }
        var place = railway.Locate(anchor ?? point);
        overlay.ShowProposal(camera, railway, Pose(place, anchor ?? point), null, pixel, true, place != null);
        return anchor != null ? "Move to extend" : place != null ? "Click to join this track" : "Click to start";

        RailPose Pose(TrackPoint? at, BuildPoint open) => at is { } p ? railway.PoseAt(p) : new(open.X, open.Y, 0);
    }

    private string PreviewSignal(BuildPoint point, Vector2 pixel)
    {
        int near = railway.SignalNear(point);
        if (near >= 0)
        {
            overlay.ShowProposal(camera, railway, railway.PoseAt(railway.Signals[near].At), null, pixel, true, true);
            return railway.Signals[near].Way switch
            {
                SignalWay.Both => "Two-way signal   /   Click to make it one-way",
                SignalWay.Forward => "One-way signal   /   Click to turn it round",
                _ => "One-way signal   /   Click to remove it"
            };
        }
        var (at, error) = railway.PreviewSignal(point);
        overlay.ShowProposal(camera, railway, at is { } p ? railway.PoseAt(p) : null, null, pixel, error == null, false);
        return at == null ? "Point at track" : error ?? "Click to place a signal";
    }

    // Each click on a signal moves it on to the next kind. The last one removes it.
    private void ClickSignal(BuildPoint point)
    {
        int near = railway.SignalNear(point);
        string action = near < 0 ? "add" : railway.Signals[near].Way == SignalWay.Backward ? "remove" : "turn";
        Apply("signal", action, $"{point.X}", $"{point.Y}");
    }

    private void ToggleBuilder()
    {
        notice = null;
        building = !building;
        signalTool = false;
        anchor = null;
        lastCursor = null;
        captionDue = 0;
        if (!building) { overlay.Hide(); return; }
        if (!openedConstruction)
        {
            openedConstruction = true;
            zoom = Mathf.Max(zoom, 230f);
            PositionCamera();
        }
        if (!showRails) ShowScene(true);
        PreviewBuild(GetViewport().GetMousePosition());
    }

    private bool BuildInput(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.B) { ToggleBuilder(); return true; }
            if (!building) return false;
            if (key.Keycode == Key.R) return true;
            if (key.Keycode is not (Key.S or Key.Escape or Key.Z)) return false;
            if (key.Keycode == Key.Escape && anchor == null && !signalTool) { ToggleBuilder(); return true; }
            bool undo = key.Keycode == Key.Z;
            if (!undo) signalTool = key.Keycode == Key.S && !signalTool;
            anchor = null;
            lastCursor = null;
            notice = null;
            if (undo && Apply("track", "undo")) ShowScene(true);
            return true;
        }
        if (!building || input is not InputEventMouseButton { Pressed: true } button) return false;
        notice = null;
        if (button.ButtonIndex == MouseButton.Right)
        {
            if (anchor == null) signalTool = false;
            anchor = null;
        }
        else if (button.ButtonIndex == MouseButton.Left)
        {
            var point = GroundPoint(button.Position);
            if (signalTool) ClickSignal(point);
            else if (anchor is not { } from) anchor = point;
            else if (Apply("track", "build", $"{from.X}", $"{from.Y}", $"{point.X}", $"{point.Y}"))
            {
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
        if (key.CtrlPressed && key.Keycode is (Key.S or Key.O)) AskForFile(key.Keycode == Key.S);
        else if (key.Keycode == Key.Space) paused = !paused;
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
            captionDue = 0;
            focus += Ground(motion.Position - motion.Relative) - Ground(motion.Position);
        }
        else if (input is InputEventMouseButton { Pressed: true } button &&
                 button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            var anchor = Ground(button.Position);
            zoom = Mathf.Clamp(zoom * (button.ButtonIndex == MouseButton.WheelUp ? 0.88f : 1 / 0.88f), 24, 1600);
            camera.Size = zoom;
            focus += anchor - Ground(button.Position);
        }
        else if (input is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.R) ShowScene(!showRails);
            if (key.Keycode == Key.M)
            {
                focus = Vector3.Zero;
                yaw = 0;
                var size = GetViewport().GetVisibleRect().Size;
                zoom = 1.15f * Mathf.Max(2 * PineCrossing.HalfWidth * size.Y / size.X, 2 * PineCrossing.HalfHeight);
            }
            if (key.Keycode == Key.Home) { focus = Vector3.Zero; yaw = -0.57f; zoom = 65; }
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
