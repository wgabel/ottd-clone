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
    private readonly Sunlight sunlight = new();
    private readonly Godot.Environment picture = new()
    {
        BackgroundMode = Godot.Environment.BGMode.ClearColor,
        AmbientLightSource = Godot.Environment.AmbientSource.Disabled, ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled
    };
    private readonly WorldCamera worldCamera;
    private readonly Pointing pointing;
    private readonly PlanSwitch planSwitch;
    private readonly CameraSteering steering;
    private Camera3D camera => worldCamera.Node;
    private readonly Label caption = new();
    private Session game = Session.PineCrossing(Seed);
    // Land with textures and smooth light. Otherwise everything is a comic book with ink, brush marks and paper.
    private bool textured = true;
    private Railway railway => game.Railway;
    private readonly ShownLand shown;
    private readonly ShownRoads roads;
    private readonly CityLook cityLook;
    private readonly ShownPlaces standing;
    private Relief Land => shown.Land;
    // Made behind the loading screen, like everything below that has no value yet.
    private SceneryTiles scenery = null!;
    private (RailMap? Map, bool Shown, ImmutableArray<BuiltTrack> Paths) rails = (null, true, []);
    private readonly BuildOverlay overlay = new() { Visible = false };
    // Without a tool a click opens things.
    private readonly ToolHand tools;
    private Tool? tool => tools.Held?.Kind;
    private bool building => tools.Held != null;
    private bool openedConstruction;
    private readonly BegunTrack piece = new();
    private readonly SignalTool signals;
    private readonly BrushWidth brush = new();
    // Whether the grid shows while the player lays track.
    private bool gridded = true;
    private bool showRails = true;
    // Where the player points in the graph of a route.
    private readonly RouteMark mark = new();
    private readonly PlanView plan = new() { Visible = false };
    // Where Home leads, as a place and the height of the view.
    private static readonly (int X, int Y, float Size) Crossing = (0, 0, 65);
    private (int X, int Y, float Size) opening = Crossing;
    private const uint Seed = 12345;
    private readonly Playback playback = new();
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
    // Whether the player was removing a stretch of track with the left button when the right button went down.
    private bool cutting;
    private FileDialog files = null!;
    private static readonly string[] gameFiles = ["*.rail.json;Railway saves", "*.json;JSON files"];
    private readonly Notices notices = new();

    public Main()
    {
        roads = new(() => game);
        cityLook = new(() => game, roads);
        standing = new(() => game, () => Land, roads, cityLook);
        shown = new(() => railway.Land, () => Scenery.Of(railway), standing.Now, () => workshop?.Gullies);
        worldCamera = new(shown, () => (scenery.Top, scenery.Low), () => Widest);
        pointing = new(worldCamera, shown, () => Scenery.Of(railway), () => railway.Rules.Snap);
        planSwitch = new(worldCamera, pointing);
        steering = new(worldCamera, pointing, shown, planSwitch);
        WatchCamera();
        signals = new(() => railway, overlay, camera, Apply);
        tools = new(Tools(), pointing, overlay);
        Ink.Register();
        options = Options();
        optionPanel = new(options, Step);
        upper = new(optionPanel);
    }

    private ITool[] Tools()
    {
        BrushTool Brush(Tool kind, LandBrush shape) => new(kind, shape, brush, () => railway, overlay, camera, pointing, notices, Apply);
        return
        [
            new TrackTool(piece, new(piece, () => railway, overlay, camera), new(piece, () => railway, Apply), () => railway),
            signals,
            new YardTool(() => railway, overlay, camera, Apply),
            new DepotTool(() => railway, overlay, camera, Apply),
            new RemovalTool(() => railway, overlay, camera, Apply),
            Brush(Tool.Higher, LandBrush.Higher), Brush(Tool.Lower, LandBrush.Lower), Brush(Tool.Smooth, LandBrush.Smooth)
        ];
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
        worldCamera.Position();
        AddChild(sunlight.Lamp);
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
        minimap.Chosen += place => worldCamera.Show(place.X, place.Y);
        upper.NewRequested += () => NewGame((uint)Random.Shared.Next(1, 1_000_000));
        upper.Asked += Tell;
        upper.TestGoodsWanted += () => Apply("debug", "goods");
        bar.ToolChosen += Hold;
        bar.LayingChosen += Lay;
        bar.DoubleToggled += () => { piece.Twice = !piece.Twice; Lay(piece.Way, piece.Corner); };
        bar.GridToggled += ToggleGrid;
        bar.SnapToggled += ToggleSnapping;
        bar.FollowToggled += ToggleFollowing;
        bar.PathsChosen += chosen => { signals.Paths = chosen; tools.Renew(); Refresh(); };
        bar.UndoRequested += Undo;
        bar.BrushChosen += size => { brush.Metres = size; tools.Renew(); };
        bar.MapRequested += ShowAll;
        bar.HomeRequested += ShowStart;
        bar.TrainChosen += id =>
        {
            Take(null);
            inspector.Choose(id, null);
            var at = railway.PoseInTrain(id, 0) ?? (trains.FirstOrDefault(t => t.Id == id)?.Depot is { } depot ? railway.PoseAt(railway.Depots.First(d => d.Id == depot).At) : null);
            if (at is { } pose) worldCamera.Show(pose.X, pose.Y);
        };
        bar.RouteChosen += id => { Take(null); inspector.Choose(new Inspector.Chosen(Route: id)); };
        bar.RouteWanted += () => { Take(null); if (railway.Yards.Length < 2) Tell("A route needs at least two freight yards"); else inspector.Draft(); };
        bar.TrainMoved += (id, route) => { if (trains.FirstOrDefault(t => t.Id == id) is { } train && train.RouteId != route) Apply("train", "route", $"{id}", route?.ToString() ?? "none"); };
        inspector.PlaceWanted += at => { var pose = railway.PoseAt(at); worldCamera.Show(pose.X, pose.Y); };
        upper.PlanToggled += TogglePlan;
        inspector.Order = Apply;
        inspector.Models = models;
        inspector.Created += () => inspector.Choose(trains[^1].Id, null);
        upper.PauseToggled += playback.Toggle;
        upper.SpeedChosen += playback.Play;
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
        sunlight.Lamp.LookAtFromPosition(Vector3.Zero, -Ink.Sun);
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
        worldCamera.Refit();
    }

    // Tells the scenery what should be visible.
    private void AimScenery(bool wait)
    {
        if (!ReferenceEquals(rails.Map, railway.Map) || rails.Shown != showRails)
            rails = (railway.Map, showRails, showRails ? [.. Scenery.Of(railway)] : []);
        var corners = pointing.Corners();
        // With perspective everything in the picture stands between the camera and the farthest land. Haze hides the rest.
        if (worldCamera.Perspective) corners = [new(camera.Position.X, camera.Position.Z), .. pointing.Corners(0, true), .. pointing.Corners(Land.Lowest, true)];
        var view = new Rect2(corners[0], Vector2.Zero);
        foreach (var corner in corners) view = view.Expand(corner);
        // Trees just outside the picture still cast shadows into it.
        // Tall things below it reach up into it, the more the lower the camera is.
        var toward = worldCamera.Toward;
        view = view.Grow(Mathf.Max(64, 40 * toward.Length()));
        // Mountains below the picture reach up into it and those on the side of the sun cast long shadows. Wide views of the
        // workshop hold so much land that asking for all summits would take too long.
        var sunny = new Vector2(Ink.Sun.X, Ink.Sun.Z) / Ink.Sun.Y;
        if (skyline?.Land != Land) skyline = new(Land);
        Rect2 Reaching(Vector2 lean) => worldCamera.Zoom > SceneryTiles.Widest ? view.Merge(new(view.Position + lean * Land.Highest, view.Size)) : skyline.Around(view, lean);
        // Craters above the picture reach down into it.
        var seen = worldCamera.Perspective ? view : Reaching(toward).Merge(Towers(toward)).Merge(new(view.Position + toward * Land.Lowest, view.Size));
        view = seen.Merge(Reaching(sunny)).Merge(Towers(sunny));
        // Towers of the city do the same.
        Rect2 Towers(Vector2 lean)
        {
            var all = view;
            if (worldCamera.Zoom <= SceneryTiles.Widest)
                foreach (var field in standing.Now().Town.Fields)
                    if (field.Highest > 40 && view.Merge(new(view.Position + lean * field.Highest, view.Size)).Intersection(new Rect2((float)field.X, (float)field.Y, 0, 0).Grow((float)TownField.Reach)) is var part && part.HasArea()) all = all.Merge(part);
            return all;
        }
        scenery.Aim(game.Seed, railway.Rules.PineForest, Land, railway.Rules.Land, rails.Paths, standing.Now(), view, seen, wait, shown.Gullies);
    }

    private void Elapse(double seconds)
    {
        // The panel still answers to the player while the game is paused. Time also stands still while they choose a card.
        if (playback.Paused || picker.Visible) { Refresh(); return; }
        Advance(playback.TicksAfter(seconds));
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
        models.Display(railway, trains, playback.Fraction, inspector.Train, inspector.Depot);
        posts.Visible = models.Visible = showRails && !planSwitch.Shown;
        places.Visible = !planSwitch.Shown;
        plan.Visible = planSwitch.Shown;
        picture.GlowEnabled = Lens.Soft && !planSwitch.Shown;
        places.Display(railway, inspector.Actor, inspector.Yard);
        FieldLines.Display(railway.Industry.City, game.CityFields);
        places.Smoke(standing.Now().Town, Land, rails.Paths);
        if (planSwitch.Shown) plan.Display(camera, railway, trains, playback.Fraction, showRails, models, inspector);
        TellGrowth();
        inspector.Display(railway, game.CityFields, trains, playback.Paused);
        mark.Display(camera, railway, inspector.Pointed);
        pausePanel.Visible = playback.Paused && workshop == null;
        var size = GetViewport().GetVisibleRect().Size;
        minimap.Display(railway, trains, pointing.Corners(0, true));
        minimap.Avoid(bar);
        ShowCards();
        scale.Display(worldCamera.Zoom / size.Y);
        bar.Display(tool, piece.Way, piece.Twice, gridded, piece.Snapping, piece.Following, signals.Paths, brush.Metres, Full, railway.Tracks.Length > 0, railway, trains, planSwitch.Chosen);
        upper.Display(railway, game.Tick, playback.Paused, playback.Speed, planSwitch.Chosen);
        optionPanel.Display();
        if (!building) ShowStatus();
    }

    private string Hint()
    {
        if (!showRails) return "The railway is hidden. The options of the picture show it again";
        if (inspector.PicksYards) return PickYard;
        if (inspector.PicksDepot) return PickDepot;
        if (planSwitch.Chosen) return "The plan view only shows the railway. Click a place, a depot or a train to open it";
        if (!Full) return railway.Depots.IsEmpty ? "Lay track and place a depot with the tools below" : "Click a depot or a train to open it";
        if (railway.Crawling) return "No energy is left, so trains crawl. Bring coal to a storage";
        return railway.Yards.Length < 2 ? "Lay track from the village to the coal mine and place a freight yard there" : "Click a place, a depot or a train to open it";
    }

    private void ShowStatus()
    {
        notices.Expire();
        if (!notices.Due()) return;
        if (workshop != null) { caption.Text = $"{notices.Text ?? "Click a step to see its numbers"}\nN next place{(workshop.Kind.Old == null ? "" : "    C compare")}    G gray    Middle drag rotate    Drag pan    Wheel zoom    F1 look"; return; }
        caption.Text = notices.Text ?? Hint();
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
        if (wanted && !building && !planSwitch.Shown && grip == null && !hand.Dragging && !files.Visible && !inspector.PicksYards && !inspector.PicksDepot) { wanted = false; picker.Open(); }
        dealt = (game, waiting, wanted);
        if (planSwitch.Shown) hand.Cancel();
        hand.Visible = Full && !planSwitch.Shown;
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
            CardTarget.Place => Seen(railway.Industry.Actors.Where(a => railway.WhyNotCard(kind, a.Id) == null).Select(a => (a.Id, new Vector3(a.X, shown.HeightAt(a.X, a.Y), a.Y), 60f))),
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
        notices.Tell(message);
        tools.Renew();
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
            Report.Write(game, file, new(playback.Paused, playback.Speed, tool is { } held ? GameBar.Title(held) : null, chosen,
                FormattableString.Invariant($"{worldCamera.Focus.X:F0} {worldCamera.Focus.Z:F0} {worldCamera.Zoom:F0}"), errors.Errors));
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
            worldCamera.Show(middle.X, middle.Y);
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
        playback.Hold();
        showRails = true;
    }

    private Skyline? skyline;

    private void WatchCamera()
    {
        worldCamera.Moved += FollowZoom;
        worldCamera.Placed += FollowCamera;
        worldCamera.PerspectiveChanged += ResizeLabels;
        planSwitch.Drawn += DrawPlan;
    }

    // What is drawn depends on how wide the view is.
    private void FollowZoom()
    {
        tools.Renew();
        float zoom = worldCamera.Zoom;
        scenery.Zoom(zoom);
        Ink.Zoom(zoom);
        Sky.Zoom(zoom);
        models.Zoom(zoom);
        places.Zoom(zoom);
    }

    private void FollowCamera()
    {
        sunlight.Fit(worldCamera, !planSwitch.Shown);
        var (metres, times, middle) = worldCamera.Plain;
        Ink.MovePlain(metres, times, middle);
    }

    // Labels keep their size on the screen.
    private void ResizeLabels()
    {
        float was = TrainModels.Fine(1);
        TrainModels.Flat = !worldCamera.Perspective;
        float times = worldCamera.Perspective ? TrainModels.Fine(1) : 1 / was;
        foreach (var label in FindChildren("*", nameof(Label3D), true, false).OfType<Label3D>()) if (label.FixedSize) label.PixelSize *= times;
    }

    private void TogglePlan()
    {
        if (workshop != null) return;
        // The plan view only shows the railway, so the tool goes down.
        Take(null);
        planSwitch.Toggle();
        Tell($"Plan view: {(planSwitch.Chosen ? "on" : "off")}");
        Refresh();
    }

    // Nothing is built or removed in the plan view, by a decision of the owner.
    private bool OnlyShows()
    {
        if (planSwitch.Chosen) Tell("The plan view only shows the railway. Go back with V to build");
        return planSwitch.Chosen;
    }

    private void DrawPlan(bool on)
    {
        Ink.Plan(on);
        scenery.Plan(on);
    }

    private void PreviewBuild(Vector2 pixel)
    {
        if (!tools.Show(pixel)) return;
        notices.Expire();
        caption.Text = $"{GameBar.Title(tools.Held!.Kind)}   /   {notices.Text ?? tools.Status}\nRight click {tools.Held.Undoes ?? "puts the tool down"}. Drag with the right button to move the view and with the middle one to turn it.";
    }

    private void Lay(Laying way) => Lay(way, null);

    private void Lay(Laying way, BuildPoint? corner)
    {
        if (OnlyShows()) return;
        if (tool != Tool.Track) Take(Tool.Track);
        piece.Choose(way, corner);
        tools.Renew();
        notices.Clear();
        Refresh();
        PreviewBuild(GetViewport().GetMousePosition());
    }

    // Takes a tool, or puts it down if the player already holds it.
    private void Hold(Tool wanted) => Take(tool == wanted ? null : wanted);

    private void Take(Tool? wanted)
    {
        if (wanted == Tool.Yards && !Full || wanted != null && OnlyShows()) return;
        if (tool == null && wanted != null) inspector.Choose(null, null);
        tools.Take(wanted);
        notices.Clear();
        notices.Hurry();
        if (grip?.Button == MouseButton.Left) grip = null;
        if (wanted == null) { overlay.Hide(); Refresh(); return; }
        if (!openedConstruction)
        {
            openedConstruction = true;
            if (worldCamera.Zoom < 230 && pointing.Middle is var middle) worldCamera.Show(middle.X, middle.Y, 230);
        }
        showRails = true;
        Refresh();
        PreviewBuild(GetViewport().GetMousePosition());
    }

    private void ToggleGrid()
    {
        gridded = !gridded;
        Tell($"Grid: {(gridded ? "on" : "off")}");
        tools.Renew();
        Refresh();
    }

    // A piece that was begun goes on.
    private void ToggleSnapping()
    {
        piece.Snapping = !piece.Snapping;
        Tell($"Snapping: {(piece.Snapping ? "on" : "off")}");
        tools.Renew();
        Refresh();
    }

    private void ToggleFollowing()
    {
        piece.Following = !piece.Following;
        Tell($"Follow land: {(piece.Following ? "on" : "off")}");
        tools.Renew();
        Refresh();
    }

    private void Undo()
    {
        if (OnlyShows()) return;
        tools.Forget();
        notices.Clear();
        Apply("track", "undo");
    }

    private bool BuildInput(InputEvent input)
    {
        if (input is InputEventKey { Pressed: true, Echo: false } key) return BuildKey(key);
        if (input is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left } up && tools.Release(up.Position))
        {
            PreviewBuild(up.Position);
            return true;
        }
        if (!building || input is not InputEventMouseButton { Pressed: true } button) return false;
        // Some systems turn the wheel sideways while Shift is down.
        bool wheel = button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight;
        bool raised = button.ShiftPressed && wheel && tools.Raise(button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelLeft ? 1 : -1);
        notices.Clear();
        if (!raised)
        {
            if (button.ButtonIndex != MouseButton.Left) return false;
            tools.Press(button.Position);
        }
        PreviewBuild(button.Position);
        return true;
    }

    private bool BuildKey(InputEventKey key)
    {
        if (key.Keycode == Key.Z) { Undo(); return true; }
        if (key.Keycode == Key.F3) { ToggleGrid(); return true; }
        if (key.Keycode == Key.F4 && !key.AltPressed) { ToggleSnapping(); return true; }
        if (key.Keycode == Key.F8) { ToggleFollowing(); return true; }
        if (key.Keycode == Key.C && Full) { ShowCity(); return true; }
        if (key.Keycode == Key.Escape && building) { PutDown(); return true; }
        if (GameBar.Shapes(tool) && key.Keycode is (Key.Pageup or Key.Pagedown))
        {
            brush.Step(key.Keycode == Key.Pageup ? 1 : -1);
            tools.Renew();
            return true;
        }
        Tool? chosen = key.Keycode switch { Key.B => Tool.Track, Key.S => Tool.Signals, Key.D => Tool.Depots, Key.T => Tool.Yards, Key.X => Tool.Remove, Key.G => Tool.Higher, Key.H => Tool.Lower, Key.J => Tool.Smooth, _ => null };
        if (chosen is not { } wanted) return false;
        Hold(wanted);
        return true;
    }

    // First what was begun, step by step, then the tool.
    private void PutDown()
    {
        if (!tools.Back()) { Take(null); return; }
        notices.Clear();
        PreviewBuild(GetViewport().GetMousePosition());
    }

    // These work the same while building.
    private bool PlaybackInput(InputEventKey key)
    {
        if (key.CtrlPressed && key.Keycode is (Key.S or Key.O)) AskForFile(key.Keycode == Key.S);
        else if (key.Keycode == Key.Space) playback.Toggle();
        else if (key.Keycode == Key.V) TogglePlan();
        else if (key.Keycode is >= Key.Key1 and <= Key.Key4)
            playback.Play(TopBar.Speeds[key.Keycode - Key.Key1]);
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
            new("Perspective", Key.P, "A trial. Far things look smaller. The scale is then right only across the middle of the picture", () => Is(planSwitch.Perspective), planSwitch.TogglePerspective)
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
        var size = GetViewport().GetVisibleRect().Size;
        float zoom = opening == Crossing ? 1.15f * Mathf.Max(2 * PineCrossing.HalfWidth * size.Y / size.X, 2 * PineCrossing.HalfHeight) : Widest;
        worldCamera.Show(opening.X, opening.Y, zoom, 0, 0);
    }

    private void ShowStart() => worldCamera.Show(opening.X, opening.Y, opening.Size, WorldCamera.UsualYaw, 0);

    // A button that went down over the land belongs to the camera until it goes up, also above panels.
    public override void _Input(InputEvent input)
    {
        if (grip is not { } held) return;
        if (input is InputEventMouseMotion motion)
        {
            // The button went up where the game could not see it.
            if (!motion.ButtonMask.HasFlag(held.Button switch { MouseButton.Left => MouseButtonMask.Left, MouseButton.Right => MouseButtonMask.Right, _ => MouseButtonMask.Middle })) { grip = null; return; }
            if (!held.Dragged && held.From.DistanceTo(motion.Position) < Pointing.DragFrom) return;
            if (!held.Dragged) steering.Grab(held.From);
            grip = held with { Last = motion.Position, Dragged = true };
            // The land must stay still while the left button works on it.
            if (held.Button != MouseButton.Right || tools.Held is not { Works: true }) DragCamera(held.Button, held.Last, motion.Position);
        }
        else if (input is InputEventMouseButton { Pressed: false } up && up.ButtonIndex == held.Button)
        {
            grip = null;
            if (held.Button == MouseButton.Right)
            {
                if (building && (cutting ? tools.Held?.Undoes != null : !held.Dragged)) { notices.Clear(); PutDown(); }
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
        notices.Hurry();
        if (button == MouseButton.Middle) steering.DragAround(from, to); else steering.Drag(from, to);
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
                steering.Zoom(button.Position, button.ButtonIndex == MouseButton.WheelUp);
            else if (button.ButtonIndex is MouseButton.Left or MouseButton.Right or MouseButton.Middle)
            {
                if (button.ButtonIndex == MouseButton.Left) PopupWindow.Dismiss(GetTree(), true);
                (grip, cutting) = ((button.ButtonIndex, button.Position, button.Position, false), tools.Held is { Works: true, Undoes: not null });
                steering.Release();
            }
        }
        else if (input is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.M) ShowAll();
            if (key.Keycode == Key.Home) ShowStart();
            notices.Hurry();
            worldCamera.Position();
        }
    }

    public override void _Process(double delta)
    {
        Sky.Drift((float)delta);
        double elapsed = playback.Elapsed();
        planSwitch.Advance(delta);
        Elapse(elapsed);
        ShowScenery();
        Ink.Contour(building || workshop != null);
        Ink.Grid(gridded && tool == Tool.Track ? railway.Rules.Step : 0);
        tools.Elapse(delta);
        if (building) PreviewBuild(GetViewport().GetMousePosition());
        int turn = (Input.IsKeyPressed(Key.E) ? 1 : 0) - (Input.IsKeyPressed(Key.Q) ? 1 : 0) + bar.Turning;
        if (turn == 0) return;
        steering.Turn(turn * (float)delta);
    }
}
