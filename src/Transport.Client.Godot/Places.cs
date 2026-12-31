using Godot;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Transport.Presentation;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;
using Transport.World;

// Draws actors and yards and finds the actor under the mouse. Reads the game and holds only pictures.
internal partial class Places : Node3D
{
    private const float Close = 330;
    // Wider views show only names, because nothing else fits.
    public const float Narrow = 900;
    private static readonly Color Calm = new("fff4cd"), Chosen = new("ffffff");
    private static readonly int Kinds = Enum.GetValues<ActorKind>().Length;
    // One picture for each kind of place, then smoke. A city that has outgrown its village has none, see TownPlan.cs.
    private readonly (ArrayMesh Near, ArrayMesh Far)[] meshes = new (ArrayMesh, ArrayMesh)[Kinds + 2];
    private readonly YardModels freight;
    private Palette palette;
    private readonly List<(Vector3 Top, float Phase)> chimneys = [];
    // Those of the city, with what they were found from.
    private readonly List<(Vector3 Top, float Phase)> stacks = [];
    private (Town? Town, Relief? Land, ImmutableArray<BuiltTrack> Built) stood;
    private float smoke;
    private readonly MultiMeshInstance3D[] nodes;
    private readonly List<Label3D> actorNames = [], yardNames = [];
    private readonly List<(int Id, Vector3 At, float Radius)> actors = [];
    private readonly List<(int Id, Vector3 At)> yards = [];
    private int? opened;
    private RailMap? placed;
    private Relief? land;
    private (int Look, int X, int Y)[] looks = [];
    private bool far, narrow = true;
    // Yards stand out while the player chooses one, and fade while the player chooses something else.
    public bool Picking { get; set; }
    public bool Faded { get; set; }
    public int Actors => actors.Count;
    public int Smoking => chimneys.Count + stacks.Count;
    public int Yards => yardNames.Count(n => n.Visible);

    public Places(Palette palette)
    {
        this.palette = palette;
        freight = new(palette);
        Draw();
        nodes = [.. meshes.Select(m => TrainModels.Instances(m.Near))];
    }

    public override void _Ready() { foreach (var node in nodes) AddChild(node); AddChild(freight); }

    private void Draw()
    {
        // Actors take a while, so each look is drawn when it is needed.
        Array.Clear(meshes);
        meshes[Kinds] = Models.Puff(palette);
        foreach (var (look, _, _) in looks) Need(look);
    }

    // Draws what the places of a world look like before it is shown, one look for each step of the result.
    public IEnumerable<object?> Prepare(Railway railway) { foreach (int look in railway.Industry.Actors.Select(a => LookOf(a, railway)).Distinct()) { Need(look); yield return null; } }

    private const int Grown = -1;
    private static int LookOf(ActorState a, Railway railway) => a.Kind == ActorKind.City && railway.Industry.City is { } city && city.People / 1000 >= TownPlan.Grown ? Grown : (int)a.Kind;
    private void Need(int look) { if (look != Grown && meshes[look].Near == null) meshes[look] = ActorModels.Draw(palette, (ActorKind)look); }

    // Smoke rises and drifts away. It is only a picture and follows no clock of the game.
    public override void _Process(double delta)
    {
        smoke = (smoke + (float)delta * 0.12f) % 1;
        const int lumps = 5;
        var poses = new List<Transform3D>();
        if (narrow)
            foreach (var (top, phase) in chimneys.Concat(stacks))
                for (int i = 0; i < lumps; i++)
                {
                    float age = (smoke + phase + (float)i / lumps) % 1, wide = 1.2f + 4.2f * age * (age > 0.8f ? (1 - age) * 5 : 1);
                    poses.Add(new(new Basis(Vector3.Up, i * 1.3f + phase * 6).Scaled(new(wide, wide * 0.8f, wide)), top + new Vector3(age * age * 9, age * 14, age * 4)));
                }
        TrainModels.Show(nodes[Kinds], poses);
    }

    // Finds the chimneys of the city that smoke.
    public void Smoke(Town town, Relief land, ImmutableArray<BuiltTrack> built)
    {
        if (ReferenceEquals(stood.Town, town) && ReferenceEquals(stood.Land, land) && stood.Built == built) return;
        stood = (town, land, built);
        stacks.Clear();
        foreach (var b in town.Buildings)
            if (b.Kind == TownKind.Stack && b.Stands(built, land)) stacks.Add((new((float)b.X, (float)land.At(b.X, b.Y).Height + TownModels.Smoke(b), (float)b.Y), b.Tint / 255f));
    }

    public void Wear(Palette palette)
    {
        if (this.palette == palette) return;
        this.palette = palette;
        freight.Wear(palette);
        Draw();
        Sharpen();
    }

    public void Zoom(float metres)
    {
        (far, narrow) = (metres > Close, metres < Narrow);
        Sharpen();
    }

    private void Sharpen()
    {
        foreach (var (node, mesh) in nodes.Zip(meshes)) node.Multimesh.Mesh = far ? mesh.Far : mesh.Near;
        freight.Sharpen(far);
    }

    public void Display(Railway railway, int? chosen, int? yard)
    {
        opened = yard;
        var all = railway.Industry.Actors;
        RegionLines.Display(railway.Cells);
        int Size(ActorState a) => railway.Industry.SizeOf(a);
        // The city grows.
        if (!ReferenceEquals(land, railway.Natural) || !looks.SequenceEqual(all.Select(a => (LookOf(a, railway), a.X, a.Y))))
        {
            (land, looks) = (railway.Natural, [.. all.Select(a => (LookOf(a, railway), a.X, a.Y))]);
            foreach (var (look, _, _) in looks) Need(look);
            Sharpen();
            actors.Clear();
            chimneys.Clear();
            var poses = meshes.Select(_ => new List<Transform3D>()).ToArray();
            foreach (var a in all)
            {
                var at = new Vector3(a.X, (float)land.At(a.X, a.Y).Height, a.Y);
                actors.Add((a.Id, at, Outskirts.Radius(a.Kind.ToString(), Size(a))));
                var pose = new Transform3D(new Basis(Vector3.Up, (float)Scars.Turn(a.Id)), at);
                if (LookOf(a, railway) is >= 0 and var look) poses[look].Add(pose);
                foreach (var top in ActorModels.Chimneys(a.Kind)) chimneys.Add((pose * top, chimneys.Count * 0.37f % 1));
            }
            Ink.Yards([.. all.Select(a => new Vector4(a.X, a.Y, (float)Scars.Turn(a.Id), (int)a.Kind))], [.. all.Select(railway.Industry.GroundOf)]);
            for (int i = 0; i < poses.Length; i++) if (i != Kinds) TrainModels.Show(nodes[i], poses[i]);
        }
        for (int i = 0; i < all.Length; i++)
        {
            Write(actorNames, i, NameOf(railway, all[i], narrow || all[i].Id == chosen), actors[i].At + Vector3.Up * 46, all[i].Id == chosen);
        }
        Hide(actorNames, all.Length);
        freight.Display(railway);
        if (!ReferenceEquals(placed, railway.Map))
        {
            placed = railway.Map;
            yards.Clear();
            foreach (var y in railway.Yards)
            {
                var middle = y.PlaceAt(0, (Yard.GoodsFrom + Yard.Edge) / 2.0);
                yards.Add((y.Id, new((float)middle.X, y.HeightMm / 1000f, (float)middle.Y)));
            }
        }
        ShowGoods(railway);
    }

    // The name of a place, and what it has or needs in closer views. The plan view shows the same words.
    public static string NameOf(Railway railway, ActorState a, bool all)
    {
        string name = a.Kind == ActorKind.City && railway.Industry.City is { } now ? City.Stages[now.Stage].Title : a.Kind.Title();
        return !all ? name : name + (Industry.RecipeOf(a.Kind) != null ? State(a) : railway.Industry.City is { } city ? State(city) : "");
    }

    public static string NameOf(Railway railway, Yard yard, bool all) => $"{(railway.PlaceOf(yard) == null ? "Storage" : "Yard")} {yard.Id}" +
        (all ? string.Concat(railway.GoodsAt(yard).Select((t, r) => (t, r)).Where(g => g.t > 0).Select(g => $"\n{g.t} t {((Resource)g.r).Name()}")) : "");

    // What a place has ready, or why it stands still.
    private static string State(ActorState a) => string.Concat(Industry.GivesOf(a).Select(r => $"\n{Industry.Ready(a, r)} t {r.Name()}")) + Industry.WorkOf(a) switch
    {
        PlaceWork.Full => "\nFull", PlaceWork.Missing => $"\nNeeds {string.Join(" and ", Industry.Lacking(a).Select(r => r.Name()))}", _ => ""
    };

    private static string State(CityState city) => $"\n{city.People / 1000:N0} people" +
        string.Concat(City.Stages[city.Stage].Needs.Where(n => City.CoverOf(city, n.Resource) < 0.8).Select(n => $"\nNeeds {n.Resource.Name()}"));

    // The number of each yard, and in closer views what lies there.
    private void ShowGoods(Railway railway)
    {
        int shown = 0;
        foreach (var (id, at) in yards)
        {
            if (railway.YardWith(id) is not { } yard) continue;
            Write(yardNames, shown++, NameOf(railway, yard, narrow), at + Vector3.Up * 15, id == opened || Picking, Faded);
        }
        Hide(yardNames, shown);
    }

    // The yard under a point on the screen.
    public int? PickYard(Camera3D camera, Vector2 pixel)
    {
        float metre = GetViewport().GetVisibleRect().Size.Y / camera.Size;
        return yards.Where(s => !camera.IsPositionBehind(s.At)).Select(s => (s.Id, Away: camera.UnprojectPosition(s.At + Vector3.Up * 3).DistanceTo(pixel)))
            .Where(s => s.Away < Math.Max(16, 24 * metre)).OrderBy(s => s.Away).Select(s => (int?)s.Id).FirstOrDefault();
    }

    // The actor whose buildings are under a point on the screen, or close to it in wide views.
    public int? Pick(Camera3D camera, Vector2 pixel)
    {
        float metre = GetViewport().GetVisibleRect().Size.Y / camera.Size;
        return actors.Where(a => !camera.IsPositionBehind(a.At)).Select(a => (a.Id, a.Radius, Away: camera.UnprojectPosition(a.At + Vector3.Up * 8).DistanceTo(pixel)))
            .Where(a => a.Away < Math.Max(26, a.Radius * 0.8f * metre)).OrderBy(a => a.Away).Select(a => (int?)a.Id).FirstOrDefault();
    }

    private static void Hide(List<Label3D> labels, int from) { for (int i = from; i < labels.Count; i++) labels[i].Hide(); }

    // A name that stands over the map and always faces the player.
    internal static Label3D Sign() => new()
    {
        Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FixedSize = true, PixelSize = TrainModels.Fine(0.0011f), FontSize = 34, LineSpacing = -6,
        OutlineSize = 12, NoDepthTest = true, OutlineModulate = Ui.Dark, Font = Ui.Narrow, Uppercase = true
    };

    private void Write(List<Label3D> labels, int index, string text, Vector3 at, bool chosen, bool faded = false)
    {
        if (index == labels.Count)
        {
            labels.Add(Sign());
            AddChild(labels[index]);
        }
        var label = labels[index];
        if (label.Text != text) label.Text = text;
        (label.Position, label.Modulate, label.FontSize) = (at, chosen ? Picking ? Ui.Lit : Chosen : faded ? new(Calm, 0.3f) : Calm, chosen ? 42 : 34);
        label.OutlineModulate = new(Ui.Dark, faded ? 0.3f : 1);
        label.Show();
    }
}
