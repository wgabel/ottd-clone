using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;
using Transport.World;

// Draws Rifts: their torn ground, their own weather, a ring of shards above each mouth of the portal, and their names.
// Reads the game and holds only pictures.
internal partial class RiftModels : Node3D
{
    // What the player wants to see. The rules never change with it.
    private static readonly string[] Shows = ["ground and weather", "ground only", "names only"];
    private int shows;
    public string Shown => Shows[shows];
    public void Next() { shows = (shows + 1) % Shows.Length; painted = ""; }

    private const int Bits = 260;
    // Weather needs no more than this height of the view, and fades out before.
    private const float Widest = 520, Tall = 70;
    private readonly MultiMeshInstance3D weather;
    private readonly MultiMeshInstance3D shards;
    private readonly List<Label3D> names = [];
    private Palette palette;
    private Railway? railway;
    private Relief? land;
    private string painted = "";
    private float zoom, time;

    public RiftModels(Palette palette)
    {
        this.palette = palette;
        shards = TrainModels.Instances(DrawShards(palette).Near);
        weather = new()
        {
            Multimesh = new() { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = new BoxMesh { Size = Vector3.One }, InstanceCount = Bits, VisibleInstanceCount = 0 },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // The box of all bits would be wrong as soon as the view moves.
            CustomAabb = new(Vector3.One * -100000, Vector3.One * 200000),
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha
            }
        };
    }

    public override void _Ready() { AddChild(weather); AddChild(shards); }

    public void Wear(Palette palette)
    {
        this.palette = palette;
        shards.Multimesh.Mesh = DrawShards(palette).Near;
    }

    public void Zoom(float metres) => zoom = metres;

    // Torn plates that hang in a ring over the place where track goes through. Trains pass below.
    private static (ArrayMesh Near, ArrayMesh Far) DrawShards(Palette p)
    {
        var s = new Sketch(97) { Wobble = 0.1f, Own = p.Footing };
        for (int i = 0; i < 11; i++)
        {
            float a = i * Mathf.Tau / 11, r = s.Next(9, 11);
            s.Box(Sketch.At(MathF.Cos(a) * r, 11 + s.Next(-1, 1.6f), MathF.Sin(a) * r, -a + s.Next(-0.3f, 0.3f), s.Next(-0.4f, 0.4f), s.Next(-0.4f, 0.4f)), new(s.Next(1.2f, 2.4f), s.Next(0.5f, 1.1f), s.Next(2.6f, 4.6f)), i % 3 == 0 ? p.Basalt[1] : p.Basalt[0], Stuff.Plaster, 0.16f);
        }
        return s.Both(true);
    }

    private Vector3 On(double x, double y) => new((float)x, (float)railway!.Land.At(x, y).Height, (float)y);

    public void Display(Railway railway, int? chosen, int? cell)
    {
        this.railway = railway;
        // Only what the ground shows.
        string wanted = $"{shows} {string.Join(',', railway.Rifts.Select(r => $"{r.Id}{r.Cell}{railway.StageOf(r) == RiftStage.Controlled}"))}";
        if (wanted != painted || !ReferenceEquals(land, railway.Land))
        {
            (painted, land) = (wanted, railway.Land);
            Paint(railway);
            TrainModels.Show(shards, [.. railway.Rifts.Where(r => r.Kind == RiftKind.Twin).Select(railway.MiddleOf).Select(m => new Transform3D(Basis.Identity, On(m.X, m.Y)))]);
        }
        int shown = 0;
        bool near = zoom < 900;
        foreach (var rift in railway.Rifts)
        {
            var middle = railway.MiddleOf(rift);
            var stage = railway.StageOf(rift);
            Write(shown++, rift.Kind.Title() + (!near ? "" : stage == RiftStage.Controlled ? $"\n{rift.Kind.Gain()}" : $"{(stage == RiftStage.Empty ? "\nNo supplies left" : "")}\n{rift.Kind.Harm()}"), On(middle.X, middle.Y) + Vector3.Up * 24, rift.Id == chosen);
            if (near && rift.Station == null) Write(shown++, "Place for a station", On(rift.StationX, rift.StationY) + Vector3.Up * 6, rift.Id == chosen);
        }
        if (railway.Industry.WandererNext is var (x, y)) Write(shown++, $"The Wanderer comes in {railway.Industry.WandererLeavesIn / (double)Industry.TicksPerDay:0.0} days", On(x, y) + Vector3.Up * 12, false);
        // Where the player can build a place.
        for (int i = 0; i < railway.Cells.All.Length && near; i++)
        {
            var (cx, cy, empty) = (railway.Cells.All[i].SpotX, railway.Cells.All[i].SpotY, railway.Cells.All[i].Empty);
            if (!empty || railway.Rifts.Any(r => r.Cell == i) || railway.Industry.Actors.Any(a => (a.X, a.Y) == (cx, cy))) continue;
            Write(shown++, "Empty cell", On(cx, cy) + Vector3.Up * 6, i == cell);
        }
        for (int i = shown; i < names.Count; i++) names[i].Hide();
    }

    private void Paint(Railway railway)
    {
        var rifts = shows == 2 ? [] : railway.Rifts.Take(Ink.MostRifts).ToArray();
        var sides = new List<Vector3>();
        var spots = new List<Vector4>();
        foreach (var rift in rifts)
        {
            var (mx, my) = (railway.MiddleOf(rift).X, railway.MiddleOf(rift).Y);
            var corners = railway.Cells.Outline(rift.Cell);
            spots.Add(new(mx, my, (float)corners.Max(c => double.Hypot(c.X - mx, c.Y - my)), (int)rift.Kind + (railway.StageOf(rift) == RiftStage.Controlled ? 10 : 0)));
            var own = new List<Vector3>();
            for (int i = 0; i < corners.Length; i++)
            {
                var (a, b) = (corners[i], corners[(i + 1) % corners.Length]);
                double dx = b.X - a.X, dy = b.Y - a.Y, length = double.Hypot(dx, dy);
                if (length < 0.01) continue;
                // Corners run around the middle, so one side of every line leads out.
                double nx = dy / length, ny = -dx / length, far = (a.X - mx) * nx + (a.Y - my) * ny;
                own.Add(far < 0 ? new((float)-nx, (float)-ny, (float)-far) : new((float)nx, (float)ny, (float)far));
            }
            // The closest sides cut off the most.
            sides.AddRange(own.OrderBy(s => s.Z).Take(Ink.RiftSides).Concat(Enumerable.Repeat(new Vector3(0, 0, 1e5f), Math.Max(0, Ink.RiftSides - own.Count))));
        }
        Ink.Rifts([.. spots], [.. sides]);
        RegionLines.Display(railway.Cells, rifts.Select(r => r.Cell).ToHashSet());
    }

    private void Write(int index, string text, Vector3 at, bool chosen)
    {
        if (index == names.Count) { names.Add(Places.Sign()); AddChild(names[index]); }
        var label = names[index];
        if (label.Text != text) label.Text = text;
        (label.Position, label.Modulate, label.FontSize) = (at, chosen ? Colors.White : new Color("d9cdf2"), chosen ? 40 : 32);
        label.Show();
    }

    // Weather of the Rift in the middle of the picture, or of the one closest to it. Like wind it ignores pause and the speed
    // of the game. Every bit has a fixed place in the world to which its own movement is added.
    public void Blow(float seconds, Vector3 focus)
    {
        time = (time + seconds) % 10000;
        var bits = weather.Multimesh;
        if (railway == null || railway.Rifts.IsEmpty || shows != 0 || zoom > Widest) { bits.VisibleInstanceCount = 0; return; }
        var rift = railway.RiftAt(focus.X, focus.Z) ?? railway.Rifts.MinBy(r => railway.MiddleOf(r) is var m ? double.Hypot(m.X - focus.X, m.Y - focus.Z) : 0)!;
        float wide = Math.Clamp(zoom * 2.2f, 90, 900), size = zoom / 150 * (1 - Mathf.SmoothStep(Widest * 0.7f, Widest, zoom));
        size = Math.Clamp(size, 0, 1.6f);
        float ground = (float)railway.Land.At(focus.X, focus.Z).Height;
        string color = rift.Kind switch { RiftKind.Swift => palette.Ash[1], RiftKind.Changing => palette.Petals[2], RiftKind.Leaden => palette.Ash[0], RiftKind.Silent => palette.Ash[1], _ => palette.Ripple };
        var tint = new Color(color, 0.8f);
        int shown = 0;
        for (int i = 0; i < Bits; i++)
        {
            float u = Part(i, 0.754877f), v = Part(i, 0.569840f), w = Part(i, 0.381966f), own = Part(i, 0.236068f);
            // Metres per second.
            var speed = rift.Kind switch
            {
                RiftKind.Swift => new Vector3(56 + 30 * own, 0, 16), RiftKind.Changing => new(0, 3 + 4 * own, 0), RiftKind.Leaden => new(1, -5 - 3 * own, 0.4f),
                RiftKind.Silent => Vector3.Zero, _ => new(0, 1.5f + own, 0)
            };
            float x = Within(u * wide + speed.X * time, focus.X, wide), z = Within(v * wide + speed.Z * time, focus.Z, wide), y = Mathf.PosMod(w * Tall + speed.Y * time, Tall);
            // Slow circles in Twin Rifts, and a tremble where matter changes.
            if (rift.Kind == RiftKind.Twin) (x, z) = (x + 5 * MathF.Cos(time * 0.7f + own * 6), z + 5 * MathF.Sin(time * 0.7f + own * 6));
            if (rift.Kind == RiftKind.Changing) x += MathF.Sin(time * 3 + own * 6) * 1.5f;
            if (railway.RiftAt(x, z) != rift) continue;
            var stretch = rift.Kind switch { RiftKind.Swift => new Vector3(11, 0.16f, 0.16f), RiftKind.Leaden => new(0.7f, 0.25f, 0.7f), RiftKind.Silent => new(0.5f, 0.5f, 0.12f), _ => new(0.5f, 0.5f, 0.5f) };
            var turn = rift.Kind == RiftKind.Swift ? new Basis(Vector3.Up, -MathF.Atan2(speed.Z, speed.X)) : new Basis(new Vector3(0.3f, 1, 0.2f).Normalized(), own * 6 + (rift.Kind == RiftKind.Silent ? 0 : time * (0.4f + own)));
            bits.SetInstanceTransform(shown, new(turn * Basis.FromScale(stretch * size), new(x, ground + 1 + y, z)));
            bits.SetInstanceColor(shown++, tint);
        }
        bits.VisibleInstanceCount = shown;

        static float Part(int i, float step) => (i * step + step) % 1;
        // Moves a place by whole widths until it lies around the middle.
        static float Within(float place, float middle, float wide) => middle + Mathf.PosMod(place - middle, wide) - wide / 2;
    }
}
