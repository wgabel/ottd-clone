using Godot;
using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

// Playable client. Demos and the smoke check are in Demos.cs.
public partial class Main : Node3D
{
    // One shadow map without splits. PositionCamera fits it to the view.
    private readonly DirectionalLight3D sun = new()
    {
        ShadowEnabled = true, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal, DirectionalShadowFadeStart = 1
    };
    private readonly Godot.Environment picture = new()
    {
        BackgroundMode = Godot.Environment.BGMode.ClearColor,
        AmbientLightSource = Godot.Environment.AmbientSource.Disabled, ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled
    };
    private readonly Camera3D camera = new() { Projection = Camera3D.ProjectionType.Orthogonal };
    private readonly Label caption = new();
    // The first map always shows the main style of the game.
    private Session game = Session.PineCrossing(Seed, style: MapStyle.AutumnSteppe);
    // What is on screen. F10 changes only this, never the map.
    private MapStyle shown;
    private Railway railway => game.Railway;
    private readonly SceneryTiles scenery;
    private (RailMap? Map, bool Shown, ImmutableArray<BuiltTrack> Paths) rails = (null, true, []);
    private readonly BuildOverlay overlay = new() { Visible = false };
    private enum Tool { Track, Signals, Depots, Stations, Remove }
    private Tool tool;
    private bool building, openedConstruction;
    private BuildPoint? anchor;
    private Vector2? lastCursor;
    private bool showRails = true;
    private float yaw = -0.57f, zoom = 65;
    private Vector3 focus;
    private const uint Seed = 12345;
    // Elapsed real time becomes whole ticks. The remainder waits for the next frame.
    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    private double fraction;
    private bool paused;
    private int speed = 1;
    private readonly SignalPosts posts;
    private readonly GameBar bar = new();
    private readonly TrainModels models;
    private readonly FrameMeter meter = new();
    private readonly Inspector inspector = new();
    private readonly Places places;
    private readonly CardTable cards = new();
    private readonly MiniMap minimap = new();
    // The goal and the supplies, below the caption.
    private readonly Label goal = new();
    private readonly PanelContainer goalPanel = new() { SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin, Visible = false };
    private bool Steel => railway.Rules.Industry;
    // Read again only after the game has changed.
    private ImmutableArray<TrainView> trains = [];
    private bool stale = true;
    // Where the left button went down. A click chooses something, a drag moves the view.
    private Vector2? pressed;
    private FileDialog files = null!;
    private string? notice;
    private ulong noticeUntil;
    private ulong captionDue;

    public Main()
    {
        Ink.Register();
        shown = game.Style;
        var palette = Palette.Of(shown);
        (scenery, posts, models, places) = (new(palette), new(), new(palette), new(palette));
        Ink.Wear(palette);
    }

    public override void _Ready()
    {
        AddChild(camera);
        camera.Current = true;
        PositionCamera();
        // The shaders decide the colors of light and shade. The lamp only tells them where shadows fall.
        AddChild(sun);
        sun.LookAt(-Ink.Sun);
        AddChild(new WorldEnvironment { Environment = picture });
        Lens.Smooth(GetViewport());
        Lens.Light(picture, posts);
        AddChild(Ink.Contact());
        AddChild(Ink.Haze());
        var corner = new VBoxContainer { Position = new Vector2(18, 18), MouseFilter = Control.MouseFilterEnum.Ignore };
        corner.AddThemeConstantOverride("separation", 8);
        var panel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        panel.AddThemeStyleboxOverride("panel", GameBar.Panel("142638ed"));
        panel.AddChild(caption);
        AddChild(overlay);
        goalPanel.AddThemeStyleboxOverride("panel", GameBar.Panel("142638ed"));
        goalPanel.AddChild(goal);
        corner.AddChild(panel);
        corner.AddChild(goalPanel);
        AddChild(corner);
        AddChild(posts);
        AddChild(models);
        AddChild(places);
        AddChild(scenery);
        AddChild(bar);
        AddChild(meter);
        AddChild(minimap);
        AddChild(inspector);
        AddChild(cards);
        cards.Taken += number => Apply("card", "take", $"{number}");
        cards.Dropped += Play;
        minimap.Chosen += place => { Face(place.X, place.Y); PositionCamera(); };
        bar.NewRequested += () => NewGame((uint)Random.Shared.Next(1, 1_000_000));
        inspector.Order = Apply;
        inspector.Created += () => inspector.Choose(trains[^1].Id, null);
        bar.PauseToggled += () => paused = !paused;
        bar.SpeedChosen += chosen => { speed = chosen; paused = false; };
        bar.OpenRequested += () => AskForFile(false);
        bar.SaveRequested += () => AskForFile(true);
        files = new FileDialog { Access = FileDialog.AccessEnum.Filesystem, Filters = ["*.rail.json;Railway saves", "*.json;JSON files"], UseNativeDialog = true };
        files.FileSelected += file => { if (files.FileMode == FileDialog.FileModeEnum.SaveFile) SaveGame(file); else OpenGame(file); };
        AddChild(files);
        RunArguments(OS.GetCmdlineUserArgs());
        ShowScenery(true);
    }

    private void Wear(MapStyle style)
    {
        if (shown == style) return;
        shown = style;
        var palette = Palette.Of(style);
        Ink.Wear(palette);
        scenery.Wear(palette);
        models.Wear(palette);
        places.Wear(palette);
    }

    // A new game of Steel for the city. The seed decides the map.
    private void NewGame(uint seed)
    {
        Start(Session.Create(["--steel", "--seed", $"{seed}"]));
        // Begins at the steelworks with the shortest way to a mine.
        var actors = railway.Industry.Actors;
        var (works, mine) = (from w in actors where w.Kind == ActorKind.Steelworks from m in actors where m.Kind is ActorKind.CoalMine or ActorKind.IronMine
                             orderby new Vector2(w.X - m.X, w.Y - m.Y).Length() select (w, m)).First();
        (yaw, zoom) = (-0.57f, 1100);
        Face((works.X + mine.X) / 2.0, (works.Y + mine.Y) / 2.0);
        PositionCamera();
        Refresh();
        ShowScenery(true);
        Tell($"Map {seed}. Bring {railway.Rules.SteelGoal} t of steel to the city");
    }

    // Drops a card on what lies under it.
    private void Play(int number, Vector2 pixel)
    {
        var target = Target(pixel);
        if (target.Depot is { } depot) Apply("card", "play", $"{number}", "depot", $"{depot}");
        else if (target.Actor is { } actor) Apply("card", "play", $"{number}", "actor", $"{actor}");
        else Tell(railway.Industry.Hand[number - 1] == CardKind.Equipment ? "Drop this card on an actor" : "Drop this card on a depot");
    }

    private (int? Depot, int? Actor) Target(Vector2 pixel) => models.PickDepot(camera, pixel) is { } depot ? (depot, null) : (null, places.Pick(camera, pixel));

    // Follows the camera, the track and the R key. Cheap when nothing changed, so it runs every frame.
    private void ShowScenery(bool wait = false)
    {
        if (!ReferenceEquals(rails.Map, railway.Map) || rails.Shown != showRails)
            rails = (railway.Map, showRails, showRails ? [.. railway.Tracks.Select(Scenery.Of)] : []);
        var size = GetViewport().GetVisibleRect().Size;
        var corners = new[] { Vector2.Zero, new(size.X, 0), new(0, size.Y), size }.Select(Ground).Select(p => new Vector2(p.X, p.Z)).ToArray();
        var view = new Rect2(corners[0], Vector2.Zero);
        foreach (var corner in corners) view = view.Expand(corner);
        // Trees just outside the picture still cast shadows into it.
        view = view.Grow(64);
        // Mountains below the picture reach up into it and those on the side of the sun cast long shadows.
        float high = railway.Rules.Land.Highest;
        var down = Toward * high;
        var seen = view.Merge(new(view.Position + down, view.Size));
        view = seen.Merge(new(view.Position + new Vector2(Ink.Sun.X, Ink.Sun.Z) / Ink.Sun.Y * high, view.Size));
        scenery.Aim(game.Seed, railway.Rules.PineForest, railway.Land, railway.Rules.Land, rails.Paths, [.. railway.Industry.Actors.Select(a => new Site(a.X, a.Y, Industry.Footprint))], view, seen, wait);
        if (wait) scenery.Finish(); else scenery.Advance(3);
        if (top != scenery.Top) PlaceCamera();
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
        if (ticks > 0) { game.Run(ticks); stale = true; }
        Refresh();
    }

    // Matches the picture to the game. Reads only.
    private void Refresh()
    {
        if (stale)
        {
            stale = false;
            trains = railway.Trains;
            posts.Display(railway);
        }
        models.Display(railway, trains, fraction, inspector.Train, inspector.Depot);
        posts.Visible = models.Visible = showRails;
        places.Display(railway, inspector.Actor);
        inspector.Display(railway, trains);
        cards.Display(railway.Industry);
        var size = GetViewport().GetVisibleRect().Size;
        minimap.Display(railway, trains, [.. new[] { Vector2.Zero, new(size.X, 0), new(0, size.Y), size }.Select(Ground).Select(p => new Vector2(p.X, p.Z))]);
        ShowGoal();
        bar.Display(paused, speed, game.Tick);
        if (!building) ShowStatus();
    }

    private void ShowGoal()
    {
        goalPanel.Visible = Steel;
        if (!Steel) return;
        var industry = railway.Industry;
        string Left(long? amount, string unit) => amount is { } a ? $"{a:N0}{unit}" : "any number";
        string done = industry.FinishedAt is { } at && at / GameTime.TicksPerSecond is var s ? $"   /   Finished in {s / 3600}:{s / 60 % 60:00}:{s % 60:00}" : "";
        string text = $"Steel for the city   {industry.Delivered} / {railway.Rules.SteelGoal} t{done}\nTrack {Left(railway.TrackLeftMm / 1000, " m")}   Locomotives {Left(railway.LocomotivesLeft, "")}   Wagons {Left(railway.WagonsLeft, "")}";
        if (goal.Text != text) goal.Text = text;
    }

    private string Hint()
    {
        if (!Steel) return railway.Depots.IsEmpty ? "Press B, then D, to place a depot" : "Click a depot or a train to open it";
        if (cards.Held is { } held)
        {
            var kind = railway.Industry.Hand[held - 1];
            var (depot, actor) = Target(GetViewport().GetMousePosition());
            string? why = depot != null ? railway.Industry.WhyNotOnDepot(held) : actor is { } a ? railway.Industry.WhyNotOnActor(held, a) : null;
            return depot == null && actor == null ? kind == CardKind.Equipment ? "Drop this card on an actor" : "Drop this card on a depot" :
                why ?? $"Release to play {kind.Title()} on {(depot is { } d ? $"depot {d}" : railway.Industry.Find(actor!.Value)!.Kind.Title())}";
        }
        return railway.Tracks.IsEmpty ? "Press B to build a line between two places" : "Click a place, a depot or a train to open it";
    }

    private void ShowStatus()
    {
        if (noticeUntil < Time.GetTicksMsec()) notice = null;
        else if (notice == null) noticeUntil = 0;
        if (Time.GetTicksMsec() < captionDue) return;
        captionDue = Time.GetTicksMsec() + 100;
        string state = showRails ? $"Railway   /   {Counts()}" : "Forest view";
        caption.Text = $"{notice ?? state}\n{Hint()}\nB build    Q/E rotate    R rail    M map    Home reset";
    }

    private string Counts()
    {
        static string Count(int n, string name) => $"{n} {name}{(n == 1 ? "" : "s")}";
        string stations = Steel ? $"   {Count(railway.Stations.Length, "station")}" : "";
        return $"{Count(railway.Tracks.Length, "track")}   {Count(railway.Signals.Length, "signal")}   {Count(railway.Map.BlockCount, "block")}   {Count(railway.Depots.Length, "depot")}   {Count(railway.TrainCount, "train")}{stations}";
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
        stale = true;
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
        Start(opened);
        if (!railway.Tracks.IsEmpty)
        {
            var path = railway.Tracks[0].Path;
            var middle = path.PointAt(path.LengthMm / 2);
            Face(middle.X, middle.Y);
            PositionCamera();
        }
        Refresh();
        ShowScenery(true);
        Tell($"Opened {Path.GetFileName(file)}. Press Space to run time.");
    }

    private void Start(Session next)
    {
        if (building) ToggleBuilder();
        game = next;
        Wear(game.Style);
        inspector.Choose(null, null);
        stale = true;
        fraction = 0;
        paused = true;
        showRails = true;
    }

    // Puts a place on the land into the middle of the picture. The focus lies on the plain below it.
    private void Face(double x, double y)
    {
        var down = Toward * LandHeight(x, y);
        focus = new((float)x - down.X, 0, (float)y - down.Y);
    }

    // Where the camera stands from the middle of the picture, and how far that is sideways for every metre of height.
    private Vector3 Away => new Vector3(0, 140, 124).Rotated(Vector3.Up, yaw);
    private Vector2 Toward => new Vector2(Away.X, Away.Z) / Away.Y;
    // The highest land around the view when the camera was placed last.
    private float top;

    private void PositionCamera()
    {
        lastCursor = null;
        camera.Size = zoom;
        scenery.Zoom(zoom);
        Ink.Zoom(zoom);
        Sky.Zoom(zoom);
        models.Zoom(zoom);
        places.Zoom(zoom);
        PlaceCamera();
    }

    private void PlaceCamera()
    {
        top = scenery.Top;
        // Back away at wide orthographic zoom so the near plane stays above the ground and the mountains.
        float half = zoom * 0.45f, rise = top / Away.Normalized().Y;
        camera.Position = focus + Away.Normalized() * Mathf.Max(187, half + rise + 60);
        camera.LookAt(focus);
        // Shadows keep their shape only when the map behind them is fine. For this kind of camera Godot stretches the
        // map from the near to the far plane, so both stay close to the tallest things and the ground in the picture.
        float away = camera.Position.DistanceTo(focus);
        camera.Near = Mathf.Max(0.05f, away - half - rise - 40);
        camera.Far = sun.DirectionalShadowMaxDistance = away + half + 10;
        sun.ShadowEnabled = zoom <= 800;
    }

    private BuildPoint GroundPoint(Vector2 pixel)
    {
        var p = OnLand(pixel);
        return new(Mathf.RoundToInt(p.X), Mathf.RoundToInt(p.Y));
    }

    private void PreviewBuild(Vector2 pixel)
    {
        if (lastCursor == pixel) return;
        if (noticeUntil < Time.GetTicksMsec()) notice = null;
        lastCursor = pixel;
        var point = GroundPoint(pixel);
        overlay.Mark(tool != Tool.Depots ? [] : railway.OpenEnds.Where(e => railway.Depots.All(d => d.At != e)).Select(On));
        overlay.Circle(tool != Tool.Stations ? [] : railway.Industry.Actors.Select(a => new Vector3(a.X, (float)railway.Land.At(a.X, a.Y).Height + 0.5f, a.Y)), Industry.Reach);
        string status = tool switch
        {
            Tool.Signals => PreviewSignal(point, pixel),
            Tool.Depots => PreviewDepot(point, pixel),
            Tool.Stations => PreviewStation(point, pixel),
            Tool.Remove => PreviewRemoval(point, pixel),
            _ => PreviewTrack(point, pixel)
        };
        string Key(string key, Tool other, string name) => $"{key} {(tool == other ? "lay track" : name)}    ";
        string tools = Key("S", Tool.Signals, "signals") + Key("D", Tool.Depots, "depots") + (Steel ? Key("T", Tool.Stations, "stations") : "") + Key("X", Tool.Remove, "remove track");
        caption.Text = $"{(tool switch { Tool.Signals => "SIGNALS", Tool.Depots => "DEPOTS", Tool.Stations => "STATIONS", Tool.Remove => "REMOVE TRACK", _ => "BUILD TRACK" })}   /   {notice ?? status}\n{Counts()}   Each color is one block\n" +
            $"{tools}Right click cancel    Z undo track    Middle drag pan    M map    B exit";
    }

    // A place on track with its height in metres.
    private (RailPose Pose, double Height) On(TrackPoint at) => (railway.PoseAt(at), railway.HeightMm(at) / 1000d);

    private string PreviewTrack(BuildPoint point, Vector2 pixel)
    {
        if (anchor is { } from && from != point)
        {
            var proposal = railway.Preview(from, point);
            overlay.ShowProposal(camera, railway, Pose(proposal.Start, from), proposal.Path is { } path ? new BuiltTrack(path, proposal.StartHeightMm, proposal.EndHeightMm) : (BuiltTrack?)null, pixel, proposal.Valid, proposal.Start != null);
            string joins = proposal.End != null ? "   /   Joins track" : "";
            return proposal.Error ?? $"{proposal.Path!.LengthMm / 1000.0:F1} m{Climb(proposal)}{joins}   /   Click to place";
        }
        var place = railway.Locate(anchor ?? point);
        overlay.ShowProposal(camera, railway, Pose(place, anchor ?? point), null, pixel, true, place != null);
        return anchor != null ? "Move to extend" : place != null ? "Click to join this track" : "Click to start";

        (RailPose, double) Pose(TrackPoint? at, BuildPoint open) => at is { } p ? On(p) : (new(open.X, open.Y, 0), railway.Land.At(open.X, open.Y).Height);
    }

    private static string Climb(Proposal p)
    {
        long climb = p.EndHeightMm - p.StartHeightMm;
        return (climb == 0 ? "" : $"   /   {(climb > 0 ? "Climbs" : "Falls")} {Math.Abs(climb) / 1000.0:F1} m, {p.Slope:F1}%") +
            (p.CutMm > 500 ? $"   /   Cuts {p.CutMm / 1000.0:F1} m deep" : "") + (p.FillMm > 500 ? $"   /   Bank {p.FillMm / 1000.0:F1} m high" : "");
    }

    private string PreviewSignal(BuildPoint point, Vector2 pixel)
    {
        int near = railway.SignalNear(point);
        if (near >= 0)
        {
            overlay.ShowProposal(camera, railway, On(railway.Signals[near].At), null, pixel, true, true);
            return railway.Signals[near].Way switch
            {
                SignalWay.Both => "Two-way signal   /   Click to make it one-way",
                SignalWay.Forward => "One-way signal   /   Click to turn it round",
                _ => "One-way signal   /   Click to remove it"
            };
        }
        var (at, error) = railway.PreviewSignal(point);
        overlay.ShowProposal(camera, railway, at is { } p ? On(p) : null, null, pixel, error == null, false);
        return at == null ? "Point at track" : error ?? "Click to place a signal";
    }

    private string PreviewDepot(BuildPoint point, Vector2 pixel)
    {
        if (railway.DepotNear(point) is { } near)
        {
            overlay.ShowProposal(camera, railway, On(near.At), null, pixel, true, true);
            return $"Depot {near.Id}   /   Click to remove it";
        }
        var (at, error) = railway.PreviewDepot(point);
        overlay.ShowProposal(camera, railway, at is { } p ? On(p) : null, null, pixel, error == null, false);
        return at == null ? railway.OpenEnds.Any() ? "Click an open end of track, marked with a ring" : "Lay track first. A depot stands at an open end" : error ?? "Click to place a depot";
    }

    private string PreviewStation(BuildPoint point, Vector2 pixel)
    {
        if (railway.StationNear(point) is { } near)
        {
            overlay.ShowProposal(camera, railway, On(near.At), null, pixel, true, true);
            return $"Station {near.Id}   /   Click to remove it";
        }
        var (at, actor, error) = railway.PreviewStation(point);
        overlay.ShowProposal(camera, railway, at is { } p ? On(p) : null, null, pixel, error == null, false);
        return at == null ? "Point at track inside a circle. A train stops there with its front" : error ?? $"Click to place a station for the {actor!.Kind.Title().ToLowerInvariant()}";
    }

    private string PreviewRemoval(BuildPoint point, Vector2 pixel)
    {
        var (found, error) = railway.PreviewRemoval(point);
        var track = found is { } i ? railway.Tracks[i] : null;
        overlay.ShowProposal(camera, railway, track == null ? null : On(new(found!.Value, 0)), track is { } t ? new BuiltTrack(t.Path, t.StartHeightMm, t.EndHeightMm) : (BuiltTrack?)null, pixel, error == null, false);
        return track == null ? "Point at track" : error ?? $"Click to remove {track.Path.LengthMm / 1000.0:F1} m of track";
    }

    private void ClickStation(BuildPoint point)
    {
        if (railway.StationNear(point) is { } near) Apply("station", "remove", $"{near.Id}");
        else Apply("station", "add", $"{point.X}", $"{point.Y}");
    }

    private void ClickDepot(BuildPoint point)
    {
        if (railway.DepotNear(point) is { } near) Apply("depot", "remove", $"{near.Id}");
        else Apply("depot", "add", $"{point.X}", $"{point.Y}");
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
        tool = Tool.Track;
        inspector.Choose(null, null);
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
        showRails = true;
        PreviewBuild(GetViewport().GetMousePosition());
    }

    private bool BuildInput(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.B) { ToggleBuilder(); return true; }
            if (!building) return false;
            if (key.Keycode == Key.R) return true;
            if (key.Keycode is not (Key.S or Key.D or Key.T or Key.X or Key.Escape or Key.Z)) return false;
            if (key.Keycode == Key.Escape && anchor == null && tool == Tool.Track) { ToggleBuilder(); return true; }
            bool undo = key.Keycode == Key.Z;
            var wanted = key.Keycode switch { Key.S => Tool.Signals, Key.D => Tool.Depots, Key.T => Tool.Stations, Key.X => Tool.Remove, _ => Tool.Track };
            if (!undo) tool = tool == wanted ? Tool.Track : wanted;
            anchor = null;
            lastCursor = null;
            notice = null;
            if (undo) Apply("track", "undo");
            return true;
        }
        if (!building || input is not InputEventMouseButton { Pressed: true } button) return false;
        notice = null;
        if (button.ButtonIndex == MouseButton.Right)
        {
            if (anchor == null) tool = Tool.Track;
            anchor = null;
        }
        else if (button.ButtonIndex == MouseButton.Left)
        {
            var point = GroundPoint(button.Position);
            if (tool == Tool.Signals) ClickSignal(point);
            else if (tool == Tool.Depots) ClickDepot(point);
            else if (tool == Tool.Stations) ClickStation(point);
            else if (tool == Tool.Remove) Apply("track", "remove", $"{point.X}", $"{point.Y}");
            else if (anchor is not { } from) anchor = point;
            else if (Apply("track", "build", $"{from.X}", $"{from.Y}", $"{point.X}", $"{point.Y}"))
                anchor = point;
        }
        else return false;
        lastCursor = null;
        PreviewBuild(button.Position);
        return true;
    }

    // Where the land is under a point on the screen, with the cuttings and banks around track.
    private Vector2 OnLand(Vector2 pixel)
    {
        var plain = Ground(pixel);
        int high = railway.Rules.Land.Highest;
        if (high == 0) return new(plain.X, plain.Z);
        var start = new Vector2(plain.X, plain.Z) + Toward * high;
        var line = new Rect2(plain.X, plain.Z, 0, 0).Expand(start).Grow((float)Earthworks.Reach);
        var near = railway.Tracks.Where(t => t.Path.Within(line.GetCenter().X, line.GetCenter().Y, line.Size.Length() / 2)).Select(Scenery.Of);
        var (x, y) = new Earthworks(railway.Land, [.. near]).Hit(start.X, start.Y, high, -Toward.X, -Toward.Y);
        return new((float)x, (float)y);
    }

    private float LandHeight(double x, double y) => (float)new Earthworks(railway.Land, [.. railway.Tracks.Where(t => t.Path.Within(x, y, Earthworks.Reach)).Select(Scenery.Of)]).At(x, y).Height;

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
        else if (key.Keycode == Key.F5) Tell($"Wind {(Ink.ToggleWind() ? "on" : "off")}");
        else if (key.Keycode == Key.F6) Tell($"Soft light {(Lens.ToggleLight(picture, posts) ? "on" : "off")}");
        else if (key.Keycode == Key.F7) Tell($"Anti-aliasing {Lens.NextSmoothing(GetViewport())}");
        else if (key.Keycode == Key.F8) Tell($"Highlights {(Ink.Toggle(3) ? "on" : "off")}");
        else if (key.Keycode == Key.F10)
        {
            Wear((MapStyle)(((int)shown + 1) % MapStyles.Count));
            Tell($"Style {Palette.Of(shown).Title}{(shown == game.Style ? "" : ", only a preview")}");
        }
        else if (key.Keycode == Key.F1)
        {
            Tell($"Paint {(Ink.Toggle(0) ? "on" : "off")}");
            scenery.Sharpen();
        }
        else if (key.Keycode == Key.F9) Tell($"Map of the land: {scenery.Ground.NextMap()}");
        else if (key.Keycode == Key.F2) Tell($"Ambient occlusion {(Ink.Toggle(1) ? "on" : "off")}");
        else if (key.Keycode == Key.F3) Tell($"Ink {Ink.NextOutline()}");
        else if (key.Keycode == Key.F4) Tell($"Grain {(Ink.Toggle(2) ? "on" : "off")}");
        else return false;
        Refresh();
        return true;
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Echo: false } press && PlaybackInput(press)) return;
        if (BuildInput(input)) return;
        if (!building && input is InputEventMouseButton { ButtonIndex: MouseButton.Left } left)
        {
            var from = pressed;
            pressed = left.Pressed ? left.Position : null;
            if (!left.Pressed && from is { } start && start.DistanceTo(left.Position) < 6 && showRails)
            {
                var (train, depot) = models.Pick(camera, left.Position);
                inspector.Choose(train, depot, train == null && depot == null ? places.Pick(camera, left.Position) : null);
                Refresh();
            }
            return;
        }
        if (input is InputEventKey { Pressed: true, Keycode: Key.Escape }) { inspector.Choose(null, null); return; }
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
            if (key.Keycode == Key.R) showRails = !showRails;
            if (key.Keycode == Key.M && Steel)
            {
                // The small map shows the whole country. This is the widest view of the land.
                zoom = 1600;
                yaw = 0;
            }
            else if (key.Keycode == Key.M)
            {
                focus = Vector3.Zero;
                yaw = 0;
                var size = GetViewport().GetVisibleRect().Size;
                zoom = 1.15f * Mathf.Max(2 * PineCrossing.HalfWidth * size.Y / size.X, 2 * PineCrossing.HalfHeight);
            }
            if (key.Keycode == Key.Home)
            {
                (yaw, zoom) = (-0.57f, Steel ? 1100 : 65);
                if (Steel && railway.Industry.Actors.First(a => a.Kind == ActorKind.Steelworks) is var works) Face(works.X, works.Y);
                else focus = Vector3.Zero;
            }
            captionDue = 0;
        }
        else return;
        PositionCamera();
    }

    public override void _Process(double delta)
    {
        Sky.Drift((float)delta);
        double elapsed = clock.Elapsed.TotalSeconds;
        clock.Restart();
        Elapse(elapsed);
        ShowScenery();
        if (building) PreviewBuild(GetViewport().GetMousePosition());
        int turn = (Input.IsKeyPressed(Key.E) ? 1 : 0) - (Input.IsKeyPressed(Key.Q) ? 1 : 0);
        if (turn == 0) return;
        // The hill in the middle of the picture stays there.
        var middle = turn == 0 ? default : OnLand(GetViewport().GetVisibleRect().GetCenter());
        yaw += turn * (float)delta;
        if (turn != 0) Face(middle.X, middle.Y);
        PositionCamera();
    }
}
