using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;

// Draws freight yards: the crane and the bays for goods, heaps that follow the real stock, and on every track where trains can
// stop a loading floor with a board at each end. Reads the game and holds only pictures.
internal partial class YardModels : Node3D
{
    private const int Site = 0, Slab = 1, Board = 2, Goods = 3;
    // A floor consists of so many slabs, each drawn this long.
    private const int Slabs = 16;
    private const float SlabLength = 5;
    // From so many tonnes on there is one more heap.
    private static readonly int[] Heaps = [1, 60, 200, 450, 800];
    // Goods in the order of their bays, the middle of each bay along the yard, and where its heaps lie from there.
    private static readonly Resource[] Bays = [Resource.Coal, Resource.Iron, Resource.Clay, Resource.Steel, Resource.Bricks, Resource.Lumber, Resource.Food];
    private static readonly float BayWidth = (float)Yard.Length / Bays.Length;
    private static float Bay(Resource r) => (Array.IndexOf(Bays, r) - (Bays.Length - 1) / 2f) * BayWidth;
    private static (float X, float Z)[] Spots(Resource r) => r switch
    {
        Resource.Steel or Resource.Lumber => [(0, -12.5f), (-2.6f, -12.5f), (2.6f, -12.5f), (-4.2f, -8), (4.2f, -8)],
        Resource.Food or Resource.Bricks => [(0, -9.4f), (-2.6f, -9.6f), (2.6f, -9.3f), (-1.4f, -6.6f), (1.6f, -6.5f)],
        _ => [(0, -15.2f), (-2.4f, -10.8f), (2.5f, -11), (0.2f, -7.4f), (0, -12.6f)]
    };
    private static bool Stacked(Resource r) => r is Resource.Steel or Resource.Food or Resource.Lumber or Resource.Bricks;

    private (ArrayMesh Near, ArrayMesh Far)[] meshes;
    private readonly MultiMeshInstance3D[] nodes;
    private bool far;
    private RailMap? placed;
    private int[] heaped = [];

    public YardModels(Palette palette)
    {
        meshes = Draw(palette);
        nodes = [.. meshes.Select(m => TrainModels.Instances(m.Near))];
    }

    public override void _Ready() { foreach (var node in nodes) AddChild(node); }

    public void Wear(Palette palette)
    {
        meshes = Draw(palette);
        Sharpen(far);
    }

    public void Sharpen(bool far)
    {
        this.far = far;
        foreach (var (node, mesh) in nodes.Zip(meshes)) node.Multimesh.Mesh = far ? mesh.Far : mesh.Near;
    }

    public void Display(Railway railway)
    {
        bool moved = !ReferenceEquals(placed, railway.Map);
        int[] now = [.. railway.Yards.SelectMany(y => railway.GoodsAt(y)).Select(t => Heaps.Count(h => t >= h))];
        if (moved || !now.SequenceEqual(heaped)) Stack(railway, now);
        if (!moved) return;
        placed = railway.Map;
        TrainModels.Show(nodes[Site], [.. railway.Yards.Select(Pose)]);

        var slabs = new List<Transform3D>();
        var boards = new List<Transform3D>();
        foreach (var track in railway.Map.YardTracks)
        {
            var places = railway.Map.Along(track, Slabs);
            Vector3[] points = [.. places.Select(p => new Vector3((float)p.Pose.X, p.HeightMm / 1000f, (float)p.Pose.Y))];
            for (int i = 0; i < Slabs; i++)
            {
                var along = points[i + 1] - points[i];
                slabs.Add(new(new Basis(along / SlabLength, Vector3.Up, new Vector3(-along.Z, 0, along.X).Normalized()), (points[i] + points[i + 1]) / 2));
            }
            foreach (int end in new[] { 0, Slabs })
            {
                var beside = places[end].Pose.Offset(3.4);
                boards.Add(new(new Basis(Vector3.Up, -(float)places[end].Pose.Angle), new((float)beside.X, points[end].Y, (float)beside.Y)));
            }
        }
        TrainModels.Show(nodes[Slab], slabs);
        TrainModels.Show(nodes[Board], boards);
    }

    private static Transform3D Pose(Yard y) => new(new Basis(Vector3.Up, -(float)y.Angle), new((float)y.X, y.HeightMm / 1000f, (float)y.Y));

    private void Stack(Railway railway, int[] now)
    {
        heaped = now;
        int kinds = Industry.Resources.Length;
        foreach (var r in Industry.Resources)
        {
            var poses = new List<Transform3D>();
            for (int i = 0; i < railway.Yards.Length; i++)
                foreach (var (x, z) in Spots(r).Take(now[i * kinds + (int)r]))
                    poses.Add(Pose(railway.Yards[i]) * Sketch.At(Bay(r) + x, 0.35f, z, Stacked(r) ? 0 : x));
            TrainModels.Show(nodes[Goods + (int)r], poses);
        }
    }

    // Drawings -------------------------------------------------------------------------------------------------------

    private static (ArrayMesh, ArrayMesh)[] Draw(Palette p) => [DrawSite(p), DrawSlab(p), DrawBoard(p), .. Industry.Resources.Select(DrawHeap)];

    // The track runs along x and the goods lie on the side of negative z.
    private static (ArrayMesh, ArrayMesh) DrawSite(Palette p)
    {
        const float half = Yard.Length / 2, back = Yard.GoodsFrom, front = Yard.GoodsTo, edge = Yard.Edge, beam = 10.4f, crane = 8;
        var s = new Sketch(66) { Wobble = 0.05f, Own = p.Footing };
        s.Box(0, 0.1f, (back + front) / 2, 2 * half, 0.5f, front - back, p.Concrete[1], Stuff.Plaster, 0.14f);
        // Bays between low walls.
        s.Box(0, 1.5f, back + 0.3f, 2 * half, 2.6f, 0.6f, p.Footing, Stuff.Plaster, 0.15f);
        for (float x = -half; x <= half; x += BayWidth) s.Box(Mathf.Clamp(x, 0.3f - half, half - 0.3f), 1.2f, back + 6.5f, 0.6f, 2, 12, p.Footing, Stuff.Plaster, 0.14f);

        // A plank shed keeps food dry. Crates stand in front of it.
        float shed = Bay(Resource.Food);
        s.Box(shed, 2.9f, back + 3.6f, 10, 5, 5.4f, p.Planks[0], Stuff.Wood, 0.15f);
        for (float x = -4.4f; x < 5; x += 1.1f) s.Box(shed + x, 2.8f, back + 6.4f, 0.95f, 4.8f + s.Next(-0.15f, 0.15f), 0.14f, s.Pick(p.Planks), Stuff.Wood, 0.07f, 0.8f);
        s.Box(shed, 2.1f, back + 6.55f, 4, 3.4f, 0.12f, Models.Dark, Stuff.Wood, 0.12f);
        s.Box(Sketch.At(shed, 5.8f, back + 3.9f, tilt: 0.12f), new(10.9f, 0.3f, 7), p.Sheets[2], Stuff.Rust, 0.15f);

        // A crane on its own rails, about twice as high as a wagon. It spans the tracks and the goods.
        foreach (float z in new[] { front, edge })
        {
            s.Box(0, 0.42f, z, 2 * half, 0.22f, 0.3f, Models.Dark, Stuff.Metal, 0.08f);
            s.Box(crane, 1, z, 9, 0.8f, 0.8f, Models.Rust2, Stuff.Rust, 0.13f);
            foreach (int side in new[] { -1, 1 })
            {
                s.Limb(new(crane + side * 4, 1.2f, z), new(crane + side * 1.5f, beam, z), 0.42f, 0.34f, Models.Rust, Stuff.Rust, 5, 0.12f);
                s.Limb(new(crane + side * 3.4f, 3.4f, z), new(crane - side * 2.1f, 7.6f, z), 0.18f, 0.18f, Models.Rust2, Stuff.Rust, 4, 0.08f);
            }
        }
        float from = back + 2, to = edge + 1.5f, middle = (from + to) / 2;
        foreach (int side in new[] { -1, 1 }) s.Box(crane + side * 1.5f, beam + 0.5f, middle, 0.6f, 1.3f, to - from, Models.Rust, Stuff.Rust, 0.15f);
        for (float z = from + 1; z < to; z += 4) s.Box(crane, beam + 0.9f, z, 2.6f, 0.25f, 0.3f, Models.Rust2, Stuff.Rust, 0.08f);
        s.Box(crane, beam + 1.6f, -10, 3.8f, 1, 2.4f, p.Sheets[0], Stuff.Metal, 0.13f);
        s.Limb(new(crane, beam + 1.2f, -10), new(crane, 5.8f, -10), 0.1f, 0.1f, Models.Dark, Stuff.Metal, 4, 0.06f);
        s.Box(crane, 5.3f, -10, 1.7f, 1.1f, 2.2f, Models.Dark, Stuff.Metal, 0.12f);
        s.Box(crane + 3, beam - 1.1f, front, 2.2f, 2.2f, 2.4f, p.Sheets[2], Stuff.Rust, 0.13f);
        s.Box(crane + 4.12f, beam - 0.9f, front, 0.06f, 0.9f, 1.6f, Models.Glow, Stuff.Glow);

        // Kerbs mark both short ends and the far side.
        s.Box(0, 0.15f, edge + 0.7f, 2 * half, 0.4f, 0.5f, p.Footing, Stuff.Plaster, 0.1f);
        return s.Both(true);
    }

    // Concrete between and beside the rails, level with them. From far away one pale band that covers the rails.
    private static (ArrayMesh, ArrayMesh) DrawSlab(Palette p)
    {
        var s = new Sketch(67) { Wobble = 0.01f, Own = p.Concrete[1] };
        s.Box(0, 0.26f, 0, SlabLength, 0.52f, 1.5f, p.Concrete[2], Stuff.Plaster, 0.08f);
        foreach (int side in new[] { -1, 1 }) s.Box(0, 0.26f, side * 2.25f, SlabLength - 0.06f, 0.52f, 2.1f, p.Concrete[side < 0 ? 2 : 3], Stuff.Plaster, 0.1f);
        var band = new Sketch(68) { Wobble = 0, Own = p.Concrete[1] };
        band.Box(0, 0.32f, 0, SlabLength + 0.02f, 0.64f, 7.6f, p.Footing, Stuff.Plain, inked: 0);
        return (s.Both(true).Near, band.Both(true).Far);
    }

    // Shows drivers where the front of the train stops. Its face looks along the track.
    private static (ArrayMesh, ArrayMesh) DrawBoard(Palette p)
    {
        var s = new Sketch(69) { Wobble = 0.02f, Own = p.Footing };
        s.Box(0, 0.2f, 0, 0.8f, 0.5f, 0.8f, p.Footing, Stuff.Plaster, 0.09f);
        s.Limb(new(0, 0.3f, 0), new(0, 4, 0), 0.14f, 0.12f, Models.Dark, Stuff.Metal, 5, 0.08f);
        for (int i = 0; i < 4; i++) s.Box(0, 3.3f, -0.75f + i * 0.5f, 0.24f, 1.4f, 0.5f, i % 2 == 0 ? Models.Dark : Models.Cream, Stuff.Metal, 0.09f);
        return s.Both(true);
    }

    private static (ArrayMesh, ArrayMesh) DrawHeap(Resource r)
    {
        var s = new Sketch(80 + (int)r) { Wobble = Stacked(r) ? 0.03f : 0.2f };
        switch (r)
        {
            case Resource.Steel:
                // Beams across the yard, so that the crane can lift them onto a wagon.
                for (int i = 0; i < 9; i++) s.Box(Sketch.At((i % 3 - 1) * 0.8f, 0.3f + i / 3 * 0.5f, s.Next(-0.3f, 0.3f)), new(0.66f, 0.42f, 9), i % 2 == 0 ? "8fa0a8" : "7a8b95", Stuff.Metal, 0.09f);
                break;
            case Resource.Lumber:
                // Boards with gaps between the layers.
                for (int i = 0; i < 12; i++) s.Box(Sketch.At((i % 4 - 1.5f) * 0.62f, 0.25f + i / 4 * 0.42f, s.Next(-0.25f, 0.25f)), new(0.54f, 0.3f, 7), s.Pick("b8875a", "c9a06c", "a87a50"), Stuff.Wood, 0.08f);
                break;
            case Resource.Bricks:
                foreach (var (x, y, z) in new[] { (0f, 0.75f, 0f), (0.05f, 0.75f, 2f), (-0.05f, 2.2f, 0.9f) })
                {
                    s.Box(Sketch.At(x, y, z), new(2, 1.3f, 1.7f), s.Pick("a85c4c", "b5674f", "96503f"), Stuff.Brick, 0.1f);
                    s.Box(x, y - 0.7f, z, 2.1f, 0.14f, 1.8f, "9c7d66", Stuff.Wood, 0.06f);
                }
                break;
            case Resource.Food:
                foreach (var (x, y, z) in new[] { (0f, 0.95f, 0f), (0.1f, 0.95f, 2.1f), (-0.1f, 2.75f, 0.5f) })
                    s.Box(Sketch.At(x, y, z, s.Next(-0.1f, 0.1f)), new(2.1f, 1.8f, 1.9f), s.Pick("b8987a", "c9ab88", "9c7d66"), Stuff.Wood, 0.12f);
                break;
            default:
                string color = Models.Heap(r);
                s.Tube(Sketch.At(0, 0.6f, 0), 3, 2.1f, 1.2f, color, Stuff.Plain, 9, 0.13f);
                s.Tube(Sketch.At(0.2f, 1.75f, 0), 2.1f, 0.5f, 1.2f, color, Stuff.Plain, 8, 0.12f);
                break;
        }
        return s.Both(true);
    }
}
