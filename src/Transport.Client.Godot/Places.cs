using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;
using Transport.World;

// Draws actors and stations and finds the actor under the mouse. Reads the game and holds only pictures.
internal partial class Places : Node3D
{
    private const float Close = 330;
    private static readonly Color Calm = new("fff4cd"), Chosen = new("ffffff");
    private readonly (ArrayMesh Near, ArrayMesh Far)[] meshes = new (ArrayMesh, ArrayMesh)[Enum.GetValues<ActorKind>().Length + 1];
    private readonly MultiMeshInstance3D[] nodes;
    private readonly List<Label3D> actorNames = [], stationNames = [];
    private readonly List<(int Id, Vector3 At)> actors = [];
    private RailMap? placed;
    private Relief? land;
    private bool far, narrow = true;
    public int Actors => actors.Count;
    public int Stations => stationNames.Count(n => n.Visible);

    public Places(Palette palette)
    {
        Draw(palette);
        nodes = [.. meshes.Select(m => TrainModels.Instances(m.Near))];
    }

    public override void _Ready() { foreach (var node in nodes) AddChild(node); }

    private void Draw(Palette palette)
    {
        foreach (var kind in Enum.GetValues<ActorKind>()) meshes[(int)kind] = Models.Actor(palette, kind);
        meshes[^1] = Models.Platform(palette);
    }

    public void Wear(Palette palette)
    {
        Draw(palette);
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

    public void Display(Railway railway, int? chosen)
    {
        var all = railway.Industry.Actors;
        if (!ReferenceEquals(land, railway.Land))
        {
            land = railway.Land;
            actors.Clear();
            var poses = Enum.GetValues<ActorKind>().Select(_ => new List<Transform3D>()).ToArray();
            foreach (var a in all)
            {
                var at = new Vector3(a.X, (float)land.At(a.X, a.Y).Height, a.Y);
                actors.Add((a.Id, at));
                poses[(int)a.Kind].Add(new(new Basis(Vector3.Up, a.Id * 0.9f), at));
            }
            for (int i = 0; i < poses.Length; i++) TrainModels.Show(nodes[i], poses[i]);
        }
        for (int i = 0; i < all.Length; i++)
        {
            // Far away only the name fits.
            string wants = string.Concat(all[i].Contracts.Select(c => $"\n{c.Resource.ToString().ToLowerInvariant()} {c.Delivered} / {c.Amount} t"));
            Write(actorNames, i, all[i].Kind.Title() + (narrow || all[i].Id == chosen ? wants : ""), actors[i].At + Vector3.Up * 46, all[i].Id == chosen);
        }
        Hide(actorNames, all.Length);
        if (ReferenceEquals(placed, railway.Map)) return;
        placed = railway.Map;
        var platforms = new List<Transform3D>();
        foreach (var station in railway.Stations)
        {
            var (pose, actor) = (railway.PoseAt(station.At), railway.Industry.Find(station.Actor)!);
            // On the side of the actor, unless other track is there.
            double side = Math.Cos(pose.Angle) * (actor.Y - pose.Y) - Math.Sin(pose.Angle) * (actor.X - pose.X) >= 0 ? 5 : -5;
            if (Blocked(side) && !Blocked(-side)) side = -side;
            var spot = pose.Offset(side);
            var at = new Vector3((float)spot.X, railway.HeightMm(station.At) / 1000f, (float)spot.Y);
            platforms.Add(new(new Basis(Vector3.Up, -(float)pose.Angle + (side > 0 ? 0 : Mathf.Pi)), at));
            Write(stationNames, platforms.Count - 1, $"S{station.Id}", at + Vector3.Up * 12, false);

            bool Blocked(double lateral)
            {
                var p = pose.Offset(lateral);
                return railway.Tracks.Any(t => t.Path.Within(p.X, p.Y, 4.5));
            }
        }
        Hide(stationNames, platforms.Count);
        TrainModels.Show(nodes[^1], platforms);
    }

    // The actor whose ground is under a point on the screen, or close to it in wide views.
    public int? Pick(Camera3D camera, Vector2 pixel)
    {
        float metre = GetViewport().GetVisibleRect().Size.Y / camera.Size;
        return actors.Select(a => (a.Id, Away: camera.UnprojectPosition(a.At + Vector3.Up * 8).DistanceTo(pixel)))
            .Where(a => a.Away < Math.Max(26, Industry.Footprint * 0.8f * metre)).OrderBy(a => a.Away).Select(a => (int?)a.Id).FirstOrDefault();
    }

    private static void Hide(List<Label3D> labels, int from) { for (int i = from; i < labels.Count; i++) labels[i].Hide(); }

    private void Write(List<Label3D> labels, int index, string text, Vector3 at, bool chosen)
    {
        if (index == labels.Count)
        {
            labels.Add(new()
            {
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FixedSize = true, PixelSize = 0.0011f, FontSize = 34, LineSpacing = -6,
                OutlineSize = 12, NoDepthTest = true, OutlineModulate = new Color("142638")
            });
            AddChild(labels[index]);
        }
        var label = labels[index];
        if (label.Text != text) label.Text = text;
        (label.Position, label.Modulate, label.FontSize) = (at, chosen ? Chosen : Calm, chosen ? 42 : 34);
        label.Show();
    }
}
