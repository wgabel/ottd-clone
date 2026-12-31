using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Transport.Persistence;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

// Playable client. Launch.cs reads the options for starting it.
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
    private Session game = Session.PineCrossing(Seed);
    // Land with textures and smooth light. Otherwise everything is a comic book with ink, brush marks and paper.
    private bool textured = true;
    private Railway railway => game.Railway;
    // The land in the picture. Only the workshop shows another one than that of the rules.
    private Relief Land => shaped ?? railway.Land;
    // Made behind the loading screen, like everything below that has no value yet.
    private SceneryTiles scenery = null!;
    private (RailMap? Map, bool Shown, ImmutableArray<BuiltTrack> Paths) rails = (null, true, []);
    private readonly BuildOverlay overlay = new() { Visible = false };
    // The tool in the hand of the player. Without one a click opens things.
    private Tool? tool;
    private bool building => tool != null;
    private bool openedConstruction;
    private BuildPoint? anchor;
    // Metres above the land at which the player places the next end of track. Negative ones lie in a cutting.
    private int raised;
    // The end of the first guiding line of a curve.
    private BuildPoint? corner;
    private Laying laying = Laying.Free;
    // Whether straight and curved track comes in pairs.
    private bool twice;
    // Whether new track in open ground keeps to the grid, and whether the grid shows while the player lays track.
    private bool snapping = true, gridded = true, following = true;
    // Whether the tool for signals places path signals.
    private bool paths;
    private Vector2? lastCursor;
    // Where the left button went down with the tool that removes track.
    private (BuildPoint From, Vector2 Pixel)? cut;
    // How wide the brush for land is, in metres, and the seconds since its last step while the left button is down.
    private int brush = Railway.UsualBrush;
    private double? stroke;
    private const double StrokeStep = 0.5;
    private const float DragFrom = 6;
    private bool showRails = true;
    private float yaw = -0.57f, zoom = 65;
    // How far the player raised the camera above the angle that belongs to the zoom, or lowered it, in radians.
    private float lean;
    // The camera looks down steeply at wide views and sinks towards the land in close ones. Angles are in radians and views in metres.
    private const float Closest = 24, SteepFrom = 400;
    private static readonly float Steep = MathF.Atan2(140, 124), Shallow = Mathf.DegToRad(30), MostLean = Mathf.DegToRad(10);
    private float Pitch => Mathf.Lerp(Usual, Mathf.Pi / 2, Swung);
    private float Usual => Mathf.Lerp(Shallow, Steep, Mathf.Clamp(MathF.Log(zoom / Closest) / MathF.Log(SteepFrom / Closest), 0, 1)) + lean;
    private Vector3 focus;
    // The plan view shows the railway as a flat drawing from straight above, always the same way round as the small map. Swing goes
    // from 0 in the usual view to 1, and the drawing shows as long as the camera is not back.
    private bool planned;
    private float swing;
    private const float SwingSeconds = 0.5f;
    private bool Plan => planned || swing > 0;
    private float Swung => Mathf.SmoothStep(0, 1, swing);
    // Where the player points in the graph of a route.
    private readonly RouteMark mark = new();
    private readonly PlanView plan = new() { Visible = false };
    // Whether perspective comes back after the plan view, which has none.
    private bool perspectiveLater;
    // A trial. With perspective far things look smaller. The angle from the top to the bottom of the picture is 30 degrees, so its top
    // still looks down in the lowest view.
    private bool perspective;
    private const float FieldOfView = 30;
    // How many metres away the camera stands with perspective for every metre that the view is high in its middle.
    private static readonly float Apart = 0.5f / MathF.Tan(Mathf.DegToRad(FieldOfView / 2));
    // How high the land in the middle of the picture is and how far one can see. Both only matter with perspective.
    private float level, reach;
    // How high the land is that the player drags.
    private float grabbed;
    // Where Home leads, as a place and the height of the view.
    private static readonly (int X, int Y, float Size) Crossing = (0, 0, 65);
    private (int X, int Y, float Size) opening = Crossing;
    private const uint Seed = 12345;
    // Elapsed real time becomes whole ticks. The remainder waits for the next frame.
    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    private double fraction;
    private bool paused;
    private int speed = 1;
    private SignalPosts posts = null!;
    // Holds everything of the interface and gives it the theme.
    private readonly Control screen = new() { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Ui.Theme };
    private readonly GameBar bar = new();
    private readonly TopBar upper;
    private readonly ErrorLog errors = new();
    private TrainModels models = null!;
    private readonly FrameMeter meter = new();
    private readonly ScaleBar scale = new();
    private readonly Inspector inspector = new();
    private Places places = null!;
    private readonly MiniMap minimap = new();
    private readonly CardHand hand = new();
    private readonly CardPicker picker = new();
    private readonly Option[] options;
    private readonly OptionPanel optionPanel;
    private readonly Label pausePanel = Ui.Label("Time is paused. Click play", 0, Ui.Lit);
    private bool Full => railway.Rules.Industry;
    // Read again only after the game has changed.
    private ImmutableArray<TrainView> trains = [];
    private bool stale = true;
    // The button that went down over the land, where it did and where the pointer was last. A short way is a click and a longer one
    // moves or turns the camera.
    private (MouseButton Button, Vector2 From, Vector2 Last, bool Dragged)? grip;
    // Whether the player was removing a stretch of track when the right button went down.
    private bool cutting;
    // The land that stays in the middle while the middle button turns the camera.
    private Vector2? pivot;
    private FileDialog files = null!;
    private static readonly string[] gameFiles = ["*.rail.json;Railway saves", "*.json;JSON files"];
    private string? notice;
    private ulong noticeUntil;
    private ulong captionDue;

    public Main()
    {
        Ink.Register();
        options = Options();
        optionPanel = new(options, Step);
        upper = new(optionPanel);
    }

    public override async void _Ready()
    {
        OS.AddLogger(errors);
        AddChild(loading);
        await Load("Loading", async () =>
        {
            await Prepare();
            Assemble();
            await RunArguments(OS.GetCmdlineUserArgs());
        });
    }

    // Puts the parts of the client together.
    private void Assemble()
    {
        AddChild(camera);
        camera.Current = true;
        PositionCamera();
        // The shaders decide the colors of light and shade. The lamp only tells them where shadows fall.
        AddChild(sun);
        AddChild(new WorldEnvironment { Environment = picture });
        Lens.Smooth(GetViewport());
        Lens.Light(picture, posts);
        AddChild(Ink.Contact());
        AddChild(Ink.Haze());
        AddChild(plan);
        AddChild(overlay);
        AddChild(mark);
        AddChild(posts);
        AddChild(models);
        AddChild(places);
        AddChild(scenery);
        AddChild(screen);
        screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var corner = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var told = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        corner.AddChild(told);
        (caption.AutowrapMode, caption.CustomMinimumSize) = (TextServer.AutowrapMode.WordSmart, new(300, 0));
        told.AddChild(scale);
        told.AddChild(caption);
        told.AddChild(pausePanel);
        Ui.Pin(corner, Control.LayoutPreset.BottomLeft, Ui.Margin, -26);
        // Windows come after the bars, so that they lie on top.
        foreach (var part in new Control[] { bar, corner, meter, minimap, hand, inspector, optionPanel, upper, picker }) screen.AddChild(part);
        upper.CityWanted += ShowCity;
        hand.Find = CardSpots;
        hand.ChoiceWanted += picker.Open;
        hand.Dropped += UseCard;
        picker.Chosen += kind => Apply("card", "choose", kind.Word());
        minimap.Chosen += place => { Face(place.X, place.Y); PositionCamera(); };
        upper.NewRequested += () => NewGame((uint)Random.Shared.Next(1, 1_000_000));
        upper.Asked += Tell;
        upper.TestGoodsWanted += () => Apply("debug", "goods");
        bar.ToolChosen += Hold;
        bar.LayingChosen += Lay;
        bar.DoubleToggled += () => { twice = !twice; Lay(laying, this.corner); };
        bar.GridToggled += ToggleGrid;
        bar.SnapToggled += ToggleSnapping;
        bar.FollowToggled += ToggleFollowing;
        bar.PathsChosen += chosen => { (paths, lastCursor) = (chosen, null); Refresh(); };
        bar.UndoRequested += Undo;
        bar.BrushChosen += size => { brush = size; lastCursor = null; };
        bar.MapRequested += ShowAll;
        bar.HomeRequested += ShowStart;
        bar.TrainChosen += id =>
        {
            Take(null);
            inspector.Choose(id, null);
            var at = railway.PoseInTrain(id, 0) ?? (trains.FirstOrDefault(t => t.Id == id)?.Depot is { } depot ? railway.PoseAt(railway.Depots.First(d => d.Id == depot).At) : null);
            if (at is { } pose) { Face(pose.X, pose.Y); PositionCamera(); }
        };
        bar.RouteChosen += id => { Take(null); inspector.Choose(new Inspector.Chosen(Route: id)); };
        bar.RouteWanted += () => { Take(null); if (railway.Yards.Length < 2) Tell("A route needs at least two freight yards"); else inspector.Draft(); };
        bar.TrainMoved += (id, route) => { if (trains.FirstOrDefault(t => t.Id == id) is { } train && train.RouteId != route) Apply("train", "route", $"{id}", route?.ToString() ?? "none"); };
        inspector.PlaceWanted += at => { var pose = railway.PoseAt(at); Face(pose.X, pose.Y); PositionCamera(); };
        upper.PlanToggled += TogglePlan;
        inspector.Order = Apply;
        inspector.Models = models;
        inspector.Created += () => inspector.Choose(trains[^1].Id, null);
        upper.PauseToggled += () => paused = !paused;
        upper.SpeedChosen += chosen => { speed = chosen; paused = false; };
        upper.OpenRequested += () => AskForFile(false);
        upper.SaveRequested += () => AskForFile(true);
        upper.LineworkWanted += () => Tell(OS.ShellOpen(TopBar.Linework) == Error.Ok ? "The linework tool opens in your browser" : "Could not open the linework tool. Open tools/linework/index.html yourself");
        upper.ReportRequested += () => { if (WriteReport() is { } file) OS.ShellShowInFileManager(file); };
        files = new FileDialog { Access = FileDialog.AccessEnum.Filesystem, Filters = gameFiles, UseNativeDialog = true };
        files.FileSelected += file =>
        {
            if (files.FileMode == FileDialog.FileModeEnum.SaveFile) { if (workshop != null) SaveDesign(file); else SaveGame(file); }
            else if (workshop != null) OpenDesign(file); else OpenGame(file);
        };
        AddChild(files);
    }

    // Gives the ground and the light their colors. The lamp must follow the sun of the shaders.
    private void Tint()
    {
        var palette = textured ? Palette.Textured : Palette.Comic;
        Ink.Wear(palette, textured);
        Cliffs.Wear(palette, textured);
        sun.LookAtFromPosition(Vector3.Zero, -Ink.Sun);
    }

    // Gives everything its colors, one part for each step of the result.
    private IEnumerable<object?> Coloring()
    {
        bare = false;
        var palette = Palette.Comic;
        Tint();
        foreach (var part in scenery.Wear(palette)) yield return part;
        models.Wear(palette);
        yield return null;
        places.Wear(palette);
        yield return null;
    }

    // What the land of new worlds is like.
    private string mountains = "medium", hills = "medium", ravines = "medium", lakes = "medium", craters = "medium";
    // World options with a number, such as --land-height 200, passed on as they are.
    private string[] tuned = [];

    // The complete game. The seed decides the map.
    private async void NewGame(uint seed) => await Load($"Map {seed}", () => MakeGame(seed));

    private async Task MakeGame(uint seed)
    {
        loading.Title = $"Map {seed}";
        await Enter(await Create(["--game", "--seed", $"{seed}", "--mountains", mountains, "--hills", hills, "--ravines", ravines, "--lakes", lakes, "--craters", craters, .. tuned]));
        ShowStart();
        Refresh();
        Tell($"Map {seed}. Bring coal for energy and food for the village");
    }

    // The first yard.
    private (int X, int Y, float Size) FirstView()
    {
        if (railway.Yards.IsEmpty) return (railway.Industry.Actors[0].X, railway.Industry.Actors[0].Y, 420);
        return ((int)railway.Yards[0].X, (int)railway.Yards[0].Y, 420);
    }

    private void ShowCity()
    {
        if (railway.Industry.CityPlace is not { } city) return;
        Take(null);
        inspector.Choose(null, null, city.Id);
    }

    private const string PickYard = "Click a freight yard to add it to the route. Drag to move the view", PickDepot = "Click the depot that the train goes to. Drag to move the view";

    // A freight yard is smaller than the ground of a place, so it is tried first.
    private void OpenAt(int? train, int? depot, Vector2 pixel)
    {
        // The player is choosing for a train, so the click opens nothing else.
        if (inspector.PicksYards)
        {
            if (places.PickYard(camera, pixel) is { } chosen) inspector.AddYard(chosen); else Tell(PickYard);
            return;
        }
        if (inspector.PicksDepot)
        {
            if (models.PickDepot(camera, pixel) is { } goal) inspector.SendTo(goal); else Tell(PickDepot);
            return;
        }
        bool other = train == null && depot == null;
        int? yard = other ? places.PickYard(camera, pixel) : null;
        int? actor = other && yard == null ? places.Pick(camera, pixel) : null;
        inspector.Choose(train, depot, actor, yard);
    }

    // Follows the camera, the track and the R key. Cheap when nothing changed, so it runs every frame.
    private void ShowScenery(bool wait = false)
    {
        AimScenery(wait);
        if (wait) scenery.Finish(); else scenery.Advance(3);
        if (top != scenery.Top || low != scenery.Low) PlaceCamera();
    }

    // Tells the scenery what should be visible.
    private void AimScenery(bool wait)
    {
        if (!ReferenceEquals(rails.Map, railway.Map) || rails.Shown != showRails)
            rails = (railway.Map, showRails, showRails ? [.. Scenery.Of(railway)] : []);
        var size = GetViewport().GetVisibleRect().Size;
        Vector2[] pixels = [Vector2.Zero, new(size.X, 0), new(0, size.Y), size];
        var corners = pixels.Select(p => Ground(p)).Select(p => new Vector2(p.X, p.Z)).ToArray();
        // With perspective everything in the picture stands between the camera and the farthest land. Haze hides the rest.
        if (perspective) corners = [new(camera.Position.X, camera.Position.Z), .. pixels.SelectMany(p => new[] { Ground(p, 0, true), Ground(p, Land.Lowest, true) }).Select(p => new Vector2(p.X, p.Z))];
        var view = new Rect2(corners[0], Vector2.Zero);
        foreach (var corner in corners) view = view.Expand(corner);
        // Trees just outside the picture still cast shadows into it.
        // Tall things below it reach up into it, the more the lower the camera is.
        view = view.Grow(Mathf.Max(64, 40 * Toward.Length()));
        // Mountains below the picture reach up into it and those on the side of the sun cast long shadows. Wide views of the
        // workshop hold so much land that asking for all summits would take too long.
        var sunny = new Vector2(Ink.Sun.X, Ink.Sun.Z) / Ink.Sun.Y;
        if (skyline?.Land != Land) skyline = new(Land);
        Rect2 Reaching(Vector2 lean) => zoom > SceneryTiles.Widest ? view.Merge(new(view.Position + lean * Land.Highest, view.Size)) : skyline.Around(view, lean);
        // Craters above the picture reach down into it.
        var seen = perspective ? view : Reaching(Toward).Merge(Towers(Toward)).Merge(new(view.Position + Toward * Land.Lowest, view.Size));
        view = seen.Merge(Reaching(sunny)).Merge(Towers(sunny));
        // Towers of the city do the same.
        Rect2 Towers(Vector2 lean)
        {
            var all = view;
            if (zoom <= SceneryTiles.Widest)
                foreach (var field in Around.Town.Fields)
                    if (field.Highest > 40 && view.Merge(new(view.Position + lean * field.Highest, view.Size)).Intersection(new Rect2((float)field.X, (float)field.Y, 0, 0).Grow((float)TownField.Reach)) is var part && part.HasArea()) all = all.Merge(part);
            return all;
        }
        scenery.Aim(game.Seed, railway.Rules.PineForest, Land, railway.Rules.Land, rails.Paths, Around, view, seen, wait, workshop?.Gullies);
    }

    // Turns real time into whole ticks. A frame never makes up for more than a quarter of a second.
    private void Elapse(double seconds)
    {
        // The panel still answers to the player while the game is paused. Time also stands still while they choose a card.
        if (paused || picker.Visible) { Refresh(); return; }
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
        (models.Picking, models.Faded) = (inspector.PicksDepot, inspector.PicksYards);
        (places.Picking, places.Faded) = (inspector.PicksYards, inspector.PicksDepot);
        models.Display(railway, trains, fraction, inspector.Train, inspector.Depot);
        posts.Visible = models.Visible = showRails && !Plan;
        places.Visible = !Plan;
        plan.Visible = Plan;
        picture.GlowEnabled = Lens.Soft && !Plan;
        places.Display(railway, inspector.Actor, inspector.Yard);
        FieldLines.Display(railway.Industry.City, game.CityFields);
        places.Smoke(Around.Town, Land, rails.Paths);
        if (Plan) plan.Display(camera, railway, trains, fraction, showRails, models, inspector);
        TellGrowth();
        inspector.Display(railway, game.CityFields, trains, paused);
        mark.Display(camera, railway, inspector.Pointed);
        pausePanel.Visible = paused && workshop == null;
        var size = GetViewport().GetVisibleRect().Size;
        minimap.Display(railway, trains, [.. new[] { Vector2.Zero, new(size.X, 0), new(0, size.Y), size }.Select(p => Ground(p, 0, true)).Select(p => new Vector2(p.X, p.Z))]);
        minimap.Avoid(bar);
        ShowCards();
        scale.Display(zoom / size.Y);
        bar.Display(tool, laying, twice, gridded, snapping, following, paths, brush, Full, railway.Tracks.Length > 0, railway, trains, planned);
        upper.Display(railway, game.Tick, paused, speed, planned);
        optionPanel.Display();
        if (!building) ShowStatus();
    }

    private string Hint()
    {
        if (!showRails) return "The railway is hidden. The options of the picture show it again";
        if (inspector.PicksYards) return PickYard;
        if (inspector.PicksDepot) return PickDepot;
        if (planned) return "The plan view only shows the railway. Click a place, a depot or a train to open it";
        if (!Full) return railway.Depots.IsEmpty ? "Lay track and place a depot with the tools below" : "Click a depot or a train to open it";
        if (railway.Crawling) return "No energy is left, so trains crawl. Bring coal to a storage";
        return railway.Yards.Length < 2 ? "Lay track from the village to the coal mine and place a freight yard there" : "Click a place, a depot or a train to open it";
    }

    private void ShowStatus()
    {
        if (noticeUntil < Time.GetTicksMsec()) notice = null;
        else if (notice == null) noticeUntil = 0;
        if (Time.GetTicksMsec() < captionDue) return;
        captionDue = Time.GetTicksMsec() + 100;
        if (workshop != null) { caption.Text = $"{notice ?? "Click a step to see its numbers"}\nN next place{(workshop.Kind.Old == null ? "" : "    C compare")}    G gray    Middle drag rotate    Drag pan    Wheel zoom    F1 look"; return; }
        caption.Text = notice ?? Hint();
    }

    // How far the city of this game had come at the last look.
    private (Session? Game, int Stage) grown;
    private void TellGrowth()
    {
        int stage = railway.Industry.City?.Stage ?? 0;
        var before = grown;
        grown = (game, stage);
        // A game that was just opened tells nothing.
        if (!ReferenceEquals(before.Game, game) || before.Stage == stage) return;
        var (last, now) = (City.Stages[before.Stage], City.Stages[stage]);
        string more = string.Join(" and ", now.Needs.Where(n => last.Needs.All(o => o.Resource != n.Resource)).Select(n => n.Resource.Name()));
        Tell($"{now.People:N0} people! {(now.Title == last.Title ? $"Checkpoint {stage} of {City.Checkpoints}" : $"The city is now a {now.Title.ToLowerInvariant()}")}{(more == "" ? "" : $". It needs {more} too")}{(now.Reach == last.Reach ? "" : $". It takes goods from storages within {now.Reach:N0} m now")}");
    }

    // How many cards the player had to choose at the last look, and whether the window for it still has to open.
    private (Session? Game, int Waiting, bool Wanted) dealt;
    private void ShowCards()
    {
        int waiting = Full ? railway.CardsToChoose : 0;
        // In a game that was just opened the choice waits at the edge.
        bool wanted = waiting > 0 && ReferenceEquals(dealt.Game, game) && (dealt.Wanted || waiting > dealt.Waiting);
        // Never interrupts what the player is doing with the mouse.
        if (wanted && !building && !Plan && grip == null && !hand.Dragging && !files.Visible && !inspector.PicksYards && !inspector.PicksDepot) { wanted = false; picker.Open(); }
        dealt = (game, waiting, wanted);
        if (Plan) hand.Cancel();
        hand.Visible = Full && !Plan;
        hand.Display(railway.Cards.Hand, waiting > 0 && !picker.Visible, TopBar.Tall + 40, minimap.Position.Y - 20);
        picker.Display(railway);
    }

    // What a card can be dropped on, where it is on the screen.
    private CardSpot[] CardSpots(CardKind kind)
    {
        float metre = GetViewport().GetVisibleRect().Size.Y / camera.Size;
        CardSpot[] Seen(IEnumerable<(int Id, Vector3 At, float Radius)> all) => [.. all.Where(a => !camera.IsPositionBehind(a.At)).Select(a => new CardSpot(a.Id, camera.UnprojectPosition(a.At), Mathf.Clamp(a.Radius * metre, 26, 160)))];
        return Railway.CardOf(kind).Target switch
        {
            CardTarget.Place => Seen(railway.Industry.Actors.Where(a => railway.WhyNotCard(kind, a.Id) == null).Select(a => (a.Id, new Vector3(a.X, LandHeight(a.X, a.Y), a.Y), 60f))),
            CardTarget.Storage => Seen(railway.Yards.Where(y => railway.WhyNotCard(kind, y.Id) == null).Select(y => (y.Id, Point(y.PlaceAt(0, (Yard.GoodsFrom + Yard.Edge) / 2.0), y.HeightMm), 45f))),
            _ => Seen(trains.Select(t => (t.Id, (railway.PlaceInTrain(t.Id, t.LengthMm / 2) ?? InDepot(t)) is var (pose, mm) ? Point(pose, mm) : Vector3.Zero, 12f)))
        };

        static Vector3 Point(RailPose p, long mm) => new((float)p.X, mm / 1000f, (float)p.Y);
        // A train that is parked or just leaves has no place on the track.
        (RailPose, long)? InDepot(TrainView t) => railway.PlaceInTrain(t.Id, 0) ?? (railway.Depots.FirstOrDefault(d => d.Id == t.Depot) is { } depot ? (railway.PoseAt(depot.At), railway.HeightMm(depot.At)) : null);
    }

    private void UseCard(CardKind kind, int? target)
    {
        var card = Railway.CardOf(kind);
        if (target is not { } id) { Tell($"Drop {card.Title.ToLowerInvariant()} on {CardView.Goal(card.Target)} with a ring"); return; }
        if (Apply(card.Target == CardTarget.Trains ? ["card", "use", kind.Word()] : ["card", "use", kind.Word(), $"{id}"])) Tell($"{card.Title}. {card.Text}");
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
        files.Title = $"{(save ? "Save" : "Open")} {(workshop != null ? "design" : "game")}";
        if (save && string.IsNullOrEmpty(files.CurrentFile)) files.CurrentFile = workshop != null ? $"my.{workshop.Kind.Extension}" : "railway.rail.json";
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

    // Writes a file that holds everything needed to look into a problem. Returns its path.
    private string? WriteReport()
    {
        string folder = Path.Combine(OS.GetUserDataDir(), "reports"), file = Path.Combine(folder, $"report-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        string? chosen = inspector.Route is { } r ? $"route {r}" : inspector.Train is { } t ? $"train {t}" : inspector.Depot is { } d ? $"depot {d}" : inspector.Actor is { } a ? $"actor {a}" : inspector.Yard is { } y ? $"yard {y}" : null;
        try
        {
            Directory.CreateDirectory(folder);
            Report.Write(game, file, new(paused, speed, tool is { } held ? GameBar.Title(held) : null, chosen,
                FormattableString.Invariant($"{focus.X:F0} {focus.Z:F0} {zoom:F0}"), errors.Errors));
            Tell($"Wrote {Path.GetFileName(file)}. Send this file from the folder that opens");
            return file;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell($"Could not write the report. {e.Message}"); return null; }
    }

    // The current game stays untouched if the file cannot be read.
    private async void OpenGame(string file) => await Load(Path.GetFileName(file), () => ReadGame(file));

    private async Task ReadGame(string file)
    {
        loading.Title = Path.GetFileName(file);
        loading.Begin("Reading the save");
        Session opened;
        try { opened = await Work(() => Session.Read(file)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Tell($"Could not open {Path.GetFileName(file)}. {e.Message}");
            return;
        }
        await Enter(opened);
        if (!railway.Tracks.IsEmpty)
        {
            var path = railway.Tracks[0].Path;
            var middle = path.PointAt(path.LengthMm / 2);
            if (!railway.Rules.PineForest && !Full) opening = ((int)middle.X, (int)middle.Y, 260);
            Face(middle.X, middle.Y);
            PositionCamera();
        }
        Refresh();
        Tell($"Opened {Path.GetFileName(file)}. Press play to let time run.");
    }

    private void Start(Session next, bool keepWorkshop = false)
    {
        if (building) Take(null);
        if (!keepWorkshop) CloseWorkshop();
        game = next;
        opening = Full ? FirstView() : Crossing;
        if (bare) foreach (var _ in Coloring()) { }
        Ink.Rock(RockPaint.Game, railway.Land);
        inspector.Choose(null, null);
        stale = true;
        fraction = 0;
        paused = true;
        showRails = true;
    }

    // Puts a place on the land into the middle of the picture. The focus lies on the plain below it.
    private void Face(double x, double y)
    {
        level = Mathf.Max(0, LandHeight(x, y));
        Centre(x, y);
    }

    // The same without changing how far away the camera is, so that nothing jumps while the camera turns.
    private void Centre(double x, double y)
    {
        pivot = null;
        var down = Toward * LandHeight(x, y);
        focus = new((float)x - down.X, 0, (float)y - down.Y);
    }

    // The direction from the middle of the picture to the camera, and how far that is sideways for every metre of height.
    private Vector3 Away => new Vector3(0, MathF.Sin(Pitch), MathF.Cos(Pitch)).Rotated(Vector3.Up, Mathf.LerpAngle(yaw, 0, Swung));
    private Vector2 Toward => new Vector2(Away.X, Away.Z) / Away.Y;
    private Skyline? skyline;
    // The highest land around the view when the camera was placed last.
    private float top, low;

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
        (top, low) = (scenery.Top, scenery.Low);
        sun.ShadowEnabled = zoom <= 800 && !Plan;
        if (perspective) { PlaceNear(); return; }
        (camera.Projection, sun.DirectionalShadowMode) = (Camera3D.ProjectionType.Orthogonal, DirectionalLight3D.ShadowMode.Orthogonal);
        // Back away at wide orthographic zoom so the near plane stays above the ground and the mountains.
        // The lower the camera, the farther away it has to stand. Things up to 30 m high fit below the near plane.
        float half = zoom * 0.51f / MathF.Tan(Pitch), rise = top / Away.Y, things = 30 / Away.Y;
        camera.Position = focus + Away * Mathf.Max(187, half + rise + things + 20);
        // Also works from straight above, where a point to look at does not tell which way is up.
        var right = Vector3.Right.Rotated(Vector3.Up, Mathf.LerpAngle(yaw, 0, Swung));
        camera.Basis = new(right, Away.Cross(right), Away);
        // Shadows keep their shape only when the map behind them is fine. For this kind of camera Godot stretches the
        // map from the near to the far plane, so both stay close to the tallest things and the ground in the picture.
        float away = camera.Position.DistanceTo(focus), far = away + half + 10 - low / Away.Y;
        camera.Near = Mathf.Max(0.05f, away - half - rise - things);
        camera.Far = sun.DirectionalShadowMaxDistance = far;
        // Nothing else is as far away as the plain is moved.
        if (low < 0) camera.Far *= 2;
        Ink.MovePlain(low < 0 ? far : 0);
    }

    // With perspective the camera stands close to the land in the middle of the picture, and never inside a mountain.
    private void PlaceNear()
    {
        const float clear = 8;
        var middle = focus + new Vector3(Toward.X, 1, Toward.Y) * level;
        var at = middle + Away * (zoom * Apart);
        for (int i = 0; i < 40 && (float)Land.At(at.X, at.Z).Height + clear - at.Y is > 0 and var missing; i++) at += Away * (missing / Away.Y + 0.01f);
        (camera.Projection, camera.Fov, camera.Position) = (Camera3D.ProjectionType.Perspective, FieldOfView, at);
        camera.LookAt(at - Away);
        float away = at.DistanceTo(middle), half = Mathf.DegToRad(FieldOfView / 2);
        reach = Mathf.Max(900, 3 * away);
        camera.Near = zoom * Apart * 0.08f;
        // The plain moves behind everything else here too, but by a factor, so that it looks the same. Its closest part must get out of reach.
        float closest = at.Y / MathF.Sin(Pitch + half) * MathF.Cos(half), times = low < 0 ? Mathf.Max(1, 1.1f * reach / closest) : 1;
        camera.Far = reach * times;
        sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits;
        sun.DirectionalShadowMaxDistance = Mathf.Min(reach, 4 * away);
        Ink.MovePlain(reach, times, away);
    }

    // The land in the middle of the picture stays there and keeps its size.
    private void TogglePerspective()
    {
        var at = Middle;
        if (perspective)
            zoom = Mathf.Clamp(camera.Position.DistanceTo(new(at.X, LandHeight(at.X, at.Y), at.Y)) / Apart, Closest, Widest);
        perspective = !perspective;
        float was = TrainModels.Fine(1);
        TrainModels.Flat = !perspective;
        Face(at.X, at.Y);
        PositionCamera();
        float times = perspective ? TrainModels.Fine(1) : 1 / was;
        foreach (var label in FindChildren("*", nameof(Label3D), true, false).OfType<Label3D>()) if (label.FixedSize) label.PixelSize *= times;
    }

    private void TogglePlan()
    {
        if (workshop != null) return;
        // The plan view only shows the railway, so the tool goes down.
        Take(null);
        planned = !planned;
        if (planned && perspective) { TogglePerspective(); perspectiveLater = true; }
        if (planned) DrawPlan(true);
        Tell($"Plan view: {(planned ? "on" : "off")}");
        Refresh();
    }

    // Nothing is built or removed in the plan view, by a decision of the owner.
    private bool OnlyShows()
    {
        if (planned) Tell("The plan view only shows the railway. Go back with V to build");
        return planned;
    }

    private void DrawPlan(bool on)
    {
        Ink.Plan(on);
        scenery.Plan(on);
        PositionCamera();
    }

    // Moves the camera between the usual and the plan view. The land in the middle of the picture stays there.
    private void Swing(double delta)
    {
        float goal = planned ? 1 : 0;
        if (swing == goal) return;
        var at = Middle;
        swing = Mathf.MoveToward(swing, goal, (float)delta / SwingSeconds);
        Centre(at.X, at.Y);
        PositionCamera();
        if (Plan) return;
        DrawPlan(false);
        if (!perspectiveLater) return;
        perspectiveLater = false;
        TogglePerspective();
    }

    private BuildPoint GroundPoint(Vector2 pixel)
    {
        var p = OnRails(pixel) ?? OnLand(pixel);
        return new(Mathf.RoundToInt(p.X), Mathf.RoundToInt(p.Y));
    }

    // The rails of a bridge under a point on the screen, or null. They hide the land behind them. Track on the ground needs no search.
    private Vector2? OnRails(Vector2 pixel)
    {
        (Vector2 At, float Height)? best = null;
        foreach (var track in Scenery.Of(railway))
        {
            if (!track.Bridge) continue;
            // The height of a sloping track depends on the place, and the place on the height.
            float height = (float)track.Height(track.Path.LengthMm / 2);
            for (int i = 0; i < 5; i++)
            {
                var p = Ground(pixel, height);
                var (mm, off) = track.Path.Nearest(p.X, p.Z);
                height = (float)track.Height(mm);
                if (i == 4 && off <= railway.Rules.Snap && (best is not { } known || height > known.Height)) best = (new(p.X, p.Z), height);
            }
        }
        return best?.At;
    }

    private void PreviewBuild(Vector2 pixel)
    {
        if (lastCursor == pixel) return;
        if (noticeUntil < Time.GetTicksMsec()) notice = null;
        lastCursor = pixel;
        var point = GroundPoint(pixel);
        overlay.Mark(tool != Tool.Depots ? [] : railway.OpenEnds.Where(e => railway.Depots.All(d => d.At != e)).Select(On));
        overlay.Guide([]);
        overlay.Tag();
        overlay.Raise("");
        overlay.NoSlope();
        overlay.Outline();
        overlay.Brush(null);
        overlay.Floors(railway.Map, []);
        overlay.Borders(tool == Tool.Yards || GameBar.Shapes(tool) ? railway : null);
        overlay.Reach(tool == Tool.Yards ? railway : null);
        string status = tool switch
        {
            Tool.Signals => PreviewSignal(point, pixel),
            Tool.Depots => PreviewDepot(point, pixel),
            Tool.Yards => PreviewYard(point, pixel),
            Tool.Remove => PreviewRemoval(point, pixel),
            Tool.Higher or Tool.Lower or Tool.Smooth => PreviewBrush(point, pixel),
            _ => PreviewTrack(point, pixel)
        };
        caption.Text = $"{GameBar.Title(tool!.Value)}   /   {notice ?? status}\nRight click {(corner != null ? "goes back one step" : anchor != null || cut != null ? "cancels this piece" : "puts the tool down")}. Drag with the right button to move the view and with the middle one to turn it.";
    }

    // A place on track with its height in metres.
    private (RailPose Pose, double Height) On(TrackPoint at) => (railway.PoseAt(at), railway.HeightMm(at) / 1000d);

    // Track beside other track, loops and circles take their height from elsewhere.
    private bool Raises => tool == Tool.Track && laying is Laying.Free or Laying.Straight or Laying.Curved;

    private string PreviewTrack(BuildPoint point, Vector2 pixel)
    {
        if (!Raises) return PreviewWay(point, pixel);
        if (raised != 0) overlay.Raise($"{(raised > 0 ? "+" : "\u2212")}{Math.Abs(raised)} m");
        return $"{PreviewWay(point with { Up = raised }, pixel)}   /   Shift and wheel change the height";
    }

    private string PreviewWay(BuildPoint point, Vector2 pixel) => laying switch
    {
        Laying.Free => PreviewFree(point, pixel), Laying.Beside => PreviewBeside(point, pixel),
        Laying.Loop => PreviewLoop(point, pixel), Laying.Circle => PreviewCircle(point, pixel), _ => PreviewGuided(point, pixel)
    };

    private Proposal Guided(BuildPoint from, BuildPoint to) =>
        laying == Laying.Straight ? railway.PreviewStraight(from, to, snapping, following) : railway.PreviewCurve(from, corner!.Value, to, snapping, following);

    private string PreviewGuided(BuildPoint point, Vector2 pixel)
    {
        (RailPose, double) At(RailPose p) => (p, railway.Land.At(p.X, p.Y).Height);
        var guide = railway.Aim(anchor ?? point, corner ?? point, laying == Laying.Curved && corner != null ? point : null, snapping);
        var start = guide.At is { } place ? On(place) : (guide.Start, railway.Land.At(guide.Start.X, guide.Start.Y).Height + guide.StartUp);
        if (anchor is not { } from)
        {
            overlay.ShowProposal(camera, railway, start, null, pixel, true, guide.At != null);
            return guide.At != null ? "Click to join this track" : "Click to start";
        }
        var first = Line(guide.Start, guide.Corner, guide.First);
        if (guide.Second == 0) overlay.Guide([first]); else overlay.Guide([first, Line(guide.Corner, guide.End, guide.Second)]);
        if (laying == Laying.Curved && corner == null)
        {
            overlay.ShowProposal(camera, railway, start, null, pixel, true, guide.At != null);
            return $"{guide.First:0.#} m   /   Click to fix the first line. The track leaves along it";
        }
        string lines = laying == Laying.Straight ? $"{guide.First:0.#} m" : $"{guide.First:0.#} m, then {guide.Second:0.#} m";
        if (twice)
        {
            var pair = Pair(from, point);
            Show(pair, start, pixel, guide.At != null);
            return $"{lines}{(pair.Error is { } wrong ? $"   /   {wrong}" : $"   /   Two tracks{Climb(pair)}{InYards([.. pair.Parts])}{(pair.Parts.Any(p => p.End != null) ? "   /   Joins track" : "")}   /   Click to place")}";
        }
        var plan = Guided(from, point);
        Tag(plan);
        overlay.ShowProposal(camera, railway, start, Track(plan), pixel, plan.Valid, guide.At != null);
        string radius = plan.Radii is not { } r ? "" : r.Most - r.Least < 0.5 ? $"   /   Circle of {r.Least:F0} m" : $"   /   Radius {r.Least:F0} to {r.Most:F0} m";
        return $"{lines}{(plan.Error is { } error ? $"   /   {error}" : $"{radius}{Climb(plan)}{InYards(plan)}{(plan.End != null ? "   /   Joins track" : "")}   /   Click to place")}";

        (RailPose, double)[] Line(RailPose a, RailPose b, double length)
        {
            // More steps than the screen can show would only cost time.
            int steps = (int)Math.Clamp(length / railway.Rules.Step, 1, 400);
            return [.. Enumerable.Range(0, steps + 1).Select(i => At(new(a.X + (b.X - a.X) * i / steps, a.Y + (b.Y - a.Y) * i / steps, a.Angle)))];
        }
    }

    private Plan Pair(BuildPoint from, BuildPoint to) =>
        laying == Laying.Straight ? railway.PlanDoubleStraight(from, to, snapping, following) : railway.PlanDoubleCurve(from, corner!.Value, to, snapping, following);

    private string PreviewBeside(BuildPoint point, Vector2 pixel)
    {
        var place = railway.PreviewBeside(anchor ?? point);
        (RailPose, double)? start = place is { } p ? (p.Pose, p.HeightMm / 1000d) : null;
        if (anchor is not { } from || from == point)
        {
            overlay.ShowProposal(camera, railway, start, null, pixel, true, false);
            return start == null ? "Point next to track" : anchor == null ? "Click to start beside this track" : "Move along the track";
        }
        var plan = railway.PlanBeside(from, point);
        Show(plan, start, pixel, plan.Parts.Length > 0 && plan.Parts[0].Start != null);
        return plan.Error ?? $"{plan.LengthMm / 1000.0:F1} m{Climb(plan)}{InYards([.. plan.Parts])}{(plan.Parts[^1].End != null ? "   /   Joins track" : "")}   /   Click to place";
    }

    // Tracks that are laid together, with their common price.
    private void Show(Plan plan, (RailPose, double)? start, Vector2 pixel, bool joins)
    {
        if (Full && !plan.Parts.IsEmpty) Tag(plan.WorthMm);
        if (!plan.Parts.IsEmpty) overlay.Slope(plan.Slope, plan.ClimbMm, plan.Parts.Length > (plan.Paired ? 2 : 1) || plan.Parts.Any(p => !p.Bends.IsEmpty));
        // The track that the player draws comes last, because the pointer is at its end.
        overlay.ShowTracks(camera, railway, start, [.. (plan.Paired ? plan.Parts.Reverse() : plan.Parts).SelectMany(p => Scenery.Of(p.Laid))], pixel, plan.Valid, joins);
    }

    // Only an icon and an amount beside the pointer, and the slope.
    private void Tag(Proposal p)
    {
        if (p.Path == null) return;
        if (Full) Tag(p.WorthMm);
        overlay.Slope(p.Slope, p.EndHeightMm - p.StartHeightMm, !p.Bends.IsEmpty);
    }
    // Track is free to lay and uses energy every day.
    private void Tag(long worthMm) => overlay.Tag(($"{Railway.TrackUseOf(worthMm):0.00} a day", true));

    private static ImmutableArray<BuiltTrack>? Track(Proposal p) => p.Path is null ? null : Scenery.Of(p.Laid);

    // The next piece goes on where this one ends.
    private void ClickTrack(BuildPoint point)
    {
        if (Raises) point = point with { Up = raised };
        // The next piece goes on from the rails, whether their height was chosen or that of other track.
        BuildPoint Laid(RailPose end) => new BuildPoint((int)Math.Round(end.X), (int)Math.Round(end.Y)) is var next && railway.Tracks[^1] is var latest
            ? next with { Up = (int)Math.Round((latest.EndHeightMm - railway.Land.HeightMm(next.X, next.Y)) / 1000d) } : next;
        if (laying == Laying.Free && snapping) point = railway.OnGrid(point);
        string[] grid = snapping ? ["--grid"] : [], follow = following ? ["--follow"] : [];
        string[] heights = [.. (anchor is { Up: not 0 and var low } ? new[] { "--start-height", $"{low}" } : []), .. (point.Up != 0 ? new[] { "--height", $"{point.Up}" } : [])];
        if (anchor is not { } from) { anchor = point; return; }
        if (laying == Laying.Free)
        {
            // On the grid the end can lie a few metres from the pointer.
            var last = railway.Preview(from, point, snapping, following).Path is { } laid ? laid.PointAt(laid.LengthMm) : new(point.X, point.Y, 0);
            if (Apply(["track", "build", $"{from.X}", $"{from.Y}", $"{point.X}", $"{point.Y}", .. heights, .. grid, .. follow])) anchor = Laid(last);
            return;
        }
        if (laying == Laying.Beside)
        {
            if (Apply("track", "beside", $"{from.X}", $"{from.Y}", $"{point.X}", $"{point.Y}")) anchor = null;
            return;
        }
        if (laying == Laying.Loop)
        {
            if (corner is not { } other) { corner = point; return; }
            if (Apply("track", "loop", $"{from.X}", $"{from.Y}", $"{other.X}", $"{other.Y}", $"{railway.LoopWidth(from, other, point)}")) (anchor, corner) = (null, null);
            return;
        }
        if (laying == Laying.Circle)
        {
            if (Apply(["track", "circle", $"{from.X}", $"{from.Y}", $"{point.X}", $"{point.Y}", .. grid])) anchor = null;
            return;
        }
        if (laying == Laying.Curved && corner == null) { corner = point; return; }
        var end = Guided(from, point).Path is { } path ? path.PointAt(path.LengthMm) : new(0, 0, 0);
        string[] order = corner is { } c ? ["curve", $"{from.X}", $"{from.Y}", $"{c.X}", $"{c.Y}", $"{point.X}", $"{point.Y}"] :
            ["straight", $"{from.X}", $"{from.Y}", $"{point.X}", $"{point.Y}"];
        if (!Apply(twice ? ["track", "double", .. order, .. heights, .. grid, .. follow] : ["track", .. order, .. heights, .. grid, .. follow])) return;
        (anchor, corner) = (Laid(end), null);
    }

    private void Lay(Laying way) => Lay(way, null);

    // A piece that was begun goes on, except between track beside other track and the other ways, whose start means another place.
    private void Lay(Laying way, BuildPoint? kept)
    {
        if (OnlyShows()) return;
        if (way != laying && (Alone(way) || Alone(laying))) anchor = null;
        if (tool != Tool.Track) Take(Tool.Track);
        (laying, corner, lastCursor, notice) = (way, kept, null, null);
        Refresh();
        PreviewBuild(GetViewport().GetMousePosition());

        static bool Alone(Laying way) => way is Laying.Beside or Laying.Loop or Laying.Circle;
    }

    private string PreviewLoop(BuildPoint point, Vector2 pixel)
    {
        overlay.Mark(railway.OpenEnds.Where(e => railway.Depots.All(d => d.At != e)).Select(On));
        var place = railway.Locate(anchor ?? point);
        (RailPose, double)? start = place is { } p ? On(p) : null;
        if (anchor is not { } from || corner is not { } other && from == point)
        {
            overlay.ShowProposal(camera, railway, start, null, pixel, true, place != null);
            return "Click the open end of a track";
        }
        var second = corner ?? point;
        int width = corner == null ? 0 : railway.LoopWidth(from, second, point);
        var plan = corner == null ? railway.PreviewLoop(from, second) : railway.PreviewLoop(from, second, width);
        Tag(plan);
        overlay.ShowProposal(camera, railway, start, Track(plan), pixel, plan.Valid, true);
        return plan.Error ?? (corner == null ? "Click to choose this end" : $"Loop {width} m wide{Climb(plan)}{InYards(plan)}   /   Move away to make it larger   /   Click to place");
    }

    private string PreviewCircle(BuildPoint point, Vector2 pixel)
    {
        var guide = railway.AimCircle(anchor ?? point, point, snapping);
        var start = guide.At is { } place ? On(place) : (guide.Start, railway.Land.At(guide.Start.X, guide.Start.Y).Height);
        if (anchor is not { } from || from == point)
        {
            overlay.ShowProposal(camera, railway, start, null, pixel, true, guide.At != null);
            return anchor != null ? "Move to the opposite side" : guide.At != null ? "Click to touch this track" : "Click to start";
        }
        var plan = railway.PlanCircle(from, point, snapping);
        Show(plan, start, pixel, guide.At != null);
        return plan.Error ?? $"Circle {2 * plan.Parts[0].Radii!.Value.Most:F0} m across{Climb(plan)}{InYards([.. plan.Parts])}   /   Click to place";
    }

    private string PreviewFree(BuildPoint point, Vector2 pixel)
    {
        if (snapping) point = railway.OnGrid(point);
        // Mirror images of the connections nearby, dotted every 2 m with a ring at both ends. Once a piece has begun, only those that start there.
        static double Off(BuildPoint at, RailPose p) => double.Hypot(p.X - at.X, p.Y - at.Y);
        RailPose[] Ends(Proposal p) => [p.Path!.PointAt(0), p.Path.PointAt(p.Path.LengthMm)];
        var from0 = anchor ?? point;
        var mirrors = railway.MirrorsNear(from0, following).Where(p => p.Path != null && (anchor == null || Ends(p).Any(e => Off(from0, e) <= railway.Rules.Snap))).ToArray();
        var allowed = mirrors.Where(p => p.Valid).ToArray();
        overlay.Mark(allowed.SelectMany(p => new[] { p.Start, p.End }).OfType<TrackPoint>().Distinct().Select(On));
        overlay.Guide(allowed.Select(p =>
        {
            var track = p.Laid;
            long steps = Math.Clamp(track.Path.LengthMm / 2000, 1, 400);
            return Enumerable.Range(0, (int)steps + 1).Select(i => track.Path.LengthMm * i / steps).Select(mm => (track.Path.PointAt(mm), track.HeightMm(mm) / 1000d));
        }));
        if (anchor is { } from && from != point)
        {
            var proposal = railway.Preview(from, point, snapping, following);
            Tag(proposal);
            overlay.ShowProposal(camera, railway, Pose(proposal.Start, from), Track(proposal), pixel, proposal.Valid, proposal.Start != null);
            string joins = proposal.CompletesX ? "   /   Completes the X" : proposal.Mirrored ? "   /   Mirrors the other track" : proposal.End != null ? "   /   Joins track" : "";
            return proposal.Error ?? $"{proposal.Path!.LengthMm / 1000.0:F1} m{Climb(proposal)}{InYards(proposal)}{joins}   /   Click to place";
        }
        // The image whose ring is at the pointer.
        var here = mirrors.Where(p => Ends(p).Min(e => Off(from0, e)) <= railway.Rules.Snap).OrderBy(p => p.Valid ? 0 : 1).ThenBy(p => Ends(p).Min(e => Off(from0, e))).Select(p => (Proposal?)p).FirstOrDefault();
        // A ring stays where it is, also off the grid.
        var place = railway.Join(anchor ?? point, snapping && here == null);
        overlay.ShowProposal(camera, railway, Pose(place, anchor ?? point), null, pixel, true, place != null);
        if (here is { Valid: false, Error: { } reason }) return $"No X can start here   /   {reason}";
        if (here is { } image) return anchor != null ? "Move to the other ring" : image.CompletesX ? "Click here, then at the other ring, to complete the X" : "Click here, then at the other ring, to mirror this track";
        if (anchor == null && allowed.Length > 0) return $"{(place != null ? "Click to join this track" : "Click to start")}   /   Dotted lines mirror the connection here. Start at a ring to repeat it";
        return anchor != null ? "Move to extend" : place != null ? "Click to join this track" : "Click to start";

        (RailPose, double) Pose(TrackPoint? at, BuildPoint open) => at is { } p ? On(p) : (new(open.X, open.Y, 0), railway.Land.At(open.X, open.Y).Height + open.Up);
    }

    // Marks the tracks in freight yards where trains could stop once this is built, or says why they could not.
    private string InYards(params ReadOnlySpan<Proposal> plan)
    {
        var (served, hint, map) = railway.PreviewYards(plan);
        overlay.Floors(map, served);
        return hint != null ? $"   /   {hint}" : served.IsEmpty ? "" : "   /   Trains can stop here";
    }

    // What the slope and the earthworks of new track mean. Both directions count, because trains come back.
    private string Climb(Proposal p) => Climb(p.EndHeightMm - p.StartHeightMm, p.Slope, railway.FullTrainUm(p), p.CutMm, p.FillMm, p.EarthworksMm);
    private string Climb(Plan p) => Climb(p.ClimbMm, p.Slope, railway.FullTrainUm(p), p.CutMm, p.FillMm, p.EarthworksMm);
    private string Climb(long climb, double slope, long speed, long cut, long fill, long earthworks) =>
        (climb == 0 && slope < BuildOverlay.Level ? "" : $"   /   {(climb >= 0 ? "Climbs" : "Falls")} {Math.Abs(climb) / 1000.0:F1} m, up to {slope:F1}%") +
        (slope == 0 ? "" : $"   /   Full train up {speed * GameTime.TicksPerSecond * 36 / 10_000_000.0:F0} km/h") +
        (cut > 500 ? $"   /   Cuts {cut / 1000.0:F1} m deep" : "") + (fill > railway.Rules.MaxDigging * 1000L ? $"   /   Bridge {fill / 1000.0:F1} m high" : fill > 500 ? $"   /   Bank {fill / 1000.0:F1} m high" : "") +
        (earthworks == 0 ? "" : $"   /   Earthworks count as {earthworks / 1000.0:F0} m of track");

    private string PreviewSignal(BuildPoint point, Vector2 pixel)
    {
        int near = railway.SignalNear(point);
        if (near >= 0)
        {
            overlay.ShowProposal(camera, railway, On(railway.Signals[near].At), null, pixel, true, true);
            return (railway.Signals[near].Way, railway.Signals[near].Kind) switch
            {
                (SignalWay.Forward, SignalKind.Path) => "Path signal   /   Click to turn it round",
                (_, SignalKind.Path) => "Path signal   /   Click to make it one-way",
                (SignalWay.Forward, SignalKind.OneWayPath) => "One-way path signal   /   Click to turn it round",
                (_, SignalKind.OneWayPath) => "One-way path signal   /   Click to remove it",
                (SignalWay.Both, _) => "Two-way signal   /   Click to make it one-way",
                (SignalWay.Forward, _) => "One-way signal   /   Click to turn it round",
                _ => "One-way signal   /   Click to remove it"
            };
        }
        var (at, error) = railway.PreviewSignal(point);
        overlay.ShowProposal(camera, railway, at is { } p ? On(p) : null, null, pixel, error == null, false);
        return at == null ? "Point at track" : error ?? (paths ? "Click to place a path signal" : "Click to place a signal");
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

    private string PreviewYard(BuildPoint point, Vector2 pixel)
    {
        if (railway.YardAt(point) is { } near)
        {
            overlay.Outline(near);
            overlay.ShowProposal(camera, railway, null, null, pixel, true, false);
            return $"Freight yard {near.Id}   /   Click to remove it";
        }
        var plan = railway.PreviewYard(point);
        bool allowed = plan.Error == null;
        if (Full && plan.Price > 0) overlay.Tag(($"{plan.Price}", railway.Energy >= plan.Price));
        overlay.Outline(plan.Yard, allowed);
        overlay.Floors(railway.Map, allowed ? plan.Served : []);
        overlay.ShowProposal(camera, railway, null, null, pixel, allowed, false);
        if (plan.Yard == null) return "Point beside track. The goods lie on the side of the pointer. On the ground of a place trains load there. Elsewhere it is a storage";
        string tracks = plan.Served.Length switch
        {
            0 => plan.Unserved.IsEmpty ? "No track runs through it yet" : $"Trains cannot stop yet. {plan.Unserved[0].Problem}", 1 => "Trains stop on 1 track", var n => $"Trains stop on {n} tracks"
        };
        return plan.Error ?? $"{(plan.Place != null ? $"Serves the {plan.Place.Kind.Title().ToLowerInvariant()}" : !Full ? "Stores goods" : railway.InRange(plan.Yard) ? "Storage that the city takes goods from" : "Storage, too far away for the city")}   /   {tracks}   /   Click to place";
    }

    // A click removes a part of track and a drag a stretch.
    private bool Dragging(Vector2 pixel) => cut is { } start && start.Pixel.DistanceTo(pixel) >= DragFrom;

    private string PreviewRemoval(BuildPoint point, Vector2 pixel)
    {
        bool drag = Dragging(pixel);
        var gone = drag ? railway.PreviewRemoval(cut!.Value.From, point) : railway.PreviewRemoval(point);
        var parts = gone.Parts.Select(p => (Track: railway.Tracks[p.Track], p.FromMm, p.ToMm))
            .SelectMany(p => Scenery.Of(p.Track.Part(p.FromMm, p.ToMm))).ToImmutableArray();
        var place = drag ? railway.Locate(cut!.Value.From) : gone.Parts.IsEmpty ? null : new TrackPoint(gone.Parts[0].Track, gone.Parts[0].FromMm);
        overlay.ShowTracks(camera, railway, place is { } at ? On(at) : null, parts, pixel, gone.Error == null, false);
        if (parts.IsEmpty && !drag) return "Point at track";
        string signals = gone.Signals.Length switch { 0 => "", 1 => " and 1 signal", var n => $" and {n} signals" };
        return gone.Error ?? $"{(drag ? "Release" : "Click")} to remove {gone.LengthMm / 1000.0:F1} m of track{signals}{(drag ? "" : ", or drag along it to choose a stretch")}";
    }

    private void ReleaseCut(Vector2 pixel)
    {
        var from = cut!.Value.From;
        var to = GroundPoint(pixel);
        bool drag = Dragging(pixel);
        cut = null;
        if (drag) Apply("track", "remove", $"{from.X}", $"{from.Y}", $"{to.X}", $"{to.Y}");
        else Apply("track", "remove", $"{from.X}", $"{from.Y}");
        lastCursor = null;
        PreviewBuild(pixel);
    }

    private LandBrush Held => tool switch { Tool.Higher => LandBrush.Higher, Tool.Lower => LandBrush.Lower, _ => LandBrush.Smooth };

    private string PreviewBrush(BuildPoint point, Vector2 pixel)
    {
        var plan = railway.PreviewBrush(Held, point, brush);
        overlay.Brush(railway, point, brush, plan.Valid);
        if (Full && plan.WorthMm != 0) overlay.Tag(($"{(plan.WorthMm > 0 ? "+" : "\u2212")}{Railway.TrackUseOf(Math.Abs(plan.WorthMm)):0.000} a day", true));
        overlay.ShowProposal(camera, railway, null, null, pixel, plan.Valid, false);
        double height = railway.Land.At(point.X, point.Y).Height, shift = height - railway.Natural.At(point.X, point.Y).Height;
        string here = $"{height:F1} m high{(Math.Abs(shift) < 0.05 ? "" : $", {Math.Abs(shift):F1} m {(shift > 0 ? "above" : "below")} the natural land")}   /   ";
        return here + (plan.Error ?? $"Hold the left button to {Held switch { LandBrush.Higher => "raise", LandBrush.Lower => "lower", _ => "smooth" }} the land");
    }

    // One step of the brush. The stroke goes on over land that cannot move.
    private void StepBrush(BuildPoint point)
    {
        if (Apply("land", $"{Held}".ToLowerInvariant(), $"{point.X}", $"{point.Y}", $"{brush}")) notice = null;
        lastCursor = null;
    }

    // Goes on while the button is down. The pointer may rest or move. Above a panel the brush waits.
    private void Paint(double delta)
    {
        if (stroke is not { } since) return;
        if (!Input.IsMouseButtonPressed(MouseButton.Left)) { stroke = null; return; }
        stroke = since + delta;
        if (stroke < StrokeStep || GetViewport().GuiGetHoveredControl() != null) return;
        stroke = 0;
        StepBrush(GroundPoint(GetViewport().GetMousePosition()));
    }

    private void ClickYard(BuildPoint point)
    {
        if (railway.YardAt(point) is { } near) Apply("yard", "remove", $"{near.Id}");
        else Apply("yard", "add", $"{point.X}", $"{point.Y}");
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
        // A path signal needs a side. The first click takes the direction in which the track was built.
        if (near < 0 && paths && railway.PreviewSignal(point).At is { } at)
        {
            var pose = railway.PoseAt(at);
            Apply("signal", "add", $"{point.X}", $"{point.Y}", "--path", "--towards",
                $"{(int)Math.Round(pose.X + 100 * Math.Cos(pose.Angle))}", $"{(int)Math.Round(pose.Y + 100 * Math.Sin(pose.Angle))}");
            return;
        }
        string action = near < 0 ? "add" : railway.Signals[near] is { Way: SignalWay.Backward, Kind: not SignalKind.Path } ? "remove" : "turn";
        Apply("signal", action, $"{point.X}", $"{point.Y}");
    }

    // Takes a tool, or puts it down if the player already holds it.
    private void Hold(Tool wanted) => Take(tool == wanted ? null : wanted);

    private void Take(Tool? wanted)
    {
        if (wanted == Tool.Yards && !Full || wanted != null && OnlyShows()) return;
        if (tool == null && wanted != null) inspector.Choose(null, null);
        (tool, anchor, corner, cut, lastCursor, notice, captionDue, raised) = (wanted, null, null, null, null, null, 0, 0);
        if (grip?.Button == MouseButton.Left) grip = null;
        stroke = null;
        if (wanted == null) { overlay.Hide(); Refresh(); return; }
        if (!openedConstruction)
        {
            openedConstruction = true;
            if (zoom < 230)
            {
                var middle = Middle;
                zoom = 230;
                Face(middle.X, middle.Y);
                PositionCamera();
            }
        }
        showRails = true;
        Refresh();
        PreviewBuild(GetViewport().GetMousePosition());
    }

    private void ToggleGrid()
    {
        gridded = !gridded;
        Tell($"Grid: {(gridded ? "on" : "off")}");
        lastCursor = null;
        Refresh();
    }

    // A piece that was begun goes on.
    private void ToggleSnapping()
    {
        snapping = !snapping;
        Tell($"Snapping: {(snapping ? "on" : "off")}");
        lastCursor = null;
        Refresh();
    }

    private void ToggleFollowing()
    {
        following = !following;
        Tell($"Follow land: {(following ? "on" : "off")}");
        lastCursor = null;
        Refresh();
    }

    private void Undo()
    {
        if (OnlyShows()) return;
        (anchor, corner, cut, lastCursor, notice) = (null, null, null, null, null);
        Apply("track", "undo");
    }

    // Higher than any ravine is deep.
    private const int HighestEnd = 100;

    private bool BuildInput(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.Z) { Undo(); return true; }
            if (key.Keycode == Key.F3) { ToggleGrid(); return true; }
            if (key.Keycode == Key.F4 && !key.AltPressed) { ToggleSnapping(); return true; }
            if (key.Keycode == Key.F8) { ToggleFollowing(); return true; }
            if (key.Keycode == Key.C && Full) { ShowCity(); return true; }
            if (key.Keycode == Key.Escape && building) { PutDown(); return true; }
            Tool? chosen = key.Keycode switch { Key.B => Tool.Track, Key.S => Tool.Signals, Key.D => Tool.Depots, Key.T => Tool.Yards, Key.X => Tool.Remove, Key.G => Tool.Higher, Key.H => Tool.Lower, Key.J => Tool.Smooth, _ => null };
            if (GameBar.Shapes(tool) && key.Keycode is (Key.Pageup or Key.Pagedown))
            {
                int next = Railway.BrushSizes.IndexOf(brush) + (key.Keycode == Key.Pageup ? 1 : -1);
                (brush, lastCursor) = (Railway.BrushSizes[Math.Clamp(next, 0, Railway.BrushSizes.Length - 1)], null);
                return true;
            }
            if (chosen is not { } wanted) return false;
            Hold(wanted);
            return true;
        }
        if (cut != null && input is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } up)
        {
            ReleaseCut(up.Position);
            return true;
        }
        if (stroke != null && input is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left })
        {
            stroke = null;
            return true;
        }
        if (!building || input is not InputEventMouseButton { Pressed: true } button) return false;
        // Some systems turn the wheel sideways while Shift is down.
        if (Raises && button.ShiftPressed && button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight)
        {
            int step = button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelLeft ? 1 : -1;
            (raised, notice, lastCursor) = (Math.Clamp(raised + step, -railway.Rules.MaxDigging, HighestEnd), null, null);
            PreviewBuild(button.Position);
            return true;
        }
        notice = null;
        if (button.ButtonIndex == MouseButton.Left)
        {
            var point = GroundPoint(button.Position);
            if (tool == Tool.Signals) ClickSignal(point);
            else if (tool == Tool.Depots) ClickDepot(point);
            else if (tool == Tool.Yards) ClickYard(point);
            else if (tool == Tool.Remove) cut = (point, button.Position);
            else if (GameBar.Shapes(tool))
            {
                stroke = 0;
                StepBrush(point);
            }
            else ClickTrack(point);
        }
        else return false;
        lastCursor = null;
        PreviewBuild(button.Position);
        return true;
    }

    // First the corner of a curve, then the piece that was begun, then the tool.
    private void PutDown()
    {
        if (corner != null)
        {
            (corner, lastCursor, notice) = (null, null, null);
            PreviewBuild(GetViewport().GetMousePosition());
            return;
        }
        if (anchor == null && cut == null) { Take(null); return; }
        (anchor, cut, lastCursor, notice) = (null, null, null, null);
        PreviewBuild(GetViewport().GetMousePosition());
    }

    // What places put on the land. It changes only when one of them grows or disappears.
    private (Relief? Land, Place[] Places, Surroundings Result) around = (null, [], Surroundings.None);
    // Main roads never change. The city is planned once for each game, because that takes long, and a loading screen does it beforehand.
    private (Session? Game, ImmutableArray<RoadPiece> Pieces, TownPlan? Plan) roads = (null, [], null), prepared;
    private static (Session, ImmutableArray<RoadPiece>, TownPlan?) Planned(Session of)
    {
        var pieces = OldRoads.Pieces(of.Roads, of.CityFields?.Roads);
        var plan = of.Railway.Industry.CityPlace is { } city && of.CityFields is { Homes.IsEmpty: false } fields ? new TownPlan(of.Seed, of.Railway.Natural, fields, city.Id, pieces) : null;
        plan?.At(PeopleOf(of.Railway));
        return (of, pieces, plan);
    }
    private static long PeopleOf(Railway railway) => (railway.Industry.City?.People ?? 0) / 1000;
    // The plan that the shown city comes from, and its next look with the number of people that it is for.
    private TownPlan? townOf;
    private Task<Town>? growing;
    private long grownFor;
    private readonly System.Collections.Generic.Dictionary<Place, Plot[]> plots = [];
    private Surroundings Around
    {
        get
        {
            Place[] now = [.. railway.Industry.Actors.Select(a => new Place(a.Kind.ToString(), a.Id, a.X, a.Y, railway.Industry.SizeOf(a), railway.Industry.GroundOf(a)))];
            if (!ReferenceEquals(roads.Game, game)) (roads, prepared, around.Land) = (ReferenceEquals(prepared.Game, game) ? prepared : Planned(game), default, null);
            // A worker plans the next look of the city while people still see the last one.
            var town = ReferenceEquals(townOf, roads.Plan) ? around.Result.Town : null;
            if (roads.Plan is { } plan && PeopleOf(railway) is var people)
            {
                if (town == null) growing = null;
                if (growing is { IsCompleted: true }) (town, growing) = (growing.GetAwaiter().GetResult(), null);
                else if (town == null) (town, grownFor) = (plan.At(people), people);
                if (growing == null && grownFor != people) (growing, grownFor) = (Task.Run(() => plan.At(people)), people);
            }
            townOf = roads.Plan;
            if (!ReferenceEquals(around.Land, Land) || !around.Places.SequenceEqual(now) || !ReferenceEquals(around.Result.Town, town ?? Town.None))
            {
                if (around.Land?.Natural != Land.Natural || plots.Count > 1000) plots.Clear();
                around = (Land, now, Surroundings.Of(game.Seed, Land, now, Industry.Footprint, roads.Pieces, plots, town));
            }
            return around.Result;
        }
    }

    // Where the land is under a point on the screen, with the cuttings and banks around track.
    private Vector2 OnLand(Vector2 pixel)
    {
        var plain = Ground(pixel);
        int high = Land.Highest;
        if (high == 0 && Land.Lowest == 0) return new(plain.X, plain.Z);
        // How far the line of sight goes sideways for every metre that it goes up. It begins at the camera if land is higher than that.
        var sight = Sight(pixel);
        var lean = new Vector2(sight.X, sight.Z) / sight.Y;
        float from = perspective ? Mathf.Min(high, camera.Position.Y) : high;
        var start = new Vector2(plain.X, plain.Z) + lean * from;
        // Craters lie below the plain. There the line goes on behind it.
        var line = new Rect2(plain.X, plain.Z, 0, 0).Expand(start).Expand(new Vector2(plain.X, plain.Z) + lean * Land.Lowest).Grow((float)Earthworks.Notice);
        var near = Scenery.Of(railway).Where(t => t.Path.Within(line.GetCenter().X, line.GetCenter().Y, line.Size.Length() / 2));
        var (x, y) = new Earthworks(Land, [.. near], workshop?.Gullies, Around.Near(new((int)line.Position.X, (int)line.Position.Y, (int)line.End.X, (int)line.End.Y))).Hit(start.X, start.Y, from, -lean.X, -lean.Y);
        return new((float)x, (float)y);
    }

    private float LandHeight(double x, double y) => (float)new Earthworks(Land, [.. Scenery.Of(railway).Where(t => t.Path.Within(x, y, Earthworks.Notice))], workshop?.Gullies, Around.Near(new((int)x, (int)y, (int)x + 1, (int)y + 1))).At(x, y).Height;

    // The way of the line of sight. It always leads down, also for a pointer above the window.
    private Vector3 Sight(Vector2 pixel)
    {
        var ray = camera.ProjectRayNormal(pixel);
        return ray with { Y = Mathf.Min(ray.Y, -0.02f) };
    }

    // Where the line of sight comes to a height, which is that of the plain if none is given. Seen stops it where the haze is closed.
    private Vector3 Ground(Vector2 pixel, float height = 0, bool seen = false)
    {
        Vector3 origin = camera.ProjectRayOrigin(pixel), ray = Sight(pixel);
        float far = (origin.Y - height) / -ray.Y;
        // Nothing is seen behind the camera.
        if (perspective) far = Mathf.Clamp(far, 0, seen ? reach * 1.2f : float.MaxValue);
        return origin + ray * far;
    }

    // These work the same while building.
    private bool PlaybackInput(InputEventKey key)
    {
        if (key.CtrlPressed && key.Keycode is (Key.S or Key.O)) AskForFile(key.Keycode == Key.S);
        else if (key.Keycode == Key.Space) paused = !paused;
        else if (key.Keycode == Key.V) TogglePlan();
        else if (key.Keycode is >= Key.Key1 and <= Key.Key4)
        {
            speed = TopBar.Speeds[key.Keycode - Key.Key1];
            paused = false;
        }
        else if (options.FirstOrDefault(o => o.Key != Key.None && o.Key == key.Keycode) is { } option) Step(option);
        else return false;
        Refresh();
        return true;
    }

    // What R, L, P, some of F1 to F12 and the panel of options change.
    private Option[] Options()
    {
        static string Is(bool on) => on ? "on" : "off";
        return
        [
            new("Railway", Key.R, "Hide the railway to see the land", () => showRails ? "shown" : "hidden", () => { Take(null); showRails = !showRails; }),
            new("Contour lines", Key.None, "Lines of equal height, thin every 2 m and bold every 10 m. Dashed ones lie below the plain", () => Ink.Contours, Ink.NextContours),
            new("Contour look", Key.L, "Versions of the lines to compare. Shows the lines if they are hidden", () => Ink.ContourLook, Ink.NextContourLook),
            new("Look", Key.F1, "Textures and smooth light, or a comic book with ink outlines, brush marks, paper grain and drawn highlights", () => textured ? "textures" : "comic book", () => { textured = !textured; Tint(); }),
            new("Ambient occlusion", Key.F2, "Dark corners. Turn it off first if the game runs slowly", () => Is(Ink.Corners), Ink.ToggleCorners),
            new("Wind", Key.F5, "Plants sway and lakes have waves", () => Is(Ink.Windy), () => Ink.ToggleWind()),
            new("Soft light", Key.F6, "Haze, shadows of clouds and the glow around lamps", () => Is(Lens.Soft), () => Lens.ToggleLight(picture, posts)),
            new("Anti-aliasing", Key.F7, "Smooth edges", () => Lens.Edges, () => Lens.NextSmoothing(GetViewport())),
            new("Map of the land", Key.F9, "Paints the ground by one map, for example where the land can be built on", () => scenery.Ground.MapName, () => scenery.Ground.NextMap()),
            new("Regions", Key.F12, "Lines between the regions of the land. Each place has a region of its own", () => Is(Ink.Regions), Ink.ToggleRegions),
            new("Perspective", Key.P, "A trial. Far things look smaller. The scale is then right only across the middle of the picture", () => Is(perspective || perspectiveLater),
                () => { if (Plan) perspectiveLater = !perspectiveLater; else TogglePerspective(); })
        ];
    }

    private void Step(Option option)
    {
        option.Step();
        Tell($"{option.Name}: {option.State()}");
        Refresh();
    }

    // The network must stay readable, so only the workshop, which has none, shows more.
    private float Widest => workshop?.Kind.Widest ?? SceneryTiles.Widest;

    // As much as possible, seen from above the start.
    private void ShowAll()
    {
        (yaw, lean) = (0, 0);
        var size = GetViewport().GetVisibleRect().Size;
        zoom = opening == Crossing ? 1.15f * Mathf.Max(2 * PineCrossing.HalfWidth * size.Y / size.X, 2 * PineCrossing.HalfHeight) : Widest;
        Face(opening.X, opening.Y);
        PositionCamera();
    }

    private void ShowStart()
    {
        (yaw, lean, zoom) = (-0.57f, 0, opening.Size);
        Face(opening.X, opening.Y);
        PositionCamera();
    }

    // The land in the middle of the picture.
    private Vector2 Middle => OnLand(GetViewport().GetVisibleRect().GetCenter());

    // A button that went down over the land belongs to the camera until it goes up, also above panels.
    public override void _Input(InputEvent input)
    {
        if (grip is not { } held) return;
        if (input is InputEventMouseMotion motion)
        {
            // The button went up where the game could not see it.
            if (!motion.ButtonMask.HasFlag(held.Button switch { MouseButton.Left => MouseButtonMask.Left, MouseButton.Right => MouseButtonMask.Right, _ => MouseButtonMask.Middle })) { grip = null; return; }
            if (!held.Dragged && held.From.DistanceTo(motion.Position) < DragFrom) return;
            if (!held.Dragged && perspective && OnLand(held.From) is var land) grabbed = LandHeight(land.X, land.Y);
            grip = held with { Last = motion.Position, Dragged = true };
            // The land must stay still while the left button works on it.
            if (held.Button != MouseButton.Right || (cut == null && stroke == null)) DragCamera(held.Button, held.Last, motion.Position);
        }
        else if (input is InputEventMouseButton { Pressed: false } up && up.ButtonIndex == held.Button)
        {
            grip = null;
            if (held.Button == MouseButton.Right)
            {
                if (building && (cutting ? cut != null : !held.Dragged)) { notice = null; PutDown(); }
            }
            else if (held.Button == MouseButton.Left && !held.Dragged && showRails)
            {
                var (train, depot) = models.Pick(camera, up.Position);
                OpenAt(train, depot, up.Position);
                Refresh();
            }
        }
        else return;
        GetViewport().SetInputAsHandled();
    }

    private void DragCamera(MouseButton button, Vector2 from, Vector2 to)
    {
        captionDue = 0;
        if (button == MouseButton.Middle)
        {
            // The width of the window is half a turn.
            var way = (to - from) * (Mathf.Pi / GetViewport().GetVisibleRect().Size.X);
            var at = pivot ?? Middle;
            Turn(-way.X, way.Y, at);
            pivot = at;
            return;
        }
        pivot = null;
        focus += Ground(from, grabbed) - Ground(to, grabbed);
        PositionCamera();
    }

    // Turns and raises the camera around a place, which stays in the middle of the picture.
    private void Turn(float turn, float raise, Vector2 at)
    {
        // The plan view does not turn.
        if (planned) return;
        yaw += turn;
        lean = Mathf.Clamp(lean + raise, -MostLean, MostLean);
        Centre(at.X, at.Y);
        PositionCamera();
    }

    // The angle changes with the zoom, so the land below the pointer is held and not the plain below that.
    private void ZoomAt(Vector2 pixel, float next)
    {
        if (next == zoom) return;
        var at = OnLand(pixel);
        float height = LandHeight(at.X, at.Y);
        var before = Ground(pixel, height);
        // With perspective the camera comes closer to the land in the middle, step by step.
        if (perspective && Middle is var middle) level = Mathf.Lerp(level, Mathf.Max(0, LandHeight(middle.X, middle.Y)), 0.3f);
        zoom = next;
        PositionCamera();
        focus += before - Ground(pixel, height);
        pivot = null;
        PositionCamera();
    }

    public override void _UnhandledInput(InputEvent input)
    {
        // While the player chooses a card, no key reaches the game.
        if (picker.Visible)
        {
            if (input is InputEventKey { Pressed: true, Keycode: Key.Escape }) picker.Hide();
            return;
        }
        if (input is InputEventKey { Pressed: true, Keycode: Key.Escape } && hand.Cancel()) return;
        if (input is InputEventKey { Pressed: true, Echo: false } press && (WorkshopInput(press) || PlaybackInput(press))) return;
        if (BuildInput(input)) return;
        if (input is InputEventKey { Pressed: true, Keycode: Key.Escape }) { if (!inspector.StopPicking() && !PopupWindow.Dismiss(GetTree())) inspector.Choose(null, null); return; }
        if (input is InputEventMouseButton { Pressed: true } button)
        {
            if (button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
                ZoomAt(button.Position, Mathf.Clamp(zoom * (button.ButtonIndex == MouseButton.WheelUp ? 0.88f : 1 / 0.88f), Closest, Widest));
            else if (button.ButtonIndex is MouseButton.Left or MouseButton.Right or MouseButton.Middle)
            {
                if (button.ButtonIndex == MouseButton.Left) PopupWindow.Dismiss(GetTree(), true);
                (grip, cutting, pivot) = ((button.ButtonIndex, button.Position, button.Position, false), cut != null, null);
            }
        }
        else if (input is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.M) ShowAll();
            if (key.Keycode == Key.Home) ShowStart();
            captionDue = 0;
            PositionCamera();
        }
    }

    public override void _Process(double delta)
    {
        Sky.Drift((float)delta);
        double elapsed = clock.Elapsed.TotalSeconds;
        clock.Restart();
        Swing(delta);
        Elapse(elapsed);
        ShowScenery();
        Ink.Contour(building || workshop != null);
        Ink.Grid(gridded && tool == Tool.Track ? railway.Rules.Step : 0);
        Paint(delta);
        if (building) PreviewBuild(GetViewport().GetMousePosition());
        int turn = (Input.IsKeyPressed(Key.E) ? 1 : 0) - (Input.IsKeyPressed(Key.Q) ? 1 : 0) + bar.Turning;
        if (turn == 0) return;
        Turn(turn * (float)delta, 0, Middle);
    }
}
