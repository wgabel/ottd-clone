using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Presentation;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;
using Transport.World;

// Draws actors and stations and finds the actor under the mouse. Reads the game and holds only pictures.
internal partial class Places : Node3D
{
    private const float Close = 330;
    private static readonly Color Calm = new("fff4cd"), Chosen = new("ffffff");
    private static readonly int Kinds = Enum.GetValues<ActorKind>().Length;
    // One picture for each kind of place, then the platform, then smoke, then the city after each step of its growth.
    private readonly (ArrayMesh Near, ArrayMesh Far)[] meshes = new (ArrayMesh, ArrayMesh)[Kinds + 2 + ActorModels.CityLooks];
    private Palette palette;
    private readonly List<(Vector3 Top, float Phase)> chimneys = [];
    private float smoke;
    private readonly MultiMeshInstance3D[] nodes;
    private readonly List<Label3D> actorNames = [], stationNames = [];
    private readonly List<(int Id, Vector3 At, float Radius)> actors = [];
    private readonly List<(int Id, Vector3 At)> stations = [];
    private int? opened;
    private RailMap? placed;
    private Relief? land;
    private int[] looks = [];
    private bool far, narrow = true;
    // Stations stand out while the player chooses one, and fade while the player chooses something else.
    public bool Picking { get; set; }
    public bool Faded { get; set; }
    public int Actors => actors.Count;
    public int Smoking => chimneys.Count;
    public int Stations => stationNames.Count(n => n.Visible);

    public Places(Palette palette)
    {
        this.palette = palette;
        Draw();
        nodes = [.. meshes.Select(m => TrainModels.Instances(m.Near))];
    }

    public override void _Ready() { foreach (var node in nodes) AddChild(node); }

    private void Draw()
    {
        // Actors take a while, so each look is drawn when it is needed.
        Array.Clear(meshes);
        meshes[Kinds] = Models.Platform(palette);
        meshes[Kinds + 1] = Models.Puff(palette);
        foreach (int look in looks) Need(look);
    }

    private static int LookOf(ActorState a) => a.Size == 0 ? (int)a.Kind : Kinds + 1 + Math.Min(a.Size, ActorModels.CityLooks);
    private void Need(int look) { if (meshes[look].Near == null) meshes[look] = look < Kinds ? ActorModels.Draw(palette, (ActorKind)look) : ActorModels.Draw(palette, ActorKind.City, look - Kinds - 1); }

    // Smoke rises and drifts away. It is only a picture and follows no clock of the game.
    public override void _Process(double delta)
    {
        smoke = (smoke + (float)delta * 0.12f) % 1;
        const int lumps = 5;
        var poses = new List<Transform3D>();
        if (narrow)
            foreach (var (top, phase) in chimneys)
                for (int i = 0; i < lumps; i++)
                {
                    float age = (smoke + phase + (float)i / lumps) % 1, wide = 1.2f + 4.2f * age * (age > 0.8f ? (1 - age) * 5 : 1);
                    poses.Add(new(new Basis(Vector3.Up, i * 1.3f + phase * 6).Scaled(new(wide, wide * 0.8f, wide)), top + new Vector3(age * age * 9, age * 14, age * 4)));
                }
        TrainModels.Show(nodes[Kinds + 1], poses);
    }

    public void Wear(Palette palette)
    {
        if (this.palette == palette) return;
        this.palette = palette;
        Draw();
        Sharpen();
    }

    public void Zoom(float metres)
    {
        (far, narrow) = (metres > Close, metres < 900);
        Sharpen();
    }

    private void Sharpen()
    {
        foreach (var (node, mesh) in nodes.Zip(meshes)) node.Multimesh.Mesh = far ? mesh.Far : mesh.Near;
    }

    public void Display(Railway railway, int? chosen, int? platform)
    {
        opened = platform;
        var all = railway.Industry.Actors;
        // Scrap piles and wrecks disappear, and cities grow.
        if (!ReferenceEquals(land, railway.Land) || !looks.SequenceEqual(all.Select(LookOf)))
        {
            (land, looks) = (railway.Land, [.. all.Select(LookOf)]);
            foreach (int look in looks) Need(look);
            Sharpen();
            actors.Clear();
            chimneys.Clear();
            var poses = meshes.Select(_ => new List<Transform3D>()).ToArray();
            foreach (var a in all)
            {
                var at = new Vector3(a.X, (float)land.At(a.X, a.Y).Height, a.Y);
                actors.Add((a.Id, at, Outskirts.Radius(a.Kind.ToString(), a.Size)));
                var pose = new Transform3D(new Basis(Vector3.Up, (float)Scars.Turn(a.Id)), at);
                poses[LookOf(a)].Add(pose);
                foreach (var top in ActorModels.Chimneys(a.Kind, a.Size)) chimneys.Add((pose * top, chimneys.Count * 0.37f % 1));
            }
            Ink.Yards([.. all.Select(a => new Vector4(a.X, a.Y, (float)Scars.Turn(a.Id), (int)a.Kind))]);
            for (int i = 0; i < poses.Length; i++) if (i != Kinds && i != Kinds + 1) TrainModels.Show(nodes[i], poses[i]);
        }
        for (int i = 0; i < all.Length; i++)
        {
            // Far away only the name fits.
            string wants = string.Concat(railway.Industry.Contracts.Where(c => c.Actor == all[i].Id && c.Stage != ContractStage.Completed)
                .Select(c => c.Stage == ContractStage.Offered ? "\nNew contract" : $"\nContract: {c.Resource.Name()} {c.Delivered} / {c.Amount} t"));
            wants = string.Concat(Industry.NeedsOf(all[i]).Select(n => $"\n{n.Resource} {all[i].Fed[(int)n.Resource] / 100} / {n.Tonnes}")) + wants;
            Write(actorNames, i, all[i].Kind.Title() + (narrow || all[i].Id == chosen ? wants : ""), actors[i].At + Vector3.Up * 46, all[i].Id == chosen);
        }
        Hide(actorNames, all.Length);
        ShowGoods(railway);
        if (ReferenceEquals(placed, railway.Map)) return;
        placed = railway.Map;
        var platforms = new List<Transform3D>();
        stations.Clear();
        foreach (var station in railway.Stations)
        {
            var (pose, actor) = (railway.PoseAt(station.At), railway.ActorAt(station));
            // On the side of the actor, unless other track is there.
            double side = actor == null || Math.Cos(pose.Angle) * (actor.Y - pose.Y) - Math.Sin(pose.Angle) * (actor.X - pose.X) >= 0 ? 5 : -5;
            if (Blocked(side) && !Blocked(-side)) side = -side;
            var spot = pose.Offset(side);
            var at = new Vector3((float)spot.X, railway.HeightMm(station.At) / 1000f, (float)spot.Y);
            platforms.Add(new(new Basis(Vector3.Up, -(float)pose.Angle + (side > 0 ? 0 : Mathf.Pi)), at));
            stations.Add((station.Id, at));

            bool Blocked(double lateral)
            {
                var p = pose.Offset(lateral);
                return railway.Tracks.Any(t => t.Path.Within(p.X, p.Y, 4.5));
            }
        }
        ShowGoods(railway);
        TrainModels.Show(nodes[Kinds], platforms);
    }

    // The number of each station, and in closer views what lies there.
    private void ShowGoods(Railway railway)
    {
        int shown = 0;
        foreach (var (id, at) in stations)
        {
            if (railway.StationWith(id) is not { } station) continue;
            var goods = narrow ? railway.GoodsAt(station).Select((t, r) => (t, r)).Where(g => g.t > 0).Select(g => $"\n{g.t} t {((Resource)g.r).Name()}") : [];
            Write(stationNames, shown++, $"S{id}{string.Concat(goods)}", at + Vector3.Up * 12, id == opened || Picking, Faded);
        }
        Hide(stationNames, shown);
    }

    // The station whose platform is under a point on the screen.
    public int? PickStation(Camera3D camera, Vector2 pixel)
    {
        float metre = GetViewport().GetVisibleRect().Size.Y / camera.Size;
        return stations.Select(s => (s.Id, Away: camera.UnprojectPosition(s.At + Vector3.Up * 3).DistanceTo(pixel)))
            .Where(s => s.Away < Math.Max(16, 14 * metre)).OrderBy(s => s.Away).Select(s => (int?)s.Id).FirstOrDefault();
    }

    // The actor whose buildings are under a point on the screen, or close to it in wide views.
    public int? Pick(Camera3D camera, Vector2 pixel)
    {
        float metre = GetViewport().GetVisibleRect().Size.Y / camera.Size;
        return actors.Select(a => (a.Id, a.Radius, Away: camera.UnprojectPosition(a.At + Vector3.Up * 8).DistanceTo(pixel)))
            .Where(a => a.Away < Math.Max(26, a.Radius * 0.8f * metre)).OrderBy(a => a.Away).Select(a => (int?)a.Id).FirstOrDefault();
    }

    private static void Hide(List<Label3D> labels, int from) { for (int i = from; i < labels.Count; i++) labels[i].Hide(); }

    private void Write(List<Label3D> labels, int index, string text, Vector3 at, bool chosen, bool faded = false)
    {
        if (index == labels.Count)
        {
            labels.Add(new()
            {
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FixedSize = true, PixelSize = 0.0011f, FontSize = 34, LineSpacing = -6,
                OutlineSize = 12, NoDepthTest = true, OutlineModulate = Ui.Dark, Font = Ui.Narrow, Uppercase = true
            });
            AddChild(labels[index]);
        }
        var label = labels[index];
        if (label.Text != text) label.Text = text;
        (label.Position, label.Modulate, label.FontSize) = (at, chosen ? Picking ? Ui.Lit : Chosen : faded ? new(Calm, 0.3f) : Calm, chosen ? 42 : 34);
        label.OutlineModulate = new(Ui.Dark, faded ? 0.3f : 1);
        label.Show();
    }
}
