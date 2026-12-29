using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

// Development tool for finding the form of a model out of simple shapes. Its models are concepts to be finished in Blender, and
// games never read them. It is a scene of its own, so it opens without a world.
// Concept.cs holds the layers of a model, ConceptMesh.cs turns them into shapes, Flow.cs makes flowing ones and ConceptPanels.cs has the controls.
// ActorMaker.cs makes random places in the styles of ActorStyles.cs. ConceptPaint.cs has the colors.
// ConceptExport.cs writes models for Blender.
public partial class ModelsConceptTool : Node3D
{
    private const string Extension = "concept.json";
    // Up to here track never comes closer to a place in the game, and a goods wagon with its gap is this long.
    private const float Reach = 41, Wagon = 12;
    private const int Versions = 6, MostUndo = 200;
    private const float DragFrom = 6;

    private Concept concept = new();
    private readonly Stack<Concept> undone = [];
    private readonly List<Concept> before = [];
    // Changes with the same key belong to one drag of a slider and are undone together.
    private string? lastEdit;
    private Layer? draft;
    private int? selected;
    private bool asChild;
    // What was copied, with the parent it had then.
    private (Layer Layer, Layer? Parent)? copied;
    // While these are on screen a click chooses one of them.
    private Concept[] versions = [];
    private int levels = int.MaxValue;
    private readonly Random random = new();

    private readonly Camera3D camera = new() { Fov = 35, Near = 0.1f, Far = 4000 };
    private Vector3 focus = new(0, 5, 0);
    private float yaw = 0.6f, pitch = 0.45f, distance = 60;
    private Vector2? pressed;
    private bool dragged;

    private readonly DirectionalLight3D sun = new() { ShadowEnabled = true, LightEnergy = 1.1f };
    private readonly Node3D model = new(), guide = new();
    private IReadOnlyCollection<LayerMesh> shown = [];
    private bool stale = true;
    private readonly Control screen = new() { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Ui.Theme };
    private readonly Label caption = new();
    private string? notice;
    private ulong noticeUntil;
    private ShapePanel shape = null!;
    private LayerPanel list = null!;
    private FileDialog files = null!, exports = null!;
    // What the next export should be like.
    private (double Smoothing, bool OpenBelow) wanted;
    private bool busy;
    private string? told;

    // Kept while they are in use, because every step of a slider asks for them again.
    private Dictionary<(Color, bool, double, bool), StandardMaterial3D> materials = [];
    // The line around the chosen layer. It leaves the color of the layer as it is.
    private readonly StandardMaterial3D line = new()
    {
        AlbedoColor = Ui.Lit, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Front, Grow = true
    };
    private readonly MeshInstance3D around = new() { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };

    // The layer that the sliders change.
    private Layer? Edited => draft ?? concept.Find(selected);
    // Where a new shape goes. Without a selection it stands on the ground.
    private int? NewParent => asChild ? selected : concept.ParentOf(selected)?.Id;
    private Concept WithDraft => draft == null ? concept : concept.Add(draft, NewParent);

    public override void _Ready()
    {
        AddChild(camera);
        camera.Current = true;
        AddChild(sun);
        sun.RotationDegrees = new(-48, 35, 0);
        var air = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new("5d6165"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new("aeb9c8"), AmbientLightEnergy = 0.55f, SsaoEnabled = true
        };
        ConceptPaint.Halo(air);
        AddChild(new WorldEnvironment { Environment = air });
        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new(1000, 1000) }, Position = new(0, -0.02f, 0),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new("6f7376"), Roughness = 1 }
        });
        AddChild(model);
        around.MaterialOverride = line;
        AddChild(around);
        MakeGuide();
        AddChild(guide);

        AddChild(screen);
        screen.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        shape = new();
        list = new();
        screen.AddChild(shape);
        screen.AddChild(list);
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        caption.MouseFilter = Control.MouseFilterEnum.Ignore;
        screen.AddChild(caption);
        Ui.Pin(caption, Control.LayoutPreset.CenterBottom);

        shape.Edited += Edit;
        shape.EditEnded += () => lastEdit = null;
        shape.PlaceChosen += child => { asChild = child; Move(); };
        shape.NewRequested += Plan;
        shape.AddRequested += AddDraft;
        shape.CancelRequested += Cancel;
        shape.RandomRequested += AddRandom;
        list.Chosen += id => { Forget(); Select(id); };
        list.Varied += (much, level, several) => Vary(much, level, several);
        list.LevelsChosen += count => { levels = count; stale = true; };
        list.GuideShown += on => guide.Visible = on;
        list.LockToggled += () => Change("lock", l => l with { Locked = !l.Locked });
        list.DeleteRequested += Delete;
        list.CopyRequested += Copy;
        list.PasteRequested += Paste;
        list.UndoRequested += Undo;
        list.RedoRequested += Redo;
        list.ModelRequested += MakeModel;
        list.PlaceRequested += MakePlace;
        list.StoryChanged += Retell;
        list.StoryEnded += () => lastEdit = null;
        list.ClearRequested += Clear;
        list.OpenRequested += () => AskForFile(false);
        list.SaveRequested += () => AskForFile(true);
        list.ExportRequested += AskForExport;

        files = new FileDialog { Access = FileDialog.AccessEnum.Filesystem, Filters = [$"*.{Extension};Concepts"], UseNativeDialog = true };
        files.FileSelected += file => { if (files.FileMode == FileDialog.FileModeEnum.SaveFile) Save(file); else Open(file); };
        AddChild(files);
        exports = new FileDialog { Access = FileDialog.AccessEnum.Filesystem, Filters = ["*.glb;Models"], UseNativeDialog = true, FileMode = FileDialog.FileModeEnum.SaveFile, Title = "Export model" };
        exports.FileSelected += Export;
        AddChild(exports);

        Plan();
        PositionCamera();
        // For starting with a saved concept: --design FILE. With --pictures FILE it only draws that concept and stops,
        // and with --export FILE it only exports it. --smoothing METRES and --underside belong to that.
        string[] args = OS.GetCmdlineUserArgs();
        string? After(string name) => Array.IndexOf(args, name) is >= 0 and var at && at + 1 < args.Length ? args[at + 1] : null;
        if (After("--design") is not { } design) return;
        if (After("--export") is { } made) Export(design, made, After("--smoothing"), args.Contains("--underside"));
        else if (After("--pictures") is { } pictures) Draw(design, pictures); else Open(design);
    }

    private async void Draw(string design, string file)
    {
        int result = 1;
        try
        {
            var read = Concept.Read(File.ReadAllText(design));
            // Nothing but the pictures needs drawing.
            GetViewport().Disable3D = true;
            screen.Hide();
            await ConceptSheet.Draw(this, read, file);
            result = 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { GD.PrintErr(e.Message); }
        GetTree().Quit(result);
    }

    private async void Export(string design, string file, string? smoothing, bool underside)
    {
        int result = 1;
        try
        {
            double small = ConceptExport.Smoothing;
            if (smoothing != null && !(double.TryParse(smoothing, NumberStyles.Float, CultureInfo.InvariantCulture, out small) && small is >= 0 and <= ConceptExport.Most))
                throw new InvalidDataException($"Smoothing is a number of metres from 0 to {ConceptExport.Most}.");
            var read = Concept.Read(File.ReadAllText(design));
            GetViewport().Disable3D = true;
            screen.Hide();
            GD.Print(await ConceptExport.Write(this, read, file, small, !underside));
            result = 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { GD.PrintErr(e.Message); }
        GetTree().Quit(result);
    }

    // Three wagons of the game and a ring around the ground that a place may use.
    private void MakeGuide()
    {
        var quiet = new StandardMaterial3D { AlbedoColor = new("8a8f93"), Roughness = 1 };
        for (int i = -1; i <= 1; i++)
            guide.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(10.7f, 3.4f, 2.6f) }, Position = new(i * Wagon, 2.3f, -Reach - 4), MaterialOverride = quiet });
        guide.AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = Reach, OuterRadius = Reach + 0.3f, Rings = 128, RingSegments = 6 },
            MaterialOverride = quiet, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    // Layers ---------------------------------------------------------------------------------------------------------

    private void Commit(Concept next, string? key = null)
    {
        if (key == null || key != lastEdit)
        {
            before.Add(concept);
            if (before.Count > MostUndo) before.RemoveAt(0);
        }
        lastEdit = key;
        undone.Clear();
        concept = next;
        stale = true;
    }

    private void Undo()
    {
        Forget();
        if (draft != null) { draft = null; stale = true; return; }
        if (before.Count == 0) return;
        undone.Push(concept);
        concept = before[^1];
        before.RemoveAt(before.Count - 1);
        Returned();
    }

    private void Redo()
    {
        Forget();
        if (!undone.TryPop(out var next)) return;
        draft = null;
        before.Add(concept);
        concept = next;
        Returned();
    }

    private void Returned()
    {
        lastEdit = null;
        if (concept.Find(selected) == null) selected = null;
        stale = true;
    }

    // Moves a slider or a choice of the shape in hand.
    private void Edit(string name, Func<Layer, Layer> change)
    {
        Forget();
        if (draft == null) { Change(name, change); return; }
        var next = change(draft);
        if (concept.Add(next, NewParent).Fits) draft = next; else TellFull();
        stale = true;
    }

    private void Change(string name, Func<Layer, Layer> change)
    {
        if (concept.Find(selected) is not { } layer) return;
        var next = concept.Change(layer.Id, change);
        if (next.Fits) Commit(next, $"{layer.Id} {name}"); else TellFull();
        stale = true;
    }

    // Starts a new shape. It is only planned until it is added.
    private void Plan()
    {
        Forget();
        lastEdit = null;
        draft = Layer.Usual(concept.Find(NewParent)) with { Id = concept.NextId, Seed = random.Next() };
        if (!WithDraft.Fits) { draft = null; TellFull(); }
        stale = true;
    }

    // The planned shape follows the choice of its parent.
    private int? draftParent;
    private void Move()
    {
        stale = true;
        if (draft == null) return;
        int? parent = NewParent;
        var next = draft.Under(concept.Find(parent), parent == null != (draftParent == null));
        if (concept.Add(next, parent).Fits) draft = next;
        else { draft = null; TellFull(); }
    }

    private void AddDraft()
    {
        if (draft == null) return;
        var layer = draft;
        var next = WithDraft;
        draft = null;
        Commit(next);
        selected = layer.Id;
        Reveal(layer.Id);
    }

    private void Cancel()
    {
        draft = null;
        stale = true;
    }

    private void AddRandom()
    {
        Forget();
        int? parent = NewParent;
        draft = null;
        stale = true;
        if (Chance.Add(concept, parent, list.Kinds, random) is not { } layer) { TellFull(); return; }
        Commit(concept.Add(layer, parent));
        selected = layer.Id;
        Reveal(layer.Id);
    }

    // A new layer is never hidden by the slider for levels.
    private void Reveal(int id)
    {
        if (concept.All().First(l => l.Layer.Id == id).Level > levels) levels = int.MaxValue;
    }

    private void Delete()
    {
        Forget();
        if (concept.Find(selected) is not { } layer) return;
        int? parent = concept.ParentOf(layer.Id)?.Id;
        Commit(concept.Remove(layer.Id));
        Select(parent);
    }

    private void MakeModel(int most)
    {
        Forget();
        (draft, selected, levels) = (null, null, int.MaxValue);
        Commit(Chance.Model(most, list.Kinds, random));
        Rebuild();
        FrameAll();
    }

    // Random numbers of the last place, one for each ingredient. Keeping them keeps that part of it.
    private readonly Dictionary<Ingredient, int> rolls = [];
    private Concept? place;

    private void MakePlace(Story story, Ingredient? one)
    {
        Forget();
        foreach (var each in Enum.GetValues<Ingredient>()) if (one == null || one == each || !rolls.ContainsKey(each)) rolls[each] = random.Next();
        (draft, selected, levels) = (null, null, int.MaxValue);
        place = ActorMaker.Make(story, rolls);
        Commit(place);
        Rebuild();
        // While one part is rolled again the camera stays, so that the difference can be seen.
        if (one == null) FrameAll();
    }

    // Changes the place on screen while a slider moves. Once it was edited by hand it stays as it is.
    private void Retell(Story story)
    {
        if (place == null || concept != place) return;
        Forget();
        (draft, selected) = (null, null);
        place = ActorMaker.Make(story, rolls);
        Commit(place, "story");
        stale = true;
    }

    // One undo brings everything back, so it does not ask.
    private void Clear()
    {
        Forget();
        (draft, selected, levels) = (null, null, int.MaxValue);
        // The next model does not go into the file of this one by accident.
        files.CurrentFile = "";
        stale = true;
        if (concept.Layers.IsEmpty) return;
        Commit(new());
        Tell("The scene is empty. Undo brings everything back");
    }

    private void Select(int? id)
    {
        lastEdit = null;
        selected = id;
        Move();
    }

    private void Copy()
    {
        if (concept.Find(selected) is not { } layer) return;
        copied = (layer, concept.ParentOf(selected));
        stale = true;
        Tell($"Copied {layer.Title.ToLowerInvariant()}{(layer.Children.IsEmpty ? "" : " with everything glued to it")}");
    }

    // Beside the chosen layer or glued to it. Without a choice it goes on the ground.
    private void Paste(bool child)
    {
        Forget();
        if (copied is not { } copy) return;
        if (child && concept.Find(selected) == null) { Tell("Click a shape first"); return; }
        int? parent = child ? selected : concept.ParentOf(selected)?.Id;
        int id = concept.NextId;
        var next = concept.Paste(copy.Layer, copy.Parent, parent);
        if (!next.Fits) { TellFull(); return; }
        draft = null;
        Commit(next);
        selected = id;
        Reveal(id);
    }

    private void Vary(double much, bool wholeLevel, bool several)
    {
        Forget();
        draft = null;
        stale = true;
        if (concept.Find(selected) is not { } layer) { Tell("Click a shape first"); return; }
        int level = concept.All().First(l => l.Layer.Id == layer.Id).Level;
        int[] ids = [.. concept.All().Where(l => wholeLevel ? l.Level == level : l.Layer.Id == layer.Id).Where(l => !l.Layer.Locked).Select(l => l.Layer.Id)];
        if (ids.Length == 0) { Tell("What you chose is locked"); return; }
        Concept[] made = [.. Enumerable.Range(0, several ? Versions : 1).Select(_ => Chance.Vary(concept, ids, much, list.Kinds, random)).OfType<Concept>()];
        if (made.Length == 0) { TellFull(); return; }
        if (!several) { Commit(made[0]); return; }
        versions = made;
        ShowVersions();
        FrameAll();
        Tell("Click the version you like. Esc keeps the old one", 60);
    }

    private void Take(int version)
    {
        var next = versions[version];
        Forget();
        Commit(next);
        Rebuild();
        FrameAll();
    }

    // Puts the versions away.
    private void Forget()
    {
        if (versions.Length == 0) return;
        versions = [];
        notice = null;
        Rebuild();
        FrameAll();
    }

    private void TellFull() => Tell("That would be too many shapes. Use a lower count or fewer facets");
    private void Tell(string text, int seconds = 5) => (notice, noticeUntil) = (text, Time.GetTicksMsec() + (ulong)seconds * 1000);

    // Files ----------------------------------------------------------------------------------------------------------

    private void AskForFile(bool save)
    {
        files.FileMode = save ? FileDialog.FileModeEnum.SaveFile : FileDialog.FileModeEnum.OpenFile;
        files.Title = $"{(save ? "Save" : "Open")} concept";
        if (save && string.IsNullOrEmpty(files.CurrentFile)) files.CurrentFile = $"my.{Extension}";
        files.PopupCentered(new Vector2I(820, 520));
    }

    private void Save(string file)
    {
        try
        {
            File.WriteAllText(file, concept.Write());
            Tell($"Saved {Path.GetFileName(file)}{(draft == null ? "" : ". The shape that you have not added yet is not in it")}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell($"Could not save. {e.Message}"); }
    }

    private void AskForExport(double smoothing, bool openBelow)
    {
        if (busy) return;
        if (concept.Layers.IsEmpty) { Tell("There is nothing to export. Add a shape first"); return; }
        wanted = (smoothing, openBelow);
        if (string.IsNullOrEmpty(exports.CurrentFile)) exports.CurrentFile = "my.glb";
        exports.PopupCentered(new Vector2I(820, 520));
    }

    private async void Export(string file)
    {
        if (busy) return;
        busy = true;
        Tell("Joining the shapes", 600);
        bool unfinished = draft != null;
        try { Tell($"{await ConceptExport.Write(this, concept, file, wanted.Smoothing, wanted.OpenBelow)}{(unfinished ? ". The shape that you have not added yet is not in it" : "")}", 12); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { Tell($"Could not export. {e.Message}", 12); }
        finally { busy = false; }
    }

    private void Open(string file)
    {
        try
        {
            var next = Concept.Read(File.ReadAllText(file));
            Forget();
            (draft, selected, levels) = (null, null, int.MaxValue);
            Commit(next);
            Rebuild();
            FrameAll();
            Tell($"Opened {Path.GetFileName(file)}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { Tell($"Could not open {Path.GetFileName(file)}. {e.Message}"); }
    }

    // Picture --------------------------------------------------------------------------------------------------------

    // Sliders can move several times in a frame, but the model is made only once.
    public override void _Process(double delta)
    {
        if (stale) Rebuild();
        if (notice != null && noticeUntil < Time.GetTicksMsec()) notice = null;
        string text = notice ?? (draft != null ? "Set up the shape and click Add. Click another shape to change where it goes"
            : selected != null ? "Drag turns    Right drag moves    Wheel zooms    F shows all" : "Click a shape to change it");
        if (text != told) caption.Text = told = text;
    }

    private void Rebuild()
    {
        stale = false;
        draftParent = draft == null ? null : NewParent;
        var all = WithDraft;
        if (versions.Length == 0)
        {
            shown = ConceptMesh.Build(all, draft == null ? levels : int.MaxValue);
            var paint = Paint(all);
            Show(shown.Select(m => (m, paint(m.Id))), shown.FirstOrDefault(m => m.Id == Edited?.Id));
        }
        var edited = Edited;
        shape.Display(edited, edited != null ? ConceptPaint.Colors(all)[edited.Id] : ConceptPaint.Clay, draft != null, draft != null ? concept.Find(NewParent) : concept.ParentOf(selected), asChild, selected != null);
        var (shapes, _) = concept.Cost();
        list.Display(concept, selected, levels, (int)shapes, before.Count > 0 || draft != null, undone.Count > 0, copied != null);
    }

    // The material of each layer. What has not been added yet can be seen through.
    private Func<int, StandardMaterial3D> Paint(Concept concept)
    {
        var colors = ConceptPaint.Colors(concept);
        var layers = concept.All().ToDictionary(l => l.Layer.Id, l => l.Layer);
        // Dragging the color picker leaves many behind.
        if (materials.Count > 300) materials = [];
        return id =>
        {
            var key = (colors[id], layers[id].Light, layers[id].Light ? layers[id].Strength : 0, id == draft?.Id);
            if (!materials.TryGetValue(key, out var made)) materials[key] = made = ConceptPaint.Material(key.Item1, key.Item2, key.Item3, key.Item4 ? 0.6f : 1);
            return made;
        };
    }

    private void ShowVersions()
    {
        // The slider for levels has nothing to do here.
        var built = versions.Select(v => ConceptMesh.Build(v)).ToArray();
        float wide = built.SelectMany(b => b).SelectMany(m => m.Points).Select(p => Math.Max(Math.Abs(p.X), Math.Abs(p.Z))).DefaultIfEmpty(5).Max() * 2.3f;
        float high = built.SelectMany(b => b).SelectMany(m => m.Points).Select(p => p.Y).DefaultIfEmpty(5).Max();
        // Two rows, seen from the side where the camera stands. High models need more room between them.
        Vector3 right = new(MathF.Cos(yaw), 0, -MathF.Sin(yaw)), back = new(-MathF.Sin(yaw), 0, -MathF.Cos(yaw));
        Vector3[] places = [.. versions.Select((_, i) => right * ((i % 3 - 1) * wide) + back * ((i / 3 - 0.5f) * (wide * 1.2f + high)))];
        var paints = versions.Select(Paint).ToArray();
        var parts = built.SelectMany((b, i) => b.Select(m => (Mesh: Moved(m, i, places[i]), Material: paints[i](m.Id)))).ToArray();
        shown = [.. parts.Select(p => p.Mesh)];
        Show(parts, null);

        // The number of a mesh is that of its version here.
        static LayerMesh Moved(LayerMesh mesh, int version, Vector3 by)
        {
            var moved = new LayerMesh(version);
            moved.Points.AddRange(mesh.Points.Select(p => p + by));
            moved.Normals.AddRange(mesh.Normals);
            return moved;
        }
    }

    private void Show(IEnumerable<(LayerMesh Mesh, StandardMaterial3D Material)> parts, LayerMesh? lined)
    {
        around.Visible = lined?.Points.Count > 0;
        if (around.Visible) around.Mesh = ConceptPaint.Shell(lined!);
        int used = 0;
        foreach (var (mesh, material) in parts)
        {
            if (mesh.Points.Count == 0) continue;
            if (used == model.GetChildCount()) model.AddChild(new MeshInstance3D { Mesh = new ArrayMesh() });
            var node = model.GetChild<MeshInstance3D>(used++);
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = mesh.Points.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = mesh.Normals.ToArray();
            var drawn = (ArrayMesh)node.Mesh;
            drawn.ClearSurfaces();
            drawn.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            (node.MaterialOverride, node.Visible) = (material, true);
        }
        for (; used < model.GetChildCount(); used++) model.GetChild<MeshInstance3D>(used).Visible = false;
    }

    private void PositionCamera()
    {
        var way = new Vector3(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));
        camera.LookAtFromPosition(focus + way * distance, focus);
        // Shadows are as fine as the view allows.
        sun.DirectionalShadowMaxDistance = distance * 3;
        // The line stays equally thin at every distance.
        line.GrowAmount = distance * 0.0022f;
    }

    // Moves the camera until everything is in view.
    private void FrameAll()
    {
        var points = shown.SelectMany(m => m.Points);
        if (!points.Any()) return;
        var (low, high) = (new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), new Vector3(float.MinValue, float.MinValue, float.MinValue));
        foreach (var p in points) (low, high) = (low.Min(p), high.Max(p));
        focus = (low + high) / 2;
        // The panels cover both sides.
        distance = Math.Clamp((high - low).Length() / 2 / MathF.Sin(Mathf.DegToRad(camera.Fov / 2)) * 1.15f, 1, 2500);
        PositionCamera();
    }

    // Input ----------------------------------------------------------------------------------------------------------

    private void Click(Vector2 pixel)
    {
        Vector3 from = camera.ProjectRayOrigin(pixel), along = camera.ProjectRayNormal(pixel);
        // The planned shape cannot be its own parent.
        int? hit = shown.Where(m => draft == null || m.Id != draft.Id).Select(m => (m.Id, Far: m.Hit(from, along))).Where(m => m.Far != null).OrderBy(m => m.Far).Select(m => (int?)m.Id).FirstOrDefault();
        if (versions.Length > 0) { if (hit is { } version) Take(version); }
        else if (hit != null || draft == null) Select(hit);
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } left)
        {
            if (left.Pressed)
            {
                (pressed, dragged) = (left.Position, false);
                GetViewport().GuiReleaseFocus();
            }
            else
            {
                if (pressed != null && !dragged) Click(left.Position);
                pressed = null;
            }
        }
        else if (input is InputEventMouseMotion motion)
        {
            if (motion.ButtonMask.HasFlag(MouseButtonMask.Left) && pressed is { } start)
            {
                dragged |= start.DistanceTo(motion.Position) > DragFrom;
                if (!dragged) return;
                yaw -= motion.Relative.X * 0.008f;
                pitch = Math.Clamp(pitch + motion.Relative.Y * 0.008f, -0.2f, 1.55f);
            }
            else if ((motion.ButtonMask & (MouseButtonMask.Right | MouseButtonMask.Middle)) != 0)
            {
                float metres = 2 * distance * MathF.Tan(Mathf.DegToRad(camera.Fov / 2)) / GetViewport().GetVisibleRect().Size.Y;
                focus += (camera.Basis.Y * motion.Relative.Y - camera.Basis.X * motion.Relative.X) * metres;
            }
            else return;
            PositionCamera();
        }
        else if (input is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
        {
            distance = Math.Clamp(distance * (wheel.ButtonIndex == MouseButton.WheelUp ? 0.88f : 1 / 0.88f), 1, 2500);
            PositionCamera();
        }
        else if (input is InputEventKey { Pressed: true, Echo: false } key) Press(key);
    }

    private void Press(InputEventKey key)
    {
        if (key.CtrlPressed)
        {
            if (key.Keycode == Key.Z) { if (key.ShiftPressed) Redo(); else Undo(); }
            else if (key.Keycode == Key.Y) Redo();
            else if (key.Keycode == Key.C) Copy();
            else if (key.Keycode == Key.V) Paste(key.ShiftPressed);
            else if (key.Keycode is Key.S or Key.O) AskForFile(key.Keycode == Key.S);
            else if (key.Keycode == Key.E) list.ToggleExport();
        }
        else if (key.Keycode is Key.Enter or Key.KpEnter) AddDraft();
        else if (key.Keycode == Key.Delete) Delete();
        else if (key.Keycode == Key.F) FrameAll();
        else if (key.Keycode == Key.Escape)
        {
            if (versions.Length > 0) Forget();
            else if (draft != null) Cancel();
            else Select(null);
        }
    }
}
