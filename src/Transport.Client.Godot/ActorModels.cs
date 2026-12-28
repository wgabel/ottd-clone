using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Presentation;
using Transport.Simulation;

// The drawings of actors. Each kind has one landmark that no other has, and a crowd of small sheds and gear around it.
// Everything stands within 41 m of the middle, because track may pass at 45 m. The ground below is in ActorGround.cs.
// Outskirts.cs in Transport.Presentation decides which buildings stand farther out, and Outskirt draws them.
internal sealed class ActorModels
{
    private const string Dark = Models.Dark, Glow = Models.Glow, Hot = "ff9c40", Molten = "e8803a", Straw = "d9b25a", Straw2 = "c79c48", Slag = "3f3740", Coal = "2f2d38", Ore = "8a4e38";

    // The houses of a city in the order in which they are built. The first four are there from the start.
    private static readonly (float X, float Z, float W, float H, float D)[] Houses =
    [
        (-22, -14, 14, 30, 12), (24, 3, 14, 24, 13), (-10, 24, 18, 14, 11), (-4, -22, 16, 20, 11), (-25, 6, 12, 16, 14), (16, -18, 12, 36, 12), (13, 23, 13, 28, 12),
        (-10.5f, -9, 7, 12, 9), (11, 10, 8, 15, 8), (-12, 9, 8, 20, 10), (10, -5, 7, 11, 9), (27, -13, 8, 17, 8), (1.5f, 14, 8, 10, 6), (26, 16, 8, 21, 8)
    ];
    // After this many steps a city looks the same.
    public const int CityLooks = 10;
    private static int Homes(int size) => 4 + Math.Min(size, CityLooks);

    // Fields, also painted on the ground.
    public static readonly Rect2 Wheat = new(-11, 5, 38, 22), Greens = new(-33, 6, 17, 17), OwnWheat = new(-15, 14, 21, 14), OwnGreens = new(10, 14, 16, 13);

    // The tops of chimneys that smoke. Works always make a little. A city has one more every other step.
    public static IEnumerable<Vector3> Chimneys(ActorKind kind, int size) => kind switch
    {
        ActorKind.City => Houses.Take((Math.Min(size, CityLooks) + 1) / 2).Select(h => new Vector3(h.X + h.W * 0.2f, h.H + 4.2f, h.Z - h.D * 0.15f)),
        ActorKind.CoalMine => [new(29, 23.5f, -21)],
        ActorKind.IronMine => [new(-30, 21.5f, -9)],
        ActorKind.Steelworks => [new(-33, 39.5f, -12), new(-33.5f, 33.5f, -1)],
        ActorKind.Farm => [new(15.6f, 11.8f, -14)],
        ActorKind.Homestead => [new(17.4f, 25.6f, -17.5f)],
        ActorKind.OilWell => [new(24, 19.5f, -20)],
        ActorKind.EngineWorks => [new(-27, 31.5f, -20), new(-18, 27.5f, -22)],
        ActorKind.Wanderer => [new(-7, 25, 2)],
        _ => []
    };

    private readonly Palette p;
    private readonly Sketch s;

    private ActorModels(Palette palette, int seed) => (p, s) = (palette, new(seed) { Wobble = 0.12f, Own = palette.Footing });

    public static (ArrayMesh Near, ArrayMesh Far) Draw(Palette palette, ActorKind kind, int size = 0)
    {
        var m = new ActorModels(palette, 60 + (int)kind);
        switch (kind)
        {
            case ActorKind.CoalMine: m.CoalMine(); break;
            case ActorKind.IronMine: m.IronMine(); break;
            case ActorKind.Steelworks: m.Steelworks(); break;
            case ActorKind.City: m.City(size); break;
            case ActorKind.Farm: m.Farm(); break;
            case ActorKind.Homestead: m.Homestead(); break;
            case ActorKind.ScrapPile: m.ScrapPile(); break;
            case ActorKind.OilWell: m.OilWell(); break;
            case ActorKind.EngineWorks: m.EngineWorks(); break;
            case ActorKind.SwiftStation: m.SwiftStation(); break;
            case ActorKind.ChangingStation: m.ChangingStation(); break;
            case ActorKind.LeadenStation: m.LeadenStation(); break;
            case ActorKind.TitanWreck: m.TitanWreck(); break;
            case ActorKind.PortalStation: m.PortalStation(); break;
            case ActorKind.Wanderer: m.Wanderer(); break;
            default: m.Wreck(); break;
        }
        return m.s.Both(true);
    }

    // Places ----------------------------------------------------------------------------------------------------------

    // A deep pit with terraces, and a tall leaning headframe with two wheels at its edge.
    private void CoalMine()
    {
        // The ground is flat, so a bank around the pit gives it depth.
        Rings(-11, -4, 13, [(22, -0.2f, p.Earth[1]), (18.2f, 4.6f, p.Earth[0]), (16.4f, 4.9f, p.Earth[0]), (15.2f, 3.1f, Coal), (12.6f, 2.9f, Coal), (11.4f, 1.6f, Coal), (8.6f, 1.4f, Coal), (7.4f, 0.35f, "24222b")]);
        for (int i = 0; i < 22; i++)
        {
            float a = s.Next(0, Mathf.Tau), r = s.Next(0, 6.5f);
            Lump(-11 + MathF.Cos(a) * r, 0.5f, -4 + MathF.Sin(a) * r, s.Next(0.5f, 1.4f), Coal);
        }
        // Ladders and a small crane at the edge.
        Beam(new(-20, 5, 6), new(-14.5f, 0.6f, 0.5f), 0.7f, p.Planks[0]);
        Beam(new(-27, 4.5f, -10), new(-25, 13, -9), 0.5f, p.Planks[1]);
        Beam(new(-25, 13, -9), new(-17, 11, -6.5f), 0.4f, p.Planks[1]);
        s.Stroke(new(-17, 11, -6.5f), new(-17, 3, -6.5f), 0.16f, 3);

        Headframe(17, -8, 31, p.Sheets[2], new(30, 8, -10));
        Gable(30, -10, 1.5f, 13, 9, 7, p.Brick, Stuff.Brick, 0.55f, 2);
        // The belt from the tower to the heaps.
        Bridge(new(15, 13, -10), new(-1, 8.5f, -29), 2.6f);
        Heap(-3, -30, 9.5f, 7.5f, Coal);
        Heap(-15, -30, 7, 4.6f, Coal);
        Heap(8, -32, 6, 3.6f, Coal);
        // Long sheds around the edge of the pit.
        Gable(14, 12, -0.25f, 21, 8, 5.5f, p.Brick, Stuff.Brick, 0.55f, 2, 3);
        Gable(-9, 27, 0.08f, 22, 7.5f, 5, p.Planks[0], Stuff.Wood, 0.6f, 1, 2);
        Gable(31, 6, 1.35f, 12, 7.5f, 5, p.Footing, Stuff.Plaster, 0.55f, 1);
        Gable(19, -28, 0.3f, 10, 7, 4.6f, p.Planks[0], Stuff.Wood, 0.6f, 1);
        Stack(29, -21, 22, 1.7f);
        Shacks((-31, 15, 0.7f), (-26, 21, 0.3f), (10, 31, 0.1f), (17, 28, -0.4f), (24, 24, -0.8f), (36, -1, 1.5f), (-32, -19, 2.3f), (-37, 7, 1.2f), (5, 23, 0.2f));
        for (int i = 0; i < 4; i++) Cart(new(-6 + i * 3.4f, 0, 15.4f - i * 0.6f), -0.16f, Coal);
        Clutter((4, 17, 4), (26, 15, 5), (24, -20, 4), (-30, 10, 3));
        Wires((-19, 21, 9), (2, 22, 9.5f), (22, 18, 9), (34, 13, 9));
        Boulders(12, p.Rock);
    }

    // A mill that steps down like a staircase below a squat tower of timber, among red heaps.
    private void IronMine()
    {
        // The tower stands on four spread legs with a hut on top.
        Lattice(11, -12, 7.5f, 3.6f, 19, 4, p.Planks[1], 0.55f);
        s.Box(11, 19.4f, -12, 9.5f, 0.8f, 9.5f, p.Planks[0], Stuff.Wood, 0.16f);
        s.Within(Sketch.At(0, 19.6f, 0), () => Gable(11, -12, 0, 8, 7, 4, p.Planks[0], Stuff.Wood, 0.7f, 1, 0, false));
        Wheel(new(11, 26.5f, -7), 0, 2.8f);
        s.Stroke(new(11, 27, -5), new(24, 5, -24), 0.18f, 3);
        Bridge(new(8, 17, -12), new(-9, 17.5f, -13), 3);
        // Four floors of the mill.
        for (int i = 0; i < 4; i++)
        {
            float high = 16 - i * 3.9f, z = -14 + i * 7.4f;
            s.Box(-15, high / 2, z, 17 - i * 0.8f, high, 7.6f, i % 2 == 0 ? p.Planks[0] : p.Planks[2], Stuff.Wood, 0.2f);
            s.Box(-15, 0.5f, z, 18 - i * 0.8f, 2, 8.4f, p.Footing, Stuff.Plaster, 0.16f);
            Roof(Sketch.At(-15, high + 1.2f, z + 0.3f, tilt: 0.27f), 18.4f - i * 0.8f, 8.8f, 2.6f);
            for (int j = 0; j < 4; j++) Window(new(-20.4f + j * 3.6f, high - 2, z + 3.85f), 0, s.Chance(0.35));
            foreach (int side in new[] { -1, 1 }) for (int j = 0; j < 2 && high > 6; j++) Window(new(-15 + side * (8.6f - i * 0.4f), high * 0.55f, z - 1.8f + j * 3.4f), side * Mathf.Pi / 2, s.Chance(0.2));
        }
        // Ore slides out at the foot of the mill.
        Bridge(new(-16, 5, 11), new(-24, 6.5f, 20), 1.8f);
        Heap(-25, 21, 9, 6, Ore);
        Heap(-11, 28, 9.5f, 6.8f, Ore);
        Heap(-30, 7, 6.5f, 4, Ore);
        Heap(2, 31, 6, 3.4f, Ore);
        // Hoppers that fill wagons.
        for (int i = 0; i < 3; i++) Hopper(20 + i * 7.2f, 9 + i * 0.5f, p.Sheets[i == 1 ? 2 : 0]);
        Bridge(new(13, 11, -8), new(27, 18, 9), 2.2f);
        Stack(-30, -9, 20, 1.6f);
        Gable(26, -24, 0.75f, 13, 8, 5, p.Brick, Stuff.Brick, 0.55f, 1);
        Gable(5, 17, -0.1f, 13, 7, 4.4f, p.Planks[0], Stuff.Wood, 0.6f, 1);
        Shacks((-12, -29, 0.1f), (-3, -31, -0.2f), (6, -31, 0.2f), (34, -11, 1.4f), (33, 21, -0.7f), (24, 28, -0.4f), (-26, -23, 0.7f), (15, 32, 0));
        for (int i = 0; i < 4; i++) Cart(new(-9 + i * 3.4f, 0, 21 - i * 0.2f), 0.05f, Ore);
        Clutter((16, 22, 5), (28, -10, 4), (-3, -22, 4));
        Wires((-26, -16, 9), (-6, -26, 9), (17, -29, 9), (34, -18, 9));
        Boulders(12, p.Rock);
    }

    // Two furnaces like bells, thick pipes on broken trestles, and slag that runs out over the land.
    private void Steelworks()
    {
        foreach (var (x, z, h) in new[] { (-17f, -13f, 35f), (1f, -15f, 38f) }) Furnace(x, z, h);
        // Pipes from both tops meet and come down to the stoves.
        Pipe(1.5f, p.Sheets[2], new(-17, 37, -13), new(-17, 41, -15), new(-8, 42.5f, -17), new(1, 41, -16));
        Pipe(1.7f, p.Sheets[2], new(-8, 42, -17), new(10, 33, -23), new(18, 15, -25));
        s.Tube(Sketch.At(18, 10, -25), 2.4f, 4, 6, p.Sheets[1], Stuff.Rust, 12, 0.18f);
        s.Tube(Sketch.At(18, 15, -25), 4, 4, 5, p.Sheets[2], Stuff.Rust, 12, 0.18f);
        for (int i = 0; i < 3; i++) Beam(new(18 + MathF.Cos(i * 2.1f) * 3.6f, 0, -25 + MathF.Sin(i * 2.1f) * 3.6f), new(18 + MathF.Cos(i * 2.1f) * 3.4f, 13, -25 + MathF.Sin(i * 2.1f) * 3.4f), 0.6f, p.Planks[1]);
        for (int i = 0; i < 3; i++) Stove(16 + i * 7.6f, -12 + i * 2.2f, 21 - i * 1.5f);
        Pipe(1.1f, p.Sheets[0], new(6, 7, -10), new(12, 7, -4), new(24, 7, -2), new(33, 7, 0));
        // A line of trestles where the pipe is gone.
        Pipe(1.3f, p.Sheets[2], new(-22, 12, -22), new(-14, 12, -30), new(2, 12, -34), new(12, 12, -33));
        foreach (var (x, z, whole) in new[] { (-14f, -30f, true), (2, -34, true), (11, -33, true), (20, -33, false), (29, -26, false) }) Trestle(x, z, whole);
        // The slanting bridge that feeds the furnaces.
        Bridge(new(19, 3, 21), new(-6, 37, -13), 3.4f);
        for (int i = 1; i < 4; i++) Lattice(19 - i * 6.2f, 21 - i * 8.4f, 1.8f, 1.5f, 1 + i * 8.4f, 1 + i, p.Planks[1], 0.32f);
        // Casting sheds in front of the furnaces.
        Gable(-27, -14, 1.5f, 13, 7, 6, p.Planks[0], Stuff.Wood, 0.6f, 1);
        Gable(-8, -4.5f, 0.05f, 9, 6, 6, p.Brick, Stuff.Brick, 0.6f, 1);
        // The hall with a toothed roof.
        s.Box(22, 4.6f, 11, 25, 9.2f, 12, p.Brick, Stuff.Brick, 0.2f);
        s.Box(22, 0.5f, 11, 26, 2, 13, p.Footing, Stuff.Plaster, 0.16f);
        for (int i = 0; i < 5; i++)
        {
            float x = 12 + i * 5;
            s.Within(Sketch.At(x, 10.3f, 11, Mathf.Pi / 2), () => Roof(Sketch.At(0, 0, 0, tilt: 0.42f), 13, 5.6f, 2.6f));
            s.Box(x - 2.4f, 10, 11, 0.4f, 2.4f, 11.6f, i % 2 == 0 ? Glow : Dark, i % 2 == 0 ? Stuff.Glow : Stuff.Glass, 0.12f);
            Window(new(x, 5, 17.1f), 0, i is 1 or 3, 2.6f, 4);
        }
        Stack(-33, -12, 38, 2.4f);
        Stack(-33.5f, -1, 32, 2.2f);
        // Slag cools black. It still glows close to the furnaces.
        Slagfall([new(-17, 1.4f, -5), new(-18, 1.3f, 4), new(-23, 1.2f, 13), new(-26, 1.1f, 22), new(-31, 0.7f, 27)], 4.2f, 3);
        Slagfall([new(-14, 1.6f, -4), new(-13, 1.5f, 5), new(-15, 1.4f, 15), new(-14, 1.2f, 25), new(-18, 1, 34), new(-17, 0.6f, 38)], 4.6f, 4);
        Slagfall([new(0, 1.5f, -6), new(-5, 1.4f, 4), new(-7, 1.3f, 14), new(-4, 1.1f, 23), new(-5, 0.6f, 31)], 3.8f, 3);
        Shacks((-36, 9, 1.4f), (-35, 16, 1.1f), (6, 27, -0.2f), (13, 28, 0.2f), (20, 27, 0), (27, 25, -0.4f), (6, 35, 0.1f), (13, 36, -0.2f), (38, 4, 1.5f), (36, -13, 1.8f), (-26, -25, 0.6f), (-20, -32, 0.4f));
        Clutter((8, 20, 5), (30, -8, 5), (10, -26, 3));
        Boulders(9, p.Rock);
    }

    // Fields in fences, a big barn and a wind pump.
    private void Farm()
    {
        Barn(-6, -11, 21, 13, 7);
        Gable(15, -13, 0.12f, 11, 8, 5, p.Footing, Stuff.Plaster, 0.75f, 1);
        s.Box(15.6f, 9.8f, -14, 1.4f, 3.6f, 1.4f, p.Brick, Stuff.Brick, 0.14f);
        Gable(-25, -8, 1.4f, 12, 7, 4.4f, p.Planks[0], Stuff.Wood, 0.6f, 1);
        Silo(-19, -24, 17);
        Silo(-11.5f, -26, 14);
        Pump(28, -9, 21);
        Field(Wheat, false);
        Field(Greens, true);
        foreach (var (x, z) in new[] { (5f, -1.5f), (7.6f, -2.2f), (31, 9), (32, 13) })
        {
            s.Tube(Sketch.At(x, 1, z, 0.3f), 1.5f, 1.4f, 2, Straw2, Stuff.Leaf, 9, 0.12f);
            s.Tube(Sketch.At(x, 2.5f, z, 0.3f), 1.5f, 0.2f, 1.2f, Straw, Stuff.Leaf, 9, 0.12f);
        }
        Shacks((3, -27, 0.1f), (10, -29, -0.2f), (-33, -17, 1.1f), (24, -23, -0.6f));
        // A cart that waits in the yard.
        s.Box(Sketch.At(-18, 1.6f, 1.6f, 0.2f, 0, 0.1f), new(4.4f, 0.9f, 2.2f), p.Planks[2], Stuff.Wood, 0.12f);
        foreach (float x in new[] { -19.4f, -16.6f }) Wheel(new(x, 1, 2.8f), 0.2f, 1);
        Clutter((6, -20, 4), (22, -16, 3), (-20, -16, 3));
        Fence((-36, 0), (-30, -26), (-14, -34), (12, -36));
        Snags((33, -20, 9), (-37, -8, 8), (35, 0, 7));
        Boulders(8, p.Rock);
    }

    // Where the player lives: the shack of an inventor who added a room whenever something needed one, a scrap yard at its left
    // side and a few plots with food in front.
    private void Homestead()
    {
        InventorShack();

        // The scrap yard, with a small crane. It is about half as large as a scrap pile on the map.
        foreach (var (x, z, r) in new[] { (-24f, -17f, 8f), (-13, -23, 5), (-30, -4, 5) })
        {
            Heap(x, z, r, r * 0.55f, Models.Rust2);
            for (int i = 0; i < r * 4; i++)
            {
                float a = s.Next(0, Mathf.Tau), far = s.Next(0, 1);
                Models.Junk(s, x + MathF.Cos(a) * far * r, r * 0.55f * (1 - far * 0.92f) + 0.3f, z + MathF.Sin(a) * far * r, s.Next(1.2f, 3));
            }
            Beam(new(x - r * 0.4f, 1, z), new(x + r * 0.5f, r * 0.9f, z + r * 0.3f), 0.35f, p.Sheets[2]);
        }
        Lattice(-13, -11, 1.8f, 1.1f, 10, 3, p.Sheets[2], 0.32f);
        s.Box(-13, 11, -11, 3.2f, 2.2f, 2.8f, p.Sheets[0], Stuff.Rust, 0.16f);
        Window(new(-13, 11.2f, -9.6f), 0, true, 1.8f, 1.1f);
        foreach (int side in new[] { -1, 1 }) Beam(new(-13, 11.6f, -11 + side * 0.7f), new(-25, 16, -14 + side * 0.3f), 0.32f, p.Sheets[2]);
        s.Stroke(new(-25, 16, -14), new(-25, 9.4f, -14), 0.16f, 3);
        Models.Junk(s, -25, 8.6f, -14, 2.6f);
        foreach (var (x, z, turn) in new[] { (-20f, -2f, 0.5f), (-13, 1, -0.2f), (-34, 6, 1.2f) }) Hulk(x, z, turn);
        for (int i = 0; i < 9; i++)
        {
            float a = 3.1f + i * 0.145f, r = 36 + MathF.Sin(i * 1.7f);
            s.Sheet(Sketch.At(MathF.Cos(a) * r, 1.6f, MathF.Sin(a) * r, -a - Mathf.Pi / 2 + s.Next(-0.1f, 0.1f), s.Next(-0.1f, 0.1f), s.Next(-0.09f, 0.09f)), 4.8f, s.Next(2.8f, 3.8f), s.Pick(p.Sheets), 0.3f);
        }

        // Coal and steel for the workshop.
        Heap(32, 5, 4.4f, 2.8f, Coal);
        for (int row = 0; row < 3; row++)
            for (int i = 0; i < 4 - row; i++) s.Box(34 + (i - (3 - row) / 2f) * 1.5f, 0.6f + row * 0.9f, -7, 1.2f, 0.75f, 9, p.Sheets[1], Stuff.Metal, 0.12f);

        Field(OwnWheat, false);
        Field(OwnGreens, true);
        Pump(31, 16, 12);
        Shacks((-22, 20, 0.5f), (-2, -31, 0.1f));
        Clutter((1, -3, 4), (22, -3, 3), (-4, -14, 4));
        Fence((14, -34), (26, -28), (36, -16));
        Snags((22, -32, 8), (-34, 16, 7));
        Boulders(5, p.Rock);
    }

    private void InventorShack()
    {
        // The workshop and the room on its roof, which leans a little.
        Gable(9, -15, -0.05f, 20, 12, 7, p.Planks[0], Stuff.Wood, 0.55f, 3);
        s.Within(Sketch.At(4.5f, 8.2f, -15, 0.14f, roll: 0.05f), () => Gable(0, 0, 0, 9, 8, 6, p.Sheets[0], Stuff.Rust, 0.7f, 2, grounded: false));
        // A round window as large as a door, below the roof of that room.
        s.Tube(Sketch.At(-0.4f, 11.8f, -14.2f, 0.14f, roll: Mathf.Pi / 2), 1.7f, 1.7f, 0.5f, p.Trim, Stuff.Wood, 12, 0.12f);
        s.Tube(Sketch.At(-0.6f, 11.8f, -14.2f, 0.14f, roll: Mathf.Pi / 2), 1.3f, 1.3f, 0.5f, Glow, Stuff.Glow, 12, 0.08f);
        // The open door of the engine shed at the right, with light inside.
        s.Box(24, 3.6f, -14, 10, 7.2f, 11, p.Planks[2], Stuff.Wood, 0.18f);
        Roof(Sketch.At(24, 7.9f, -13.8f, tilt: 0.16f), 11.6f, 12.8f, 2.2f);
        s.Box(24, 2.9f, -8.4f, 5.6f, 5.4f, 0.3f, Dark, Stuff.Wood, 0.14f);
        s.Box(24, 4.4f, -8.2f, 3.4f, 1, 0.2f, Glow, Stuff.Glow, 0.08f);
        foreach (int side in new[] { -1, 1 }) s.Box(Sketch.At(24 + side * 4, 2.9f, -7.4f, side * -0.5f), new(2.9f, 5.4f, 0.3f), p.Sheets[side < 0 ? 1 : 2], Stuff.Rust, 0.14f);
        // Sheets over the holes in the front.
        foreach (var (x, y, turn) in new[] { (2f, 5.6f, 0.1f), (6, 2.2f, -0.12f), (14.6f, 5.9f, 0.07f), (17, 2.4f, -0.08f) })
            s.Box(Sketch.At(x, y, -8.6f, -0.05f, roll: turn), new(s.Next(2, 3), s.Next(1.6f, 2.4f), 0.25f), s.Pick(p.Sheets), Stuff.Rust, 0.12f);
        // A chimney with two bends, made from old boilers.
        Vector3[] bends = [new(16.4f, 6, -17.5f), new(17.2f, 13, -17.5f), new(16, 18.6f, -17.5f), new(17.4f, 24.4f, -17.5f)];
        for (int i = 0; i + 1 < bends.Length; i++)
        {
            s.Limb(bends[i], bends[i + 1], 1.3f - i * 0.15f, 1.2f - i * 0.15f, p.Sheets[i % 2 + 1], Stuff.Rust, 9, 0.16f);
            s.Tube(Sketch.At(bends[i + 1].X, bends[i + 1].Y, bends[i + 1].Z), 1.45f - i * 0.1f, 1.45f - i * 0.1f, 0.6f, Dark, Stuff.Metal, 9, 0.12f);
        }
        s.Stroke(bends[2], new(9, 12, -15), 0.16f, 3);
        // Pipes along the front to a tank on legs.
        foreach (var (a, b) in new[] { (new Vector3(-1.5f, 0.6f, -8), new Vector3(-1.5f, 6.8f, -8)), (new(-1.5f, 6.8f, -8), new(11.5f, 6.8f, -8)), (new(11.5f, 6.8f, -8), new(11.5f, 10.4f, -10.4f)) })
            s.Limb(a, b, 0.32f, 0.32f, p.Sheets[2], Stuff.Metal, 7, 0.1f);
        foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 }) Beam(new(-4 + a * 1.7f, 0, -20 + b * 1.7f), new(-4 + a * 1.4f, 7, -20 + b * 1.4f), 0.35f, p.Planks[1]);
        s.Tube(Sketch.At(-4, 9, -20), 2.4f, 2.4f, 4, p.Water[0], Stuff.Rust, 12, 0.17f);
        s.Tube(Sketch.At(-4, 11.6f, -20), 2.6f, 0.4f, 1.4f, p.Sheets[2], Stuff.Rust, 12, 0.14f);
        // Machines on the roof: two wheels that drive something, and a telescope.
        Wheel(new(12, 12.4f, -11.6f), 0.1f, 2);
        Wheel(new(14.6f, 11.4f, -11.4f), 0.1f, 1.2f);
        Beam(new(12, 9.6f, -12), new(12, 12.4f, -12), 0.4f, p.Planks[1]);
        Beam(new(6.4f, 17.6f, -15), new(6.4f, 20, -15), 0.5f, p.Planks[1]);
        s.Limb(new(8.2f, 18.6f, -16.4f), new(4.2f, 22, -13), 0.6f, 0.95f, p.Sheets[1], Stuff.Metal, 9, 0.14f);
        s.Limb(new(4.2f, 22, -13), new(3.7f, 22.4f, -12.6f), 1.2f, 1.2f, p.Trim, Stuff.Metal, 9, 0.1f);
        // Lamps on a wire.
        Wires((-3, -7, 7), (28, -6, 7));
    }

    // Blocks of flats around a water tower that carries huts of its own. Awnings and huts fill the gaps. Each step of
    // growth adds a block, more huts and more lit windows.
    private void City(int size)
    {
        int grown = Math.Min(size, CityLooks);
        for (int i = 0; i < Homes(size); i++)
        {
            // Every house keeps its color, its lamps and its damage while the city grows.
            var own = new Random(100 + i);
            var (x, z, w, h, d) = Houses[i];
            Block(x, z, w, h, d, new[] { p.Footing, p.Concrete[3], p.Brick, p.Concrete[2] }[own.Next(4)], own, 0.08 + 0.045 * grown);
        }
        WaterTower(0, 2);
        // A free place for each hut. All houses of a grown city count, so that none has to move.
        var random = new Random(9);
        var taken = new List<Vector2>();
        int huts = 26 + 2 * grown;
        for (int tries = 0; tries < 4000 && taken.Count < huts; tries++)
        {
            float a = random.NextSingle() * Mathf.Tau, r = 9 + 28 * random.NextSingle();
            Vector2 at = new(MathF.Cos(a) * r, MathF.Sin(a) * r);
            // Streets stay open, see ActorGround.cs.
            if (Math.Abs(at.X) > 20 && Math.Abs(at.Y + 4) < 4.5f) continue;
            if (taken.Any(t => t.DistanceTo(at) < 4.9f) || Houses.Any(h => Math.Abs(at.X - h.X) < h.W / 2 + 3 && Math.Abs(at.Y - h.Z) < h.D / 2 + 3)) continue;
            float turn = random.NextSingle() < 0.5f ? 0 : Mathf.Pi / 2;
            turn += random.NextSingle() * 0.4f - 0.2f;
            if (taken.Count % 5 < 3) Awning(at.X, at.Y, turn); else Shack(at.X, at.Y, turn);
            taken.Add(at);
        }
        Wires((-15, -8, 17), (-6, 12, 13), (14, 17, 15), (17, -4, 17), (2, -16, 16));
        Boulders(6, p.Rubble[0]);
    }

    // Heaps of plates below a crane, behind a crooked fence of sheets.
    private void ScrapPile()
    {
        foreach (var (x, z, r) in new[] { (-13f, -7f, 13f), (14, 9, 11), (-6, 19, 8), (18, -14, 8), (-24, 12, 6) })
        {
            Heap(x, z, r, r * 0.55f, Models.Rust2);
            for (int i = 0; i < r * 5; i++)
            {
                float a = s.Next(0, Mathf.Tau), far = s.Next(0, 1);
                Models.Junk(s, x + MathF.Cos(a) * far * r, r * 0.55f * (1 - far * 0.92f) + 0.3f, z + MathF.Sin(a) * far * r, s.Next(1.4f, 4));
            }
            for (int i = 0; i < 4; i++) Beam(new(x + s.Next(-r, r) * 0.5f, 1, z + s.Next(-r, r) * 0.5f), new(x + s.Next(-r, r) * 0.8f, r * s.Next(0.7f, 1.05f), z + s.Next(-r, r) * 0.8f), 0.35f, p.Sheets[2]);
        }
        // The crane.
        Lattice(3, -5, 3.4f, 2, 19, 4, p.Sheets[2], 0.45f);
        s.Box(3, 20.4f, -5, 5, 3, 4, p.Sheets[0], Stuff.Rust, 0.18f);
        Window(new(5.6f, 20.6f, -5), Mathf.Pi / 2, true, 2.4f, 1.4f);
        foreach (int side in new[] { -1, 1 })
        {
            Beam(new(3, 21, -5 + side), new(26, 29, 4 + side * 0.4f), 0.4f, p.Sheets[2]);
            for (int i = 0; i < 7; i++) s.Stroke(new Vector3(3, 21, -5 + side).Lerp(new(26, 29, 4 + side * 0.4f), i / 7f), new Vector3(3, 21, -5 - side).Lerp(new(26, 29, 4 - side * 0.4f), (i + 1) / 7f), 0.22f, 3);
        }
        Beam(new(3, 22, -5), new(0, 28, -6), 0.4f, p.Sheets[2]);
        s.Stroke(new(0, 28, -6), new(26, 29.2f, 4), 0.16f, 3);
        s.Stroke(new(26, 29, 4), new(26, 14, 4), 0.18f, 3);
        s.Tube(Sketch.At(26, 13.3f, 4), 2, 1.6f, 1.4f, Dark, Stuff.Metal, 10, 0.16f);
        Models.Junk(s, 26, 12, 4, 3.4f);
        // An old boiler and hulls of cars.
        s.Tube(Sketch.At(-2, 2.3f, -24, 0.3f, tilt: Mathf.Pi / 2 - 0.1f), 2.8f, 2.8f, 12, p.Sheets[1], Stuff.Rust, 12, 0.2f);
        for (int i = 0; i < 3; i++) s.Tube(Sketch.At(-2 + i * 0.95f - 0.95f, 2.3f + i * 0.35f - 0.35f, -24 + (i - 1) * 3.6f, 0.3f, tilt: Mathf.Pi / 2 - 0.1f), 3, 3, 0.5f, p.Sheets[2], Stuff.Rust, 12, 0.14f);
        foreach (var (x, z, turn) in new[] { (27f, 21f, 0.6f), (31, 14, 1.1f), (20, 25, 0.1f), (-29, -17, 0.8f), (8, 28, -0.3f) }) Hulk(x, z, turn);
        Gable(-27, -4, 1.4f, 10, 7, 4.4f, p.Planks[0], Stuff.Wood, 0.6f, 1);
        Shacks((-31, 5, 1.2f), (28, -23, -0.6f), (10, -30, 0.2f));
        for (int i = 0; i < 17; i++)
        {
            float a = 2.1f + i * 0.13f, r = 35 + MathF.Sin(i * 1.7f);
            s.Sheet(Sketch.At(MathF.Cos(a) * r, 1.8f, MathF.Sin(a) * r, -a - Mathf.Pi / 2 + s.Next(-0.1f, 0.1f), s.Next(-0.1f, 0.1f), s.Next(-0.09f, 0.09f)), 4.4f, s.Next(3, 4.2f), s.Pick(p.Sheets), 0.3f);
        }
        Clutter((12, -20, 5), (-14, 30, 4), (0, 8, 4));
        Boulders(5, p.Rock);
    }

    // A war machine on tracks that broke in two and sank into the ground. People live below its hull.
    private void OilWell()
    {
        // A wooden tower over the hole, and a beam that nods beside it.
        Lattice(-10, -8, 6.5f, 1.8f, 30, 6, p.Planks[1], 0.5f);
        s.Box(-10, 30.4f, -8, 5, 0.8f, 5, p.Planks[0], Stuff.Wood, 0.14f);
        s.Limb(new(-10, 0, -8), new(-10, 28, -8), 0.35f, 0.35f, Dark, Stuff.Metal, 6, 0.1f);
        Rings(-10, -8, 21, [(8, -0.2f, p.Earth[1]), (6, 0.7f, Slag), (3, 0.9f, Coal)]);
        Beam(new(8, 0, 6), new(10, 9, 6), 1, p.Planks[1]);
        Beam(new(13, 0, 6), new(10, 9, 6), 1, p.Planks[1]);
        Beam(new(1, 10.8f, 6), new(19, 7.6f, 6), 1.5f, p.Sheets[2]);
        s.Box(1, 9.4f, 6, 2, 4.4f, 2.2f, p.Sheets[2], Stuff.Rust, 0.18f);
        s.Limb(new(1, 0, 6), new(1, 8, 6), 0.18f, 0.18f, Dark, Stuff.Metal, 5, 0.08f);
        Wheel(new(19, 3.6f, 7.6f), 0, 3);
        // Round tanks and the pipes to them.
        foreach (var (x, z, h) in new[] { (24f, 22f, 8f), (15f, 27f, 6.5f), (-26f, 18f, 9f) })
        {
            s.Tube(Sketch.At(x, h / 2, z), 4.4f, 4.4f, h, p.Sheets[0], Stuff.Rust, 13, 0.19f);
            s.Tube(Sketch.At(x, h + 0.7f, z), 4.5f, 0.6f, 1.4f, p.Sheets[2], Stuff.Rust, 13, 0.16f);
        }
        Pipe(0.5f, p.Sheets[2], new(-10, 1.4f, -8), new(-10, 1.4f, 18), new(-22, 1.4f, 18));
        Pipe(0.5f, p.Sheets[2], new(-10, 1.4f, 10), new(12, 1.4f, 27));
        Gable(20, -16, 0.1f, 14, 8, 5, p.Planks[0], Stuff.Wood, 0.6f, 2, 1);
        Stack(24, -20, 17, 1);
        Shacks((-28, -20, 0.6f), (-30, -2, 1.3f), (32, 2, -1.2f));
        Clutter((-18, 28, 5), (4, -24, 4), (30, 12, 4));
    }

    // A long hall with tall windows, a crane before it and a locomotive half built under the open sky.
    private void EngineWorks()
    {
        Gable(-4, -12, 0, 36, 15, 11, p.Brick, Stuff.Brick, 0.5f, 4, 3);
        Gable(-24, 10, Mathf.Pi / 2, 16, 10, 7, p.Planks[0], Stuff.Wood, 0.6f, 2);
        Stack(-27, -20, 29, 1.7f);
        Stack(-18, -22, 25, 1.4f);
        // Two rails with a frame, a boiler and wheels.
        foreach (float z in new[] { 22f, 24 }) s.Box(8, 0.4f, z, 34, 0.35f, 0.4f, Dark, Stuff.Metal, 0.1f);
        s.Box(8, 1.8f, 23, 15, 0.9f, 3.2f, p.Sheets[2], Stuff.Rust, 0.16f);
        s.Tube(Sketch.At(10, 4, 23, roll: Mathf.Pi / 2), 1.8f, 1.8f, 9, "8f86b0", Stuff.Metal, 12, 0.17f);
        for (int i = 0; i < 4; i++) foreach (float z in new[] { 21.2f, 24.8f }) Wheel(new(3 + i * 3.4f, 1.6f, z), 0, 1.5f);
        foreach (float x in new[] { -4f, 20 })
        {
            foreach (float z in new[] { 15f, 31 }) Beam(new(x, 0, z), new(x, 14, z), 0.9f, p.Sheets[2]);
            Beam(new(x, 14, 14), new(x, 14, 32), 1.1f, p.Sheets[2]);
        }
        foreach (float z in new[] { 15f, 31 }) Beam(new(-5, 14.5f, z), new(21, 14.5f, z), 0.9f, p.Sheets[1]);
        Beam(new(9, 15, 14), new(9, 15, 32), 1.4f, p.Sheets[0]);
        s.Limb(new(9, 14.4f, 23), new(9, 7, 23), 0.12f, 0.12f, Dark, Stuff.Metal, 4, 0.07f);
        s.Box(9, 6.6f, 23, 1.6f, 0.9f, 1, Dark, Stuff.Metal, 0.1f);
        for (int i = 0; i < 5; i++) Wheel(new(28, 1.7f, -8 + i * 2.4f), Mathf.Pi / 2, 1.7f);
        Hopper(30, 10, p.Sheets[0]);
        Shacks((-32, 26, 0.5f), (32, -24, -0.6f));
        Clutter((-12, 30, 5), (26, -18, 5), (-34, -4, 4));
    }

    // Every station stands on a round slab with a ring of sheets and has a small house. Its machine differs.
    private void Station(float lit)
    {
        Rings(0, 0, 31, [(17, -0.2f, p.Concrete[1]), (15.5f, 1.2f, p.Concrete[2]), (14, 1.3f, p.Concrete[2])], 1);
        for (int i = 0; i < 10; i++)
        {
            float a = i * Mathf.Tau / 10;
            if (i != 2) s.Box(Sketch.At(MathF.Cos(a) * 14.6f, 2.4f, MathF.Sin(a) * 14.6f, -a + Mathf.Pi / 2), new(5, 2.6f, 0.5f), s.Pick(p.Sheets), Stuff.Rust, 0.14f);
        }
        Gable(-24, 8, 0.4f, 9, 6, 4, p.Planks[0], Stuff.Wood, 0.7f, (int)lit);
        Tall(22, -14, 5, 5, 8, p.Planks[2], Stuff.Wood);
        Shacks((24, 14, -0.8f));
        Pipe(0.45f, p.Sheets[2], new(-20, 1.6f, 5), new(-14, 2.4f, 2), new(-4, 2.4f, 0));
        Clutter((14, 24, 4), (-14, -24, 4));
        Wires((-20, 6, 6), (0, 0, 14), (22, -14, 10));
    }

    // Three wheels of sails on a tall mast, for the wind that never stops.
    private void SwiftStation()
    {
        Station(2);
        Lattice(0, 0, 4, 1.2f, 26, 5, p.Sheets[2], 0.5f);
        foreach (var (y, r, turn) in new[] { (12f, 5f, 0.3f), (20f, 6.5f, 1.2f), (28f, 5f, 2.1f) }) s.Within(new Transform3D(new Basis(Vector3.Up, turn), new(0, y, 0)), () =>
        {
            for (int i = 0; i < 7; i++)
            {
                float a = i * Mathf.Tau / 7;
                s.Box(Sketch.At(MathF.Cos(a) * r * 0.6f, MathF.Sin(a) * r * 0.6f, 2.2f, roll: a), new(r * 0.8f, r * 0.34f, 0.2f), p.Trim, Stuff.Plaster, 0.13f);
            }
            s.Tube(new(new Basis(Vector3.Right, Mathf.Pi / 2), new(0, 0, 1.4f)), 0.8f, 0.8f, 3, Dark, Stuff.Metal, 8, 0.12f);
        });
    }

    // Two halves that do not fit: a round boiler on one side and a crooked crystal on the other.
    private void ChangingStation()
    {
        Station(1);
        s.Tube(Sketch.At(-3.4f, 7, 0), 4.4f, 4.4f, 11, p.Sheets[0], Stuff.Rust, 14, 0.2f);
        s.Tube(Sketch.At(-3.4f, 13.4f, 0), 4.4f, 1.6f, 2.4f, p.Sheets[2], Stuff.Rust, 14, 0.17f);
        foreach (var (x, h, lean) in new[] { (4f, 18f, -0.18f), (7.4f, 12f, -0.42f), (3f, 9f, 0.16f) }) s.Tube(Sketch.At(x, h / 2, x == 3 ? 5 : -1, roll: lean), 2.2f, 0.2f, h, "7a5f94", Stuff.Glass, 6, 0.18f);
        foreach (float y in new[] { 5f, 9.5f }) Pipe(0.5f, p.Sheets[1], new(-3, y, 4), new(1, y + 1, 5), new(5, y, 1));
    }

    // A heavy bell hung low between four legs that lean in.
    private void LeadenStation()
    {
        Station(1);
        foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 }) Beam(new(a * 10, 1, b * 10), new(a * 2, 21, b * 2), 1.6f, p.Sheets[2]);
        s.Box(0, 21.6f, 0, 7, 1.6f, 7, p.Sheets[2], Stuff.Rust, 0.2f);
        s.Tube(Sketch.At(0, 9, 0), 6, 3.6f, 9, "5a5866", Stuff.Metal, 14, 0.24f);
        s.Tube(Sketch.At(0, 14.4f, 0), 3.6f, 1.2f, 2, "5a5866", Stuff.Metal, 14, 0.18f);
        foreach (float x in new[] { -1f, 1 }) s.Limb(new(x, 15, 0), new(x, 21, 0), 0.35f, 0.35f, Dark, Stuff.Metal, 5, 0.1f);
    }

    // Two pillars that carry a tilted ring of dark sheets.
    private void PortalStation()
    {
        Station(3);
        const int n = 16;
        s.Within(Sketch.At(0, 15, 0, 0.5f, 0.12f), () =>
        {
            Vector3 P(int i, float r) => new(MathF.Cos(i * Mathf.Tau / n) * r, MathF.Sin(i * Mathf.Tau / n) * r, 0);
            for (int i = 0; i < n; i++) if (i != 3) s.Limb(P(i, 10), P(i + 1, 10), 1.3f, 1.3f, i % 4 == 0 ? p.Sheets[2] : "4c5a80", Stuff.Metal, 6, 0.18f);
            for (int i = 0; i < n; i += 4) s.Limb(P(i, 10), P(i, 13), 0.7f, 0.2f, p.Sheets[1], Stuff.Rust, 5, 0.12f);
        });
        foreach (int side in new[] { -1, 1 }) Beam(new(side * 9.5f, 1, -side * 5), new(side * 7, 9, -side * 3.6f), 1.8f, p.Concrete[2]);
    }

    // What is left of a giant of bone and iron: ribs, a skull half in the ground and a hand. Scaffolds of the people lean on it.
    private void TitanWreck()
    {
        const string bone = "c9c0b4", bone2 = "aba398";
        Rings(-4, 0, 41, [(30, -0.2f, p.Earth[1]), (23, 1.6f, p.Earth[0]), (17, 1.8f, p.Earth[0])], 0.6f);
        s.Limb(new(-24, 2, 0), new(14, 3.4f, 0), 2.2f, 1.6f, bone2, Stuff.Plaster, 8, 0.2f);
        for (int i = 0; i < 7; i++)
            foreach (int side in new[] { -1, 1 })
            {
                float x = -22 + i * 5, h = 15 + 5 * MathF.Sin(i * 0.52f), z = side * (8.5f + MathF.Sin(i * 0.5f) * 3);
                if (i == 4 && side > 0) { s.Limb(new(x, 3, 0), new(x, 6, z), 1, 0.8f, bone, Stuff.Plaster, 6, 0.16f); continue; }
                s.Limb(new(x, 3, 0), new(x + 0.6f, h * 0.55f, z), 1.1f, 0.95f, bone, Stuff.Plaster, 6, 0.17f);
                s.Limb(new(x + 0.6f, h * 0.55f, z), new(x + 1.6f, h, z * 0.45f), 0.95f, 0.3f, bone, Stuff.Plaster, 6, 0.17f);
            }
        // The skull with dark sockets under an iron helmet.
        s.Tube(Sketch.At(23, 5, 0, roll: 0.25f), 8, 6.4f, 9, bone, Stuff.Plaster, 12, 0.22f);
        s.Tube(Sketch.At(22, 11, 0, roll: 0.25f), 7.4f, 2.6f, 5, p.Sheets[2], Stuff.Rust, 12, 0.2f);
        foreach (int side in new[] { -1, 1 }) s.Box(Sketch.At(29.6f, 6.4f, side * 2.9f, roll: 0.25f), new(1.4f, 2.6f, 2.8f), Dark, Stuff.Plain, 0.16f);
        for (int i = 0; i < 4; i++) s.Limb(new(6 + i * 2.6f, 0, 22), new(5 + i * 3.2f, 7 - MathF.Abs(i - 1.5f), 27), 1, 0.4f, bone, Stuff.Plaster, 5, 0.15f);
        Lattice(-8, -17, 3, 2.6f, 14, 4, p.Planks[1], 0.4f);
        Bridge(new(-8, 12, -14), new(-6, 11, -4), 2.4f);
        s.Tube(Sketch.At(-26, 4, 20), 3.6f, 3.6f, 8, "c9b45c", Stuff.Glass, 12, 0.18f);
        s.Tube(Sketch.At(-26, 8.4f, 20), 3.8f, 3.8f, 0.8f, Dark, Stuff.Metal, 12, 0.14f);
        Pipe(0.5f, p.Sheets[2], new(-18, 4, 2), new(-22, 5, 10), new(-26, 6, 17));
        Shacks((-14, 26, 0.3f), (14, -22, -0.7f));
        Clutter((-30, -16, 5), (28, 18, 5));
    }

    // A house on four long legs, with a stove that never goes out.
    private void Wanderer()
    {
        foreach (int a in new[] { -1, 1 })
            foreach (int b in new[] { -1, 1 })
            {
                Vector3 hip = new(a * 6, 13, b * 4), knee = new(a * 13, 17 + a * b, b * 9), foot = new(a * (15 + b), 0.6f, b * 13);
                s.Limb(hip, knee, 1.2f, 1, p.Sheets[2], Stuff.Rust, 7, 0.18f);
                s.Limb(knee, foot, 1, 0.6f, p.Sheets[1], Stuff.Rust, 7, 0.17f);
                s.Tube(Sketch.At(knee.X, knee.Y, knee.Z), 1.5f, 1.5f, 2.2f, Dark, Stuff.Metal, 9, 0.14f);
                s.Tube(Sketch.At(foot.X, 0.4f, foot.Z), 2.4f, 1.4f, 1.2f, Dark, Stuff.Metal, 9, 0.15f);
            }
        s.Box(0, 12.5f, 0, 17, 3, 11, p.Sheets[2], Stuff.Rust, 0.22f);
        s.Within(Sketch.At(0, 13.8f, 0), () => Gable(0, 0, 0, 14, 8, 5, p.Planks[0], Stuff.Wood, 0.8f, 3, 0, false));
        s.Tube(Sketch.At(-7, 21, 2), 0.9f, 0.7f, 7, Dark, Stuff.Metal, 9, 0.13f);
        foreach (float x in new[] { -3f, 2, 6 }) s.Limb(new(x, 11, 5.4f), new(x, 6.5f, 5.4f), 0.1f, 0.1f, Dark, Stuff.Metal, 4, 0.06f);
        s.Box(-3, 5.8f, 5.4f, 2, 1.6f, 2, p.Planks[1], Stuff.Wood, 0.12f);
        s.Tube(Sketch.At(2, 5.6f, 5.4f), 0.9f, 0.9f, 1.8f, "c9b45c", Stuff.Glass, 9, 0.1f);
        s.Box(6, 6, 5.4f, 0.8f, 1, 0.8f, Glow, Stuff.Glow);
    }

    private void Wreck()
    {
        Rings(-14, -2, 7, [(24, -0.2f, p.Earth[1]), (19, 2.4f, p.Earth[0]), (13, 2.8f, p.Earth[0])], 0.72f);
        var hull = Sketch.At(-13, 5, -2, 0.12f, 0.1f, -0.13f);
        s.Within(hull, () =>
        {
            s.Box(0, 3, 0, 33, 8, 12, p.Sheets[2], Stuff.Rust, 0.24f);
            s.Box(-1, 8.2f, 0, 27, 2.6f, 10, p.Sheets[1], Stuff.Rust, 0.2f);
            // A bow like that of a ship.
            Vector3 a = new(-16.5f, -1, -6), b = new(-16.5f, 7, -6), c = new(-16.5f, 7, 6), d = new(-16.5f, -1, 6), e = new(-22.5f, 6.4f, 0), f = new(-19, -1, 0);
            s.Faces([a, e, b, a, f, e, d, c, e, d, e, f, b, e, c], p.Sheets[2], Stuff.Rust, 0.22f);
            for (int i = 0; i < 9; i++) foreach (int side in new[] { -1, 1 }) s.Box(-14 + i * 3.6f, 3.2f, side * 6.1f, 0.5f, 8, 0.4f, p.Planks[1], Stuff.Rust, 0.12f);
            for (int i = 0; i < 8; i++) foreach (int side in new[] { -1, 1 }) s.Tube(Sketch.At(-12 + i * 3.6f, 4.8f, side * 6.2f, tilt: Mathf.Pi / 2), 0.7f, 0.7f, 0.3f, Dark, Stuff.Glass, 8, 0.1f);
            // Tracks with their wheels.
            foreach (int side in new[] { -1, 1 })
            {
                s.Box(-1, -0.6f, side * 8.2f, 27, 5, 3.6f, Dark, Stuff.Metal, 0.2f);
                for (int i = 0; i < 6; i++) Wheel(new(-12 + i * 4.5f, -0.6f, side * 10.1f), 0, 2.1f);
                for (int i = 0; i < 14; i++) s.Box(-13.5f + i * 1.95f, 2.1f, side * 8.2f, 1.1f, 0.5f, 4.2f, p.Sheets[1], Stuff.Rust, 0.12f);
            }
            // The bridge with broken windows, a funnel and a turret.
            s.Box(-7, 12.5f, 0, 9, 6.4f, 8, p.Sheets[0], Stuff.Rust, 0.2f);
            s.Box(-7, 16.2f, 0, 10.4f, 0.9f, 9.4f, p.Sheets[2], Stuff.Rust, 0.18f);
            for (int i = 0; i < 4; i++) foreach (int side in new[] { -1, 1 }) Window(new(-10.2f + i * 2.1f, 13.6f, side * 4.05f), side > 0 ? 0 : Mathf.Pi, i == 2 && side > 0, 1.5f, 1.6f);
            for (int i = 0; i < 3; i++) Window(new(-11.55f, 13.6f, -2.5f + i * 2.5f), -Mathf.Pi / 2, false, 1.7f, 1.6f);
            s.Tube(Sketch.At(-0.5f, 13, 0, roll: -0.12f), 1.8f, 1.6f, 9, p.Sheets[2], Stuff.Rust, 10, 0.18f);
            s.Tube(Sketch.At(0, 17.4f, 0, roll: -0.12f), 1.9f, 1.9f, 0.9f, Dark, Stuff.Metal, 10, 0.16f);
            s.Tube(Sketch.At(8, 11, 0), 5.2f, 4.2f, 3.4f, p.Sheets[1], Stuff.Rust, 12, 0.2f);
            Beam(new(10, 11.6f, 1), new(24, 16.5f, 7), 1, p.Sheets[2]);
            Beam(new(10, 11.6f, -1), new(20, 13, -8), 1, p.Sheets[2]);
            s.Stroke(new(-7, 17, 0), new(-6, 25, 1), 0.3f, 1);
            for (int i = 0; i < 9; i++) Models.Junk(s, 16.6f, s.Next(0, 7), s.Next(-6, 6), s.Next(1.6f, 3.2f));
        });
        // The ribs of the other half.
        for (int i = 0; i < 6; i++)
        {
            float x = 8 + i * 4.8f, high = 11.5f - i * 1.2f, z = 3 + i * 1.1f, wide = 7 - i * 0.4f;
            foreach (int side in new[] { -1, 1 })
            {
                Beam(new(x, -0.3f, z + side * wide * 0.8f), new(x + 0.5f, high * 0.55f, z + side * wide), 0.75f, p.Planks[1]);
                if (i != 3 || side > 0) Beam(new(x + 0.5f, high * 0.55f, z + side * wide), new(x + 0.9f, high, z + side * wide * 0.55f), 0.65f, p.Planks[1]);
            }
            if (i % 2 == 0) Beam(new(x + 0.9f, high, z - wide * 0.55f), new(x + 0.9f, high, z + wide * 0.55f), 0.5f, p.Planks[1]);
        }
        s.Box(Sketch.At(19, 0.4f, 6, -0.22f, 0.03f), new(27, 0.8f, 10), p.Sheets[2], Stuff.Rust, 0.18f);
        Beam(new(9, 10.5f, 3), new(29, 5.8f, 8), 0.5f, p.Planks[1]);
        Wheel(new(28, 1.4f, -8), 0.6f, 3);
        s.Tube(Sketch.At(16, 0.9f, 21, 0.3f, 0.12f), 3.2f, 3.2f, 1.6f, Dark, Stuff.Metal, 14, 0.18f);
        for (int i = 0; i < 26; i++) Models.Junk(s, s.Next(2, 32), 0.6f, s.Next(-14, 22), s.Next(1.2f, 3.4f));
        Shacks((-20, 17, 0.2f), (-13, 19, 0), (-5, 18, -0.2f), (-29, 14, 0.6f), (3, -21, 0.1f), (10, -23, -0.2f));
        foreach (var (x, z) in new[] { (-9f, 13.4f), (-1, 13.6f) }) Awning(x, z, 0.1f);
        Clutter((-24, 22, 4), (6, -14, 4));
        Snags((30, 24, 9), (-33, -18, 8));
        Boulders(10, p.Rock);
    }

    // Outskirts --------------------------------------------------------------------------------------------------------

    // What stands on one plot of 16 by 16 m. The front faces positive z, which is down the hill. Buildings are at most 9 m
    // deep, because the wall of the next row can be that close. The land is level here.
    public static Sketch Outskirt(Palette palette, Building building)
    {
        var m = new ActorModels(palette, 200 + (int)building);
        m.Draw(building);
        return m.s;
    }

    private void Draw(Building building)
    {
        switch (building)
        {
            case Building.House:
                // Two narrow houses side by side, one a floor higher.
                Tall(-3.3f, 0, 5.4f, 8, 6.5f, p.Footing, Stuff.Plaster);
                Tall(3, -0.4f, 6, 7.6f, 9.8f, p.Brick, Stuff.Brick);
                s.Box(0.6f, 11.6f, -1.6f, 1.2f, 3.4f, 1.2f, p.Brick, Stuff.Brick, 0.12f);
                break;
            case Building.Flats:
                Block(0, 0, 11, 14, 8.6f, p.Concrete[3], new Random(5), 0.25);
                break;
            case Building.Cottage:
                Gable(-1, 0, 0.05f, 9, 7, 4, p.Footing, Stuff.Plaster, 0.75f, 1);
                s.Box(1.6f, 7.4f, -1, 1.2f, 3, 1.2f, p.Brick, Stuff.Brick, 0.12f);
                Fence((-7, 4.6f), (6.6f, 4.6f), (6.6f, -4));
                Clutter((5.4f, 1, 3));
                break;
            case Building.Row:
                // One long house for three families.
                Gable(0, 0, 0, 14.6f, 7, 4.4f, p.Brick, Stuff.Brick, 0.6f, 2);
                foreach (float x in new[] { -4.8f, 0, 4.8f }) s.Box(x, 7.6f, 0, 1.3f, 2.4f, 1.3f, p.Brick, Stuff.Brick, 0.12f);
                break;
            case Building.Huts:
                Shacks((-4, -1, 0.1f), (3, 1.4f, -0.2f));
                Clutter((-0.4f, 3, 4));
                Wires((-7, 3, 8), (7, -3, 8.5f));
                break;
            case Building.Stall:
                Awning(-4, 1, 0.1f);
                Awning(2.6f, 1.4f, -0.15f);
                Shack(0, -3.4f, 0);
                Wires((-6.6f, -3, 9), (6.6f, -3, 9));
                break;
            case Building.Garden:
                Field(new(-6, -3.6f, 8, 7.2f), true);
                Shack(5.2f, 0, 0, 0.8f);
                break;
            case Building.Hall:
                s.Box(0, 3.6f, 0, 13, 7.2f, 8.6f, p.Brick, Stuff.Brick, 0.2f);
                s.Box(0, 0.5f, 0, 13.8f, 1.8f, 9.4f, p.Footing, Stuff.Plaster, 0.16f);
                for (int i = 0; i < 3; i++)
                {
                    float x = -4.2f + i * 4.3f;
                    s.Within(Sketch.At(x, 8.2f, 0, Mathf.Pi / 2), () => Roof(Sketch.At(0, 0, 0, tilt: 0.42f), 9.2f, 4.8f, 2.4f));
                    s.Box(x - 2, 8, 0, 0.4f, 2, 8.2f, i == 1 ? Glow : Dark, i == 1 ? Stuff.Glow : Stuff.Glass, 0.12f);
                    Window(new(x, 4, 4.3f), 0, i == 0, 2.2f, 3);
                    Window(new(x, 4, -4.3f), Mathf.Pi, i == 2, 2.2f, 3);
                }
                break;
            case Building.Pipes:
                foreach (float z in new[] { -1.6f, 1.6f }) Pipe(0.8f, p.Sheets[z < 0 ? 2 : 0], new(-7.6f, 4.6f, z), new(7.6f, 4.6f, z));
                foreach (float x in new[] { -5.6f, 0, 5.6f })
                {
                    foreach (int e in new[] { -1, 1 }) Beam(new(x, 0, e * 3.2f), new(x, 4, e * 2.4f), 0.4f, p.Planks[1]);
                    Beam(new(x, 3.8f, -3), new(x, 3.8f, 3), 0.4f, p.Planks[1]);
                }
                Clutter((3, 4, 3));
                break;
            case Building.CoalHeap: Heaps(Coal); break;
            case Building.OreHeap: Heaps(Ore); break;
            case Building.Timber:
                // Piles of pit props.
                foreach (var (x, n) in new[] { (-4.4f, 4), (0.6f, 5) })
                    for (int row = 0; row < n; row++)
                        for (int i = 0; i < n - row; i++)
                            s.Tube(Sketch.At(x + (i - (n - row - 1) / 2f) * 0.95f, 0.45f + row * 0.8f, 0, tilt: Mathf.Pi / 2), 0.46f, 0.42f, 7 + s.Next(-0.4f, 0.4f), s.Pick(p.Planks[0], p.Planks[2], p.Bark), Stuff.Wood, 7, 0.1f);
                Shack(6, -1, 0, 0.8f);
                break;
            case Building.Carts:
                // A short track for carts.
                foreach (float z in new[] { -0.7f, 0.7f }) s.Box(0, 0.35f, z, 15, 0.16f, 0.16f, p.Sheets[1], Stuff.Metal, 0.08f);
                for (int i = 0; i < 12; i++) s.Box(-7 + i * 1.27f, 0.18f, 0, 0.4f, 0.2f, 2.4f, Models.Tie, Stuff.Wood, 0.07f);
                for (int i = 0; i < 3; i++) Cart(new(-4 + i * 3.4f, 0.2f, 0), 0, i == 1 ? Ore : Coal);
                Lump(5, 0, 3, 1.2f, p.Rock);
                Clutter((-5, 3.4f, 3));
                break;
            case Building.Wheat: Field(new(-6.8f, -5.6f, 13.6f, 11.2f), false); break;
            case Building.Greens:
                Field(new(-6.8f, -4.4f, 13.6f, 9), true);
                // A hedge above it.
                for (int i = 0; i < 8; i++) s.Tube(Sketch.At(-6.6f + i * 1.9f, 0.9f, -6.6f, s.Next(0, 3)), 1.2f, 0.7f, s.Next(1.8f, 2.6f), s.Pick(p.Leaves[0], p.Fern[0]), Stuff.Leaf, 7, 0.1f);
                break;
            case Building.Orchard:
                foreach (float x in new[] { -5f, 0, 5 })
                    foreach (float z in new[] { -2.8f, 2.8f })
                    {
                        float h = s.Next(1.6f, 2.1f);
                        s.Limb(new(x, -0.2f, z), new(x + 0.2f, h, z), 0.28f, 0.2f, p.Bark, Stuff.Wood, 5, 0.1f);
                        s.Tube(Sketch.At(x + 0.2f, h + 0.7f, z, s.Next(0, 3)), 1.3f, 1.8f, 1.5f, p.Leaves[0], Stuff.Leaf, 8, 0.12f);
                        s.Tube(Sketch.At(x + 0.2f, h + 2.1f, z, s.Next(0, 3)), 1.8f, 0.6f, 1.4f, p.Leaves[0], Stuff.Leaf, 8, 0.12f);
                    }
                break;
            case Building.Cars:
                for (int i = 0; i < 5; i++) Hulk(-6 + i * 3, 0, Mathf.Pi / 2 + s.Next(-0.15f, 0.15f));
                s.Within(Sketch.At(0, 2.6f, 0), () => Hulk(-3, 0.3f, Mathf.Pi / 2 + 0.2f));
                break;
            case Building.Scrap:
                foreach (var (x, z, r) in new[] { (-3f, 0f, 4.4f), (4, 0.6f, 3.2f) })
                {
                    Heap(x, z, r, r * 0.5f, Models.Rust2);
                    for (int i = 0; i < r * 4; i++)
                    {
                        float a = s.Next(0, Mathf.Tau), far = s.Next(0, 1);
                        Models.Junk(s, x + MathF.Cos(a) * far * r, r * 0.5f * (1 - far * 0.9f) + 0.3f, z + MathF.Sin(a) * far * r, s.Next(1.2f, 2.8f));
                    }
                }
                break;
            case Building.Sheets:
                for (int i = 0; i < 4; i++) s.Sheet(Sketch.At(-6 + i * 4, 1.8f, 3.4f, s.Next(-0.1f, 0.1f), s.Next(-0.1f, 0.1f), s.Next(-0.09f, 0.09f)), 4.2f, s.Next(3, 4), s.Pick(p.Sheets), 0.3f);
                Shack(-3, -1.6f, 0.1f);
                Clutter((3, -1, 5));
                break;
            case Building.Plates:
                // Armor that tore off the hull, held up by its own ribs.
                foreach (var (x, lean) in new[] { (-4f, 0.7f), (3.4f, 1.1f) })
                {
                    s.Box(Sketch.At(x, 2, 0, 0.3f, lean), new(6, 5.6f, 0.4f), p.Sheets[x < 0 ? 2 : 1], Stuff.Rust, 0.18f);
                    foreach (float e in new[] { -2f, 1.8f }) Beam(new(x + e, -0.3f, -2.6f), new(x + e, 3, 0.4f), 0.4f, p.Planks[1]);
                }
                for (int i = 0; i < 9; i++) Models.Junk(s, s.Next(-7, 7), 0.4f, s.Next(-4, 4), s.Next(1, 2.4f));
                break;
            case Building.Tents:
                foreach (var (x, z, turn, cloth) in new[] { (-4.4f, 0f, 0.2f, p.Trim), (0.6f, -1.6f, -0.3f, p.Water[0]), (5, 1, 0.1f, p.Trim) }) Tent(x, z, turn, cloth);
                // A place for a fire.
                for (int i = 0; i < 6; i++) Lump(0.4f + MathF.Cos(i * 1.05f), 0, 3.6f + MathF.Sin(i * 1.05f), 0.4f, p.Rock);
                s.Box(0.4f, 0.25f, 3.6f, 0.8f, 0.4f, 0.8f, Hot, Stuff.Glow, 0.08f);
                break;
            case Building.Wall: Stones(-8.5f, 8.5f); break;
            default:
                Stones(-8.5f, -1.5f);
                Stones(1.5f, 8.5f);
                for (int i = 0; i < 8; i++) s.Box(0, (i + 1) * 0.19f - 0.3f, 2.6f - i * 0.5f, 3, (i + 1) * 0.38f + 0.6f, 0.56f, p.Concrete[2], Stuff.Plaster, 0.1f);
                break;
        }
    }

    // A narrow house with a row of windows on every floor above the first.
    private void Tall(float x, float z, float w, float d, float h, string wall, Stuff stuff)
    {
        Gable(x, z, 0, w, d, h, wall, stuff, 0.85f, 1);
        for (float y = h * 0.55f + 3.2f; y < h; y += 3.2f)
            foreach (int e in new[] { -1, 1 })
                foreach (int f in new[] { -1, 1 }) Window(new(x + f * w / 4, y, z + e * d / 2), e > 0 ? 0 : Mathf.Pi, s.Chance(0.3), 1.3f, 1.6f);
    }

    private void Heaps(string color)
    {
        Heap(-3, 0, 4.4f, 3.2f, color);
        Heap(4, 0.6f, 3.2f, 2.2f, color);
        Beam(new(-6.4f, 0, -4), new(-2.6f, 4.6f, -0.6f), 0.5f, p.Planks[0]);
    }

    private void Tent(float x, float z, float turn, string cloth) => s.Within(Sketch.At(x, 0, z, turn), () =>
    {
        Vector3 a = new(-1.6f, -0.1f, 2), b = new(1.6f, -0.1f, 2), c = new(0, 2.6f, 1.9f), d = new(-1.6f, -0.1f, -2), e = new(1.6f, -0.1f, -2), f = new(0, 2.6f, -1.9f);
        s.Faces([a, b, c, e, d, f, b, e, f, b, f, c, d, a, c, d, c, f], cloth, Stuff.Plaster, 0.13f);
        s.Box(Sketch.At(0, 0.8f, 2, tilt: -0.04f), new(0.9f, 1.6f, 0.1f), Dark, Stuff.Plain, 0.07f);
    });

    // A wall of rough blocks with an uneven top.
    private void Stones(float from, float to)
    {
        int n = Mathf.RoundToInt((to - from) / 2.4f);
        for (int i = 0; i < n; i++)
        {
            float h = s.Next(3.1f, 3.6f), w = (to - from) / n;
            s.Box(from + (i + 0.5f) * w, h / 2 - 0.4f, s.Next(-0.1f, 0.1f), w + 0.05f, h, 1.2f, s.Pick(p.Concrete[1], p.Concrete[2], p.Rock), Stuff.Plaster, 0.14f);
        }
    }

    // Landmarks --------------------------------------------------------------------------------------------------------

    // Two upright legs, two that lean back against the pull of the cable, and a pair of wheels.
    private void Headframe(float x, float z, float h, string color, Vector3 engine)
    {
        Vector3 top = new(x, h, z), back = new Vector3(engine.X - x, 0, engine.Z - z).Normalized(), side = back.Cross(Vector3.Up);
        s.Box(x, 1.2f, z, 11, 2.4f, 10, p.Concrete[2], Stuff.Plaster, 0.2f);
        foreach (int e in new[] { -1, 1 })
        {
            Vector3 foot = new Vector3(x, 0, z) - back * 3 + side * e * 5, head = top - back * 1.4f + side * e * 2.4f, heel = new Vector3(x, 0, z) + back * 13 + side * e * 5.5f, neck = top + back * 1.6f + side * e * 2.4f;
            s.Limb(foot, head, 1, 0.8f, color, Stuff.Rust, 4, 0.2f);
            s.Limb(heel, neck, 1.1f, 0.8f, color, Stuff.Rust, 4, 0.2f);
            for (int i = 1; i < 6; i++) Beam(foot.Lerp(head, i / 6f), heel.Lerp(neck, i / 6f), 0.32f, color);
            for (int i = 0; i < 5; i++) Beam(foot.Lerp(head, (i + (i % 2 == 0 ? 0 : 1)) / 6f), heel.Lerp(neck, (i + (i % 2 == 0 ? 1 : 0)) / 6f), 0.28f, color);
            s.Stroke(top + Vector3.Up * 5.4f + side * e * 1.6f + back * 2, engine + side * e * 1.6f, 0.2f, 3);
        }
        for (int i = 1; i < 6; i++)
        {
            float t = i / 6f, wide = Mathf.Lerp(5, 2.4f, t);
            Vector3 front = new Vector3(x, 0, z) + Vector3.Up * h * t - back * Mathf.Lerp(3, 1.4f, t), rear = new Vector3(x, 0, z) + Vector3.Up * h * t + back * Mathf.Lerp(13, 1.6f, t);
            Beam(front - side * wide, front + side * wide, 0.36f, color);
            Beam(rear - side * wide, rear + side * wide, 0.36f, color);
            Beam(front - side * wide, front + side * Mathf.Lerp(5, 2.4f, (i + 1) / 6f) + Vector3.Up * h / 6, 0.26f, color);
        }
        float turn = MathF.Atan2(-back.Z, back.X);
        s.Box(Sketch.At(x, h + 0.3f, z, turn), new(6.4f, 0.8f, 7.4f), p.Planks[0], Stuff.Wood, 0.18f);
        foreach (int e in new[] { -1, 1 })
        {
            Wheel(top + Vector3.Up * 3.6f + side * e * 1.6f, turn, 3.5f);
            foreach (int f in new[] { -1, 1 }) Beam(top + back * f * 2.8f + side * e * 2.7f, top + Vector3.Up * 4 + side * e * 2.7f, 0.34f, color);
        }
        Roof(new Transform3D(new Basis(Vector3.Up, turn), top + Vector3.Up * 8), 5, 6.4f, 2.5f);
        foreach (int e in new[] { -1, 1 }) foreach (int f in new[] { -1, 1 }) Beam(top + back * f * 2 + side * e * 2.9f, top + back * f * 2 + side * e * 2.9f + Vector3.Up * 8, 0.26f, color);
    }

    private void Furnace(float x, float z, float h)
    {
        // The shape of a bell in five pieces, with a dark band where they meet.
        (float Y, float R)[] shape = [(0, 7.6f), (0.13f, 7.8f), (0.3f, 6.8f), (0.55f, 5), (0.76f, 3.6f), (0.88f, 3.4f), (1, 2.6f)];
        for (int i = 0; i + 1 < shape.Length; i++)
        {
            var (a, b) = (shape[i], shape[i + 1]);
            s.Tube(Sketch.At(x, (a.Y + b.Y) / 2 * h, z), a.R, b.R, (b.Y - a.Y) * h, i == 0 ? p.Brick : i % 2 == 0 ? p.Sheets[2] : Models.Rust2, i == 0 ? Stuff.Brick : Stuff.Rust, 14, 0.2f);
            s.Tube(Sketch.At(x, b.Y * h, z), b.R + 0.45f, b.R + 0.45f, 0.7f, i % 2 == 0 ? Dark : p.Planks[1], Stuff.Metal, 14, 0.16f);
        }
        for (int i = 0; i < 9; i++)
        {
            float a = i * Mathf.Tau / 9;
            Vector3 way = new(MathF.Cos(a), 0, MathF.Sin(a)), middle = new(x, 0, z);
            Beam(middle + way * 8.4f, middle + way * 7.4f + Vector3.Up * h * 0.31f, 0.55f, p.Planks[1]);
        }
        // Two galleries with rails.
        foreach (var (y, r) in new[] { (0.32f, 8.6f), (0.8f, 5.2f) })
        {
            s.Tube(Sketch.At(x, y * h, z), r, r, 0.45f, p.Planks[0], Stuff.Wood, 14, 0.14f);
            for (int i = 0; i < 14; i++)
            {
                Vector3 P(int j) => new(x + MathF.Cos(j * Mathf.Tau / 14) * r, y * h + 1.4f, z + MathF.Sin(j * Mathf.Tau / 14) * r);
                s.Stroke(P(i), P(i + 1), 0.16f, 3);
                s.Stroke(P(i), P(i) + Vector3.Down * 1.4f, 0.14f, 3);
            }
        }
        // The pipe around its belly, and the mouth.
        for (int i = 0; i < 14; i++) s.Limb(Round(i), Round(i + 1), 0.9f, 0.9f, p.Sheets[1], Stuff.Rust, 6, 0.14f);
        s.Box(x, 2.8f, z + 7.5f, 6.4f, 5.6f, 2.4f, p.Brick, Stuff.Brick, 0.18f);
        s.Box(x, 2.3f, z + 8.75f, 4, 4, 0.4f, Hot, Stuff.Glow, 0.14f);
        s.Tube(Sketch.At(x, h + 1, z), 2.9f, 2.2f, 2, Dark, Stuff.Metal, 12, 0.16f);

        Vector3 Round(int i) => new(x + MathF.Cos(i * Mathf.Tau / 14) * 8.4f, h * 0.24f, z + MathF.Sin(i * Mathf.Tau / 14) * 8.4f);
    }

    // A tank on spread legs. People built on its roof and hung flags there.
    private void WaterTower(float x, float z)
    {
        const float low = 16.5f, high = 27.5f;
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.Tau / 8 + 0.2f, b = a + Mathf.Tau / 8;
            Vector3 At(float turn, float r, float y) => new(x + MathF.Cos(turn) * r, y, z + MathF.Sin(turn) * r);
            s.Limb(At(a, 6.6f, 0), At(a, 5.4f, low), 0.55f, 0.5f, p.Planks[1], Stuff.Rust, 5, 0.16f);
            foreach (float y in new[] { 6f, 11.5f }) Beam(At(a, 6.6f - y * 0.07f, y), At(b, 6.6f - y * 0.07f, y), 0.28f, p.Planks[1]);
            if (i % 2 == 0) Beam(At(a, 6.2f, 6), At(b, 5.8f, 11.5f), 0.22f, p.Planks[1]);
            // Rails of the gallery.
            s.Stroke(At(a, 8.2f, low + 1.6f), At(b, 8.2f, low + 1.6f), 0.18f, 3);
            s.Stroke(At(a, 8.2f, low), At(a, 8.2f, low + 1.6f), 0.18f, 3);
        }
        s.Tube(Sketch.At(x, low / 2, z), 1.2f, 1.2f, low, p.Sheets[0], Stuff.Rust, 8, 0.16f);
        s.Tube(Sketch.At(x, low + 0.1f, z), 8.3f, 8.3f, 0.6f, p.Planks[0], Stuff.Wood, 16, 0.16f);
        s.Tube(Sketch.At(x, (low + high) / 2, z), 6.9f, 6.9f, high - low, p.Trim, Stuff.Rust, 16, 0.22f);
        foreach (float y in new[] { low + 1.2f, low + 5.4f, high - 0.7f }) s.Tube(Sketch.At(x, y, z), 7.15f, 7.15f, 0.6f, p.Sheets[2], Stuff.Rust, 16, 0.14f);
        s.Tube(Sketch.At(x, high + 0.2f, z), 7.8f, 7.8f, 0.5f, p.Planks[1], Stuff.Wood, 16, 0.16f);
        s.Within(Sketch.At(x, high + 0.4f, z), () =>
        {
            foreach (var (hx, hz, turn) in new[] { (-3.6f, -2.6f, 0.4f), (2.8f, -3.2f, -0.3f), (3.4f, 2.4f, 1.3f), (-2.6f, 3.2f, 2.9f) }) Shack(hx, hz, turn, 0.82f);
            s.Within(Sketch.At(0, 2.4f, 0), () => Shack(0, 0, 0.7f, 0.9f));
            for (int i = 0; i < 5; i++)
            {
                float a = i * 1.257f + 0.5f, h = 4.5f + i % 3;
                Vector3 root = new(MathF.Cos(a) * 6.8f, 0, MathF.Sin(a) * 6.8f), top = root + Vector3.Up * h;
                s.Stroke(root, top, 0.2f, 3);
                s.Faces([top, top + new Vector3(1.9f, -0.7f, 0.2f), top + Vector3.Down * 1.3f], i % 2 == 0 ? p.Petals[1] : p.Water[0], Stuff.Plain, 0.1f);
            }
        });
        Pipe(0.7f, p.Sheets[2], new(x + 6, low - 2, z), new(x + 11, low - 3, z - 2.4f), new(x + 13.4f, low - 5, z - 4));
    }

    // Walls of concrete with floors, balconies and huts on the roof. Some have lost a corner.
    private void Block(float x, float z, float w, float h, float d, string color, Random own, double lamps)
    {
        int floors = Math.Max(2, (int)(h / 4.6f)), columns = Math.Max(2, (int)(w / 3.4f));
        float floor = h / floors;
        // The upper floors end early on one side.
        bool broken = h > 15 && own.NextDouble() < 0.6;
        int whole = broken ? floors - 1 - own.Next(2) : floors, side = own.Next(2) * 2 - 1;
        float low = whole * floor, left = w * (0.45f + 0.2f * own.NextSingle());
        var stuff = color == p.Brick ? Stuff.Brick : Stuff.Plaster;
        s.Box(x, 0.4f, z, w + 1.4f, 2.4f, d + 1.4f, p.Footing, Stuff.Plaster, 0.16f);
        s.Box(x, low / 2 + 1, z, w, low, d, color, stuff, 0.2f);
        if (broken)
        {
            s.Box(x + side * (w - left) / 2, low + 1 + (h - low) / 2, z, left, h - low, d, color, stuff, 0.2f);
            // Bare pillars, a slab that hangs down and debris.
            float bare = x - side * left / 2;
            foreach (int e in new[] { -1, 1 }) s.Box(bare - side * ((w - left) / 2 - 0.5f), low + 1 + (h - low) * 0.3f, z + e * (d / 2 - 0.5f), 0.7f, (h - low) * 0.6f, 0.7f, p.Concrete[1], Stuff.Plaster, 0.12f);
            s.Box(Sketch.At(bare, low + 1.9f, z, roll: side * 0.24f), new((w - left) * 0.8f, 0.5f, d * 0.7f), p.Concrete[1], Stuff.Plaster, 0.14f);
        }
        for (int i = 1; i < floors; i++)
        {
            bool full = i <= whole;
            float wide = full ? w : left, at = full ? x : x + side * (w - left) / 2;
            s.Box(at, i * floor + 1, z, wide + 0.5f, 0.45f, d + 0.5f, p.Concrete[1], Stuff.Plaster, 0.12f, 0.7f);
        }
        float roof = broken ? x + side * (w - left) / 2 : x, span = broken ? left : w;
        s.Box(roof, h + 1.25f, z, span + 0.9f, 0.8f, d + 0.9f, p.Concrete[1], Stuff.Plaster, 0.18f);
        // The chimney stands where smoke rises, see Chimneys.
        s.Box(x + w * 0.2f, h + 2.4f, z - d * 0.15f, 2, 3.4f, 2, p.Brick, Stuff.Brick, 0.14f);
        if (broken && side < 0) s.Box(x + w * 0.2f, (low + h) / 2 + 1, z - d * 0.15f, 2, h - low, 2, p.Brick, Stuff.Brick, 0.14f);
        float place = Math.Clamp(roof - 1.5f, roof - span / 2 + 2, roof + span / 2 - 2);
        s.Within(Sketch.At(0, h + 1.6f, 0), () => Shack(place - (place > x ? 0 : 1), z + d * 0.18f, own.NextSingle() * 0.4f, 0.85f));
        s.Stroke(new(roof, h + 1.6f, z - d * 0.35f), new(roof + 0.3f, h + 7, z - d * 0.35f), 0.2f, 3);
        s.Stroke(new(roof - 1, h + 6, z - d * 0.35f), new(roof + 1.6f, h + 6.1f, z - d * 0.35f), 0.16f, 3);
        for (int i = 0; i < floors; i++)
            for (int j = 0; j < columns + 2; j++)
                foreach (int e in new[] { -1, 1 })
                {
                    // Windows on the long sides, then one column on each short side.
                    bool end = j >= columns, lit = own.NextDouble() < lamps;
                    double kind = own.NextDouble();
                    string cloth = new[] { p.Sheets[2], p.Sheets[0], p.Water[0], p.Trim }[own.Next(4)];
                    float across = end ? x + e * w / 2 : x + (j + 0.5f - columns / 2f) * w / columns, y = 1 + (i + 0.55f) * floor;
                    if (i >= whole && (end ? e != side : side > 0 ? across < x + w / 2 - left + 0.8f : across > x - w / 2 + left - 0.8f)) continue;
                    var pose = end ? Sketch.At(across, y, z + (j - columns - 0.5f) * d * 0.5f, e * Mathf.Pi / 2) : Sketch.At(across, y, z + e * d / 2, e > 0 ? 0 : Mathf.Pi);
                    s.Within(pose, () =>
                    {
                        Window(Vector3.Zero, 0, lit, 1.7f, floor * 0.46f);
                        if (kind < 0.24 && i > 0)
                        {
                            // A balcony behind sheets.
                            s.Box(0, -floor * 0.3f, 0.8f, 2.7f, 0.3f, 1.6f, p.Concrete[1], Stuff.Plaster, 0.1f);
                            s.Box(0, -floor * 0.12f, 1.55f, 2.7f, 1.3f, 0.15f, cloth, Stuff.Rust, 0.1f);
                        }
                        else if (kind > 0.84) s.Box(Sketch.At(0, floor * 0.3f, 0.7f, tilt: 0.45f), new(2.5f, 0.16f, 1.6f), cloth, Stuff.Rust, 0.1f);
                    });
                }
    }

    // Vanes on a tower that pump water.
    private void Pump(float x, float z, float h)
    {
        Lattice(x, z, 2.6f, 0.7f, h, 5, p.Planks[1], 0.28f);
        var hub = new Vector3(x, h + 1, z + 1.4f);
        for (int i = 0; i < 12; i++)
        {
            float a = i * Mathf.Tau / 12;
            Vector3 way = new(MathF.Cos(a), MathF.Sin(a), 0), side = new(-way.Y, way.X, 0.5f);
            Vector3 P(float r, float w) => hub + way * r + side * w;
            s.Faces([P(1.3f, -0.25f), P(4.4f, 0.75f), P(4.4f, -0.75f), P(1.3f, -0.25f), P(1.3f, 0.25f), P(4.4f, 0.75f)], i % 4 == 0 ? p.Sheets[2] : p.Trim, Stuff.Rust, 0.1f);
        }
        s.Tube(new(new Basis(Vector3.Right, Mathf.Pi / 2), hub), 0.7f, 0.7f, 1.4f, Dark, Stuff.Metal, 8, 0.12f);
        // The tail turns it into the wind.
        Beam(hub, hub + new Vector3(0, 0, -5.4f), 0.2f, p.Planks[1]);
        s.Box(hub.X, hub.Y, hub.Z - 6.2f, 0.2f, 2.4f, 2.6f, p.Sheets[2], Stuff.Rust, 0.14f);
        s.Tube(Sketch.At(x + 4, 1, z + 2), 2, 2, 2, p.Planks[0], Stuff.Wood, 10, 0.14f);
        s.Tube(Sketch.At(x + 4, 1.9f, z + 2), 1.7f, 1.7f, 0.3f, p.Water[1], Stuff.Plain, 10, 0.08f);
    }

    private void Barn(float x, float z, float w, float d, float h)
    {
        s.Box(x, 0.4f, z, w + 1, 1.8f, d + 1, p.Footing, Stuff.Plaster, 0.16f);
        s.Box(x, h / 2 + 0.6f, z, w, h, d, Models.Rust, Stuff.Wood, 0.2f);
        // Each half of the roof has a steep part and a flat one.
        float y = h + 0.6f, knee = d * 0.3f, up = d * 0.24f, top = up + knee * 0.5f, half = w / 2;
        foreach (int e in new[] { -1, 1 })
        {
            Vector3 P(float height, float across) => new(x + e * half, y + height, z + across * e);
            s.Faces([P(0, d / 2), P(0, -d / 2), P(up, knee), P(0, -d / 2), P(up, -knee), P(up, knee), P(up, knee), P(up, -knee), P(top, 0)], Models.Rust, Stuff.Wood, 0.18f);
            float steep = MathF.Atan2(up, d / 2 - knee), flat = MathF.Atan2(top - up, knee);
            Roof(Sketch.At(x, y + up / 2, z + e * (d / 2 + knee) / 2, tilt: e * steep), w + 1.4f, (d / 2 - knee) / MathF.Cos(steep) + 0.9f, 2.4f);
            Roof(Sketch.At(x, y + (up + top) / 2 + 0.15f, z + e * knee / 2, tilt: e * flat), w + 1.4f, knee / MathF.Cos(flat) + 0.4f, 2.4f);
            // Doors with crossed boards.
            s.Box(x, h * 0.42f, z + e * d / 2, 5, h * 0.72f, 0.4f, Dark, Stuff.Wood, 0.14f);
            foreach (int f in new[] { -1, 1 })
            {
                s.Box(Sketch.At(x + f * 3.4f, h * 0.42f, z + e * (d / 2 + 0.3f), f * e * 0.2f), new(2.3f, h * 0.72f, 0.25f), p.Planks[0], Stuff.Wood, 0.12f);
                Window(new(x + f * w * 0.38f, h * 0.55f, z + e * d / 2), e > 0 ? 0 : Mathf.Pi, f > 0);
            }
            s.Box(x + e * half, y + up * 0.55f, z, 0.4f, 2.4f, 2.4f, Dark, Stuff.Wood, 0.12f);
        }
        s.Box(x, y + top + 0.4f, z, w + 1.6f, 0.35f, 0.7f, p.Sheets[1], Stuff.Rust, 0.14f);
        s.Box(x - w * 0.2f, y + top + 1.3f, z, 1.8f, 1.8f, 1.8f, p.Planks[0], Stuff.Wood, 0.13f);
        s.Tube(Sketch.At(x - w * 0.2f, y + top + 2.8f, z, Mathf.Pi / 4), 1.7f, 0.1f, 1.3f, p.Sheets[2], Stuff.Rust, 4, 0.13f);
    }

    private void Field(Rect2 field, bool greens)
    {
        int rows = (int)(field.Size.Y / 2);
        for (int row = 0; row < rows; row++)
        {
            float z = field.Position.Y + (row + 0.5f) * field.Size.Y / rows;
            for (float x = field.Position.X + 0.8f; x < field.End.X - 2;)
            {
                // Short pieces, so that no row is one straight line.
                float piece = Math.Min(s.Next(3, 7), field.End.X - 0.8f - x);
                int steps = Math.Max(2, (int)(piece / 1.1f));
                float from = x, at = z;
                float[] high = [.. Enumerable.Range(0, steps + 1).Select(_ => greens ? s.Next(0.5f, 1.1f) : s.Next(1.1f, 1.9f))];
                string color = greens ? s.Pick(p.Fern[1], p.Tuft[0], p.Fern[0]) : s.Pick(Straw, Straw2, Straw);
                Ridge([.. Enumerable.Range(0, steps + 1).Select(i => new Vector3(from + piece * i / steps, 0, at + s.Next(-0.15f, 0.15f)))], _ => 0.8f, i => high[i], color, Stuff.Leaf, 0.07f);
                // Ears of the wheat.
                for (int i = 0; i <= steps; i++) s.Stroke(new(from + piece * i / steps, high[i] * 0.3f, at), new(from + piece * i / steps + s.Next(-0.4f, 0.4f), high[i] + 0.5f, at), 0.14f, 1, 0, greens ? null : "8a6a34");
                x += piece + (s.Chance(0.12) ? 1.4f : 0.1f);
            }
        }
        var edge = field.Grow(0.9f);
        Fence((edge.Position.X, edge.Position.Y), (edge.End.X, edge.Position.Y), (edge.End.X, edge.End.Y), (edge.Position.X, edge.End.Y), (edge.Position.X, edge.Position.Y));
    }

    // A tongue of slag along a line, with a glowing stream on its first part.
    private void Slagfall(Vector3[] by, float half, int hot)
    {
        var line = new List<Vector3>();
        for (int i = 0; i + 1 < by.Length; i++)
            for (int j = 0; j < 4; j++) line.Add(by[i].CubicInterpolate(by[i + 1], by[Math.Max(0, i - 1)], by[Math.Min(by.Length - 1, i + 2)], j / 4f));
        line.Add(by[^1]);
        float[] wide = [.. line.Select((_, i) => half * (0.55f + 0.65f * MathF.Sin(Mathf.Pi * Math.Min(1, 0.18f + 0.8f * i / line.Count))) * s.Next(0.82f, 1.2f))], high = [.. line.Select(l => l.Y * s.Next(0.85f, 1.3f) + 0.3f)];
        var ground = line.Select(l => new Vector3(l.X, -0.1f, l.Z)).ToArray();
        // Two crusts leave a channel between them.
        foreach (int side in new[] { -1, 1 })
        {
            var crust = ground.Select((g, i) => g + Across(ground, i) * side * wide[i] * 0.52f).ToArray();
            Ridge(crust, i => wide[i] * (i == ground.Length - 1 ? 0.25f : 0.6f), i => high[i] * (i == ground.Length - 1 ? 0.4f : 1), Slag, Stuff.Leaf, 0.14f, true);
        }
        int molten = Math.Min(ground.Length, hot * 4 + 1);
        for (int i = 0; i + 1 < molten; i++)
        {
            // It gets darker and thinner on the way.
            float t = (float)i / molten, a = Mathf.Lerp(1.3f, 0.35f, t), b = Mathf.Lerp(1.3f, 0.35f, t + 1f / molten);
            Vector3 up = Vector3.Up * 1.05f, p0 = ground[i] + up * high[i], p1 = ground[i + 1] + up * high[i + 1], s0 = Across(ground, i), s1 = Across(ground, i + 1);
            s.Faces([p0 - s0 * a, p0 + s0 * a, p1 + s1 * b, p0 - s0 * a, p1 + s1 * b, p1 - s1 * b], t < 0.3f ? Hot : t < 0.6f ? Molten : "b8643a", t < 0.6f ? Stuff.Glow : Stuff.Plain, inked: 0);
        }
        for (int i = 2; i < ground.Length; i++) if (s.Chance(0.7)) Lump(ground[i].X + s.Next(-1, 1) * wide[i], 0.3f, ground[i].Z + s.Next(-1, 1), s.Next(0.7f, 1.6f), Slag);
    }

    // Buildings -------------------------------------------------------------------------------------------------------

    // Corrugated panels side by side in the plane of a roof, no two alike.
    private void Roof(Transform3D pose, float w, float d, float panel, string? color = null)
    {
        int n = Math.Max(1, Mathf.RoundToInt(w / panel));
        for (int i = 0; i < n; i++)
            s.Box(pose * Sketch.At((i + 0.5f - n / 2f) * w / n, s.Next(0, 0.14f), s.Next(-0.18f, 0.18f), s.Next(-0.015f, 0.015f)), new(w / n + 0.1f, 0.3f, d * s.Next(0.95f, 1.04f)), color ?? s.Pick(p.Sheets[0], p.Sheets[1], p.Sheets[1], p.Sheets[2], p.Planks[1], p.Planks[2]), s.Chance(0.4) ? Stuff.Rust : Stuff.Wood, 0.13f);
    }

    // A house with a pitched roof along x. Lit is how many windows on each long side glow.
    private void Gable(float x, float z, float turn, float w, float d, float h, string wall, Stuff stuff, float slope, int lit, int vents = 0, bool grounded = true) => s.Within(Sketch.At(x, 0, z, turn), () =>
    {
        float y = h + 0.5f, rise = d / 2 * MathF.Tan(slope), reach = d / 2 + 0.8f;
        if (grounded) s.Box(0, 0.3f, 0, w + 0.9f, 1.8f, d + 0.9f, p.Footing, Stuff.Plaster, 0.15f);
        s.Box(0, y / 2, 0, w, y, d, wall, stuff, 0.19f);
        foreach (int e in new[] { -1, 1 })
        {
            float end = e * w / 2;
            s.Faces([new(end, y, d / 2 * e), new(end, y, -d / 2 * e), new(end, y + rise, 0)], wall, stuff, 0.16f);
            Roof(Sketch.At(0, y + rise - reach / 2 * MathF.Tan(slope) + 0.2f, e * reach / 2, tilt: e * slope), w + 1.2f, reach / MathF.Cos(slope), 2.5f);
            int n = Math.Max(2, (int)(w / 3.2f)), door = n / 2;
            for (int i = 0; i < n; i++)
            {
                float across = (i + 0.5f - n / 2f) * w / n;
                if (i == door && e > 0)
                {
                    s.Box(across, 1.9f, d / 2, 2, 3, 0.4f, Dark, Stuff.Wood, 0.12f);
                    s.Box(across, 3.6f, d / 2 + 0.7f, 2.8f, 0.2f, 1.6f, p.Sheets[2], Stuff.Rust, 0.11f);
                }
                else Window(new(across, h * 0.55f + 0.4f, e * d / 2), e > 0 ? 0 : Mathf.Pi, e > 0 ? i < lit : i >= n - lit);
            }
            Window(new(end, y + rise * 0.2f, 0), e * Mathf.Pi / 2, false);
        }
        s.Box(0, y + rise + 0.35f, 0, w + 1.4f, 0.32f, 0.7f, p.Sheets[1], Stuff.Rust, 0.13f);
        for (int i = 0; i < vents; i++) s.Box((i + 0.5f - vents / 2f) * w / vents, y + rise + 0.9f, 0, 1.8f, 1.5f, 1.8f, p.Sheets[2], Stuff.Rust, 0.13f);
    });

    // Dark or lit glass behind a frame, on a wall that faces along the turn.
    private void Window(Vector3 at, float turn, bool lit, float w = 1.5f, float h = 1.7f) => s.Within(Sketch.At(at.X, at.Y, at.Z, turn), () =>
    {
        s.Box(0, 0, 0.05f, w, h, 0.24f, lit ? Glow : Dark, lit ? Stuff.Glow : Stuff.Glass, 0.09f, 0.7f);
        s.Box(0, -h / 2 - 0.1f, 0.18f, w + 0.4f, 0.22f, 0.4f, p.Trim, Stuff.Wood, 0.07f, 0.6f);
        s.Box(0, 0, 0.16f, 0.14f, h, 0.12f, p.Planks[1], Stuff.Wood, inked: 0);
    });

    private void Shacks(params (float X, float Z, float Turn)[] places) { foreach (var (x, z, turn) in places) Shack(x, z, turn, s.Next(0.95f, 1.2f)); }

    // A hut of boards and sheets that somebody nailed together.
    private void Shack(float x, float z, float turn, float size = 1) => s.Within(Sketch.At(x, 0, z, turn), () =>
    {
        float w = s.Next(4, 5.4f) * size, d = s.Next(3.4f, 4.2f) * size, h = s.Next(2.7f, 3.4f) * size;
        s.Box(0, h / 2, 0, w, h, d, s.Pick(p.Planks[0], p.Planks[2], p.Sheets[1], p.Footing), Stuff.Wood, 0.14f);
        for (int i = 0; i < 2; i++) s.Box((i - 0.5f) * w * 0.5f, h * s.Next(0.35f, 0.6f), d / 2, w * 0.36f, h * s.Next(0.4f, 0.7f), 0.24f, s.Pick(p.Sheets), Stuff.Rust, 0.09f);
        s.Box(s.Next(-0.2f, 0.2f) * w, h * 0.38f, d / 2 + 0.06f, 1.1f, h * 0.72f, 0.3f, Dark, Stuff.Wood, 0.1f);
        bool lit = s.Chance(0.3);
        s.Box(w / 2, h * 0.58f, 0, 0.24f, 0.9f, 1.1f, lit ? Glow : Dark, lit ? Stuff.Glow : Stuff.Glass, 0.08f);
        Roof(Sketch.At(0, h + 0.35f, 0.2f, tilt: s.Next(0.14f, 0.24f)), w + 1, d + 1.4f, 1.9f);
        // Stones and a pipe hold the roof down.
        s.Tube(Sketch.At(-w * 0.28f, h + 1.1f, -d * 0.2f), 0.24f, 0.24f, 1.7f, Dark, Stuff.Metal, 6, 0.09f);
    });

    // Cloth or sheet on four posts above a stall.
    private void Awning(float x, float z, float turn) => s.Within(Sketch.At(x, 0, z, turn), () =>
    {
        float w = s.Next(4.4f, 5.6f), d = s.Next(3.4f, 4.2f), h = s.Next(2.8f, 3.4f);
        string cloth = s.Pick(p.Water[0], p.Water[0], p.Water[1], p.Trim, p.Sheets[0]);
        foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 }) Beam(new(a * w * 0.45f, 0, b * d * 0.42f), new(a * w * 0.45f, h - b * 0.35f, b * d * 0.42f), 0.2f, p.Planks[1]);
        for (int i = 0; i < 3; i++) s.Box(Sketch.At((i - 1) * w / 3, h + 0.2f + s.Next(-0.05f, 0.05f), 0, tilt: 0.18f), new(w / 3 + 0.05f, 0.18f, d + 0.8f), i == 1 ? p.Ripple : cloth, Stuff.Plaster, 0.12f);
        s.Box(0, 0.7f, 0.3f, w * 0.7f, 1.2f, 1.5f, p.Planks[0], Stuff.Wood, 0.11f);
        for (int i = 0; i < 3; i++) s.Box((i - 1) * w * 0.22f, 1.5f, 0.3f, 0.9f, 0.6f, 0.9f, s.Pick(Straw2, p.Leaves[0], p.Petals[1]), Stuff.Leaf, 0.08f);
    });

    private void Stack(float x, float z, float h, float r)
    {
        s.Box(x, 1.4f, z, r * 3.2f, 3.4f, r * 3.2f, p.Footing, Stuff.Plaster, 0.16f);
        s.Tube(Sketch.At(x, h / 2 + 1, z), r * 1.15f, r * 0.75f, h, p.Brick, Stuff.Brick, 10, 0.2f);
        foreach (float t in new[] { 0.3f, 0.62f }) s.Tube(Sketch.At(x, t * h + 1, z), r * (1.2f - 0.4f * t), r * (1.2f - 0.4f * t), 0.5f, Dark, Stuff.Metal, 10, 0.12f);
        s.Tube(Sketch.At(x, h + 0.8f, z), r * 0.95f, r * 0.95f, 1.2f, p.Footing, Stuff.Plaster, 10, 0.15f);
        s.Tube(Sketch.At(x, h + 1.45f, z), r * 0.6f, r * 0.6f, 0.2f, Dark, Stuff.Plain, 10, 0.06f);
    }

    private void Stove(float x, float z, float h)
    {
        s.Tube(Sketch.At(x, h / 2, z), 3, 3, h, p.Sheets[0], Stuff.Rust, 12, 0.2f);
        s.Tube(Sketch.At(x, h + 0.8f, z), 3, 1.9f, 1.6f, p.Sheets[2], Stuff.Rust, 12, 0.16f);
        s.Tube(Sketch.At(x, h + 2.1f, z), 1.9f, 0.4f, 1, p.Sheets[2], Stuff.Rust, 12, 0.14f);
        foreach (float t in new[] { 0.2f, 0.55f, 0.9f }) s.Tube(Sketch.At(x, t * h, z), 3.2f, 3.2f, 0.5f, p.Sheets[2], Stuff.Rust, 12, 0.13f);
    }

    private void Silo(float x, float z, float h)
    {
        s.Tube(Sketch.At(x, h / 2, z), 3.1f, 3.1f, h, p.Sheets[0], Stuff.Rust, 12, 0.19f);
        for (int i = 1; i < 5; i++) s.Tube(Sketch.At(x, h * i / 5, z), 3.22f, 3.22f, 0.3f, p.Sheets[1], Stuff.Rust, 12, 0.1f);
        s.Tube(Sketch.At(x, h + 1.1f, z), 3.4f, 0.5f, 2.3f, p.Sheets[2], Stuff.Rust, 12, 0.17f);
        foreach (float e in new[] { -0.4f, 0.4f }) s.Stroke(new(x + e, 0, z + 3.3f), new(x + e, h, z + 3.3f), 0.14f, 3);
    }

    private void Hopper(float x, float z, string color)
    {
        s.Tube(Sketch.At(x, 8, z), 1.2f, 3.3f, 4, p.Sheets[1], Stuff.Rust, 10, 0.16f);
        s.Tube(Sketch.At(x, 13, z), 3.3f, 3.3f, 6, color, Stuff.Rust, 10, 0.18f);
        s.Tube(Sketch.At(x, 16.7f, z), 3.6f, 0.8f, 1.6f, p.Sheets[2], Stuff.Rust, 10, 0.16f);
        foreach (int a in new[] { -1, 1 })
            foreach (int b in new[] { -1, 1 })
            {
                Beam(new(x + a * 2.7f, 0, z + b * 2.7f), new(x + a * 2.5f, 11, z + b * 2.5f), 0.45f, p.Planks[1]);
                Beam(new(x + a * 2.7f, 1, z + b * 2.7f), new(x - a * 2.6f, 9, z + b * 2.6f), 0.22f, p.Planks[1]);
            }
    }

    // Parts -----------------------------------------------------------------------------------------------------------

    private void Beam(Vector3 a, Vector3 b, float thick, string color) => s.Limb(a, b, thick / 2, thick / 2, color, Stuff.Rust, 4, Math.Clamp(thick * 0.3f, 0.08f, 0.16f));

    // Four legs with crossed braces.
    private void Lattice(float x, float z, float low, float high, float h, int levels, string color, float thick)
    {
        Vector3 P(int corner, float t)
        {
            float r = Mathf.Lerp(low, high, t);
            return new(x + (corner is 0 or 3 ? -r : r), t * h, z + (corner < 2 ? -r : r));
        }
        for (int c = 0; c < 4; c++)
        {
            int next = (c + 1) % 4;
            Beam(P(c, 0), P(c, 1), thick * 1.5f, color);
            for (int i = 0; i < levels; i++)
            {
                float a = (float)i / levels, b = (i + 1f) / levels;
                Beam(P(c, b), P(next, b), thick, color);
                Beam(P(i % 2 == 0 ? c : next, a), P(i % 2 == 0 ? next : c, b), thick * 0.7f, color);
            }
        }
    }

    // A roofed bridge for a belt between two places.
    private void Bridge(Vector3 a, Vector3 b, float wide)
    {
        Vector3 way = (b - a).Normalized(), side = way.Cross(Vector3.Up).Normalized(), up = side.Cross(way);
        var pose = new Transform3D(new Basis(way, up, side), (a + b) / 2);
        float length = a.DistanceTo(b);
        s.Within(pose, () =>
        {
            s.Box(0, 0, 0, length, wide * 0.8f, wide, p.Planks[0], Stuff.Wood, 0.17f);
            Roof(Sketch.At(0, wide * 0.5f, 0), length + 0.4f, wide + 0.8f, 3);
            int n = (int)(length / 3);
            for (int i = 0; i < n; i++)
                foreach (int e in new[] { -1, 1 })
                {
                    float x = (i + 0.5f - n / 2f) * length / n;
                    s.Box(x, 0.1f, e * wide / 2, 1.1f, wide * 0.32f, 0.2f, Dark, Stuff.Glass, 0.07f, 0.6f);
                    s.Box(x + length / n / 2, 0, e * wide / 2, 0.3f, wide * 0.85f, 0.3f, p.Sheets[2], Stuff.Rust, 0.08f);
                }
        });
        // Something has to carry it.
        for (float t = 0.3f; t < 0.95f; t += 0.35f)
            if (a.Lerp(b, t) is var at && at.Y is > 5 and < 24)
                foreach (int e in new[] { -1, 1 }) Beam(new Vector3(at.X, 0, at.Z) + side * e * wide * 0.8f, at + side * e * wide * 0.3f, 0.5f, p.Planks[1]);
    }

    // A thick pipe with flanges.
    private void Pipe(float r, string color, params Vector3[] by)
    {
        for (int i = 0; i + 1 < by.Length; i++)
        {
            s.Limb(by[i], by[i + 1], r, r, color, Stuff.Rust, 9, 0.18f);
            Vector3 way = (by[i + 1] - by[i]).Normalized();
            foreach (var at in new[] { by[i], by[i + 1], by[i].Lerp(by[i + 1], 0.5f) }) s.Limb(at - way * 0.3f, at + way * 0.3f, r * 1.22f, r * 1.22f, p.Planks[1], Stuff.Rust, 9, 0.13f);
        }
    }

    private void Trestle(float x, float z, bool whole)
    {
        foreach (int e in new[] { -1, 1 })
        {
            float h = whole || e > 0 ? 11 : 6.5f;
            s.Box(x + e * 2.4f, h / 2, z, 1.4f, h, 1.4f, p.Concrete[2], Stuff.Plaster, 0.17f);
            s.Box(x + e * 2.4f, 0.4f, z, 2.4f, 1.6f, 2.4f, p.Concrete[1], Stuff.Plaster, 0.13f);
        }
        if (whole) s.Box(x, 10.6f, z, 7.4f, 1.2f, 1.8f, p.Concrete[2], Stuff.Plaster, 0.17f);
        else s.Box(Sketch.At(x - 2.6f, 0.8f, z + 2.4f, 0.5f, 0.2f, 0.15f), new(5, 1.1f, 1.5f), p.Concrete[1], Stuff.Plaster, 0.14f);
    }

    // A wheel with spokes. Its axle points across the turn.
    private void Wheel(Vector3 at, float turn, float r) => s.Within(new Transform3D(new Basis(Vector3.Up, turn), at), () =>
    {
        const int n = 14;
        Vector3 P(int i, float k) => new(MathF.Cos(i * Mathf.Tau / n) * r * k, MathF.Sin(i * Mathf.Tau / n) * r * k, 0);
        for (int i = 0; i < n; i++) s.Limb(P(i, 1), P(i + 1, 1), r * 0.1f, r * 0.1f, Dark, Stuff.Metal, 4, 0.12f);
        for (int i = 0; i < n; i += 2) s.Limb(Vector3.Zero, P(i, 1), r * 0.045f, r * 0.045f, Models.Rust2, Stuff.Rust, 4, 0.07f);
        s.Tube(new(new Basis(Vector3.Right, Mathf.Pi / 2), Vector3.Zero), r * 0.2f, r * 0.2f, r * 0.5f, Dark, Stuff.Metal, 8, 0.1f);
    });

    // Rings around a middle from the outside in, each with its radius, its height and the color of the slope that leads to it.
    private void Rings(float x, float z, int seed, (float R, float Y, string Color)[] rings, float squeeze = 0.92f)
    {
        const int sides = 22;
        var own = new Random(seed);
        float[] bend = [.. Enumerable.Range(0, sides).Select(_ => 0.93f + 0.14f * own.NextSingle())];
        Vector3 P(int ring, int i) => new(x + MathF.Cos(i * Mathf.Tau / sides) * rings[ring].R * bend[i % sides], rings[ring].Y, z + MathF.Sin(i * Mathf.Tau / sides) * rings[ring].R * squeeze * bend[i % sides]);
        for (int k = 0; k + 1 < rings.Length; k++)
        {
            var corners = new List<Vector3>();
            for (int i = 0; i < sides; i++) corners.AddRange([P(k, i), P(k + 1, i), P(k + 1, i + 1), P(k, i), P(k + 1, i + 1), P(k, i + 1)]);
            s.Faces(corners, rings[k + 1].Color, Stuff.Leaf, 0.15f, 1, true);
        }
        var floor = new List<Vector3>();
        for (int i = 0; i < sides; i++) floor.AddRange([P(rings.Length - 1, i), new(x, rings[^1].Y, z), P(rings.Length - 1, i + 1)]);
        s.Faces(floor, rings[^1].Color, Stuff.Plaster, inked: 0);
    }

    // A heap that slid down on its own, with loose lumps at its foot.
    private void Heap(float x, float z, float r, float h, string color)
    {
        const int sides = 13;
        (float R, float Y)[] rings = [(1, 0), (0.72f, 0.3f), (0.4f, 0.72f), (0.13f, 0.98f)];
        var at = rings.Select(ring => Enumerable.Range(0, sides).Select(i =>
        {
            float a = i * Mathf.Tau / sides, k = ring.R * r * s.Next(0.86f, 1.14f);
            return new Vector3(x + MathF.Cos(a) * k, ring.Y * h * s.Next(0.92f, 1.08f) - 0.1f, z + MathF.Sin(a) * k);
        }).ToArray()).ToArray();
        var corners = new List<Vector3>();
        for (int k = 0; k + 1 < rings.Length; k++)
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                corners.AddRange([at[k][i], at[k + 1][i], at[k + 1][next], at[k][i], at[k + 1][next], at[k][next]]);
            }
        for (int i = 0; i < sides; i++) corners.AddRange([at[^1][i], new(x, h * 1.02f, z), at[^1][(i + 1) % sides]]);
        s.Faces(corners, color, Stuff.Leaf, 0.15f, 1, true);
        for (int i = 0; i < r * 1.6f; i++)
        {
            float a = s.Next(0, Mathf.Tau), far = s.Next(0.75f, 1.15f) * r;
            Lump(x + MathF.Cos(a) * far, h * 0.08f, z + MathF.Sin(a) * far, s.Next(0.4f, 1.1f), color);
        }
    }

    private void Lump(float x, float y, float z, float r, string color) =>
        s.Tube(Sketch.At(x, y + r * 0.2f, z, s.Next(0, 3), s.Next(-0.2f, 0.2f)), r, r * s.Next(0.4f, 0.7f), r * s.Next(0.8f, 1.2f), color, Stuff.Plaster, 6, 0.1f);

    private static Vector3 Across(Vector3[] line, int i) => (line[Math.Min(i + 1, line.Length - 1)] - line[Math.Max(i - 1, 0)]).Normalized().Cross(Vector3.Up);

    // A long hump along a line. A blunt one has a flat uneven back.
    private void Ridge(Vector3[] line, Func<int, float> half, Func<int, float> high, string color, Stuff stuff, float width, bool blunt = false)
    {
        (float Across, float Up)[] shape = blunt ? [(-1, 0), (-0.5f, 0.85f), (0.35f, 1), (1, 0)] : [(-1, 0), (0, 1), (1, 0)];
        Vector3 P(int i, int k) => line[i] + Across(line, i) * shape[k].Across * half(i) + Vector3.Up * shape[k].Up * high(i);
        var corners = new List<Vector3>();
        for (int i = 0; i + 1 < line.Length; i++)
            for (int k = 0; k + 1 < shape.Length; k++) corners.AddRange([P(i, k), P(i, k + 1), P(i + 1, k + 1), P(i, k), P(i + 1, k + 1), P(i + 1, k)]);
        s.Faces(corners, color, stuff, width, 0.8f, true);
    }

    private void Fence(params (float X, float Z)[] by)
    {
        for (int i = 0; i + 1 < by.Length; i++)
        {
            Vector3 a = new(by[i].X, 0, by[i].Z), b = new(by[i + 1].X, 0, by[i + 1].Z);
            int n = Math.Max(1, Mathf.RoundToInt(a.DistanceTo(b) / 2.8f));
            for (int j = 0; j < n; j++)
            {
                Vector3 from = a.Lerp(b, (float)j / n), to = a.Lerp(b, (j + 1f) / n);
                Beam(from, from + new Vector3(s.Next(-0.15f, 0.15f), s.Next(1.6f, 2), s.Next(-0.15f, 0.15f)), 0.3f, p.Planks[1]);
                // A board is missing here and there.
                foreach (float y in new[] { 0.7f, 1.35f }) if (!s.Chance(0.1)) Beam(from + Vector3.Up * (y + s.Next(-0.1f, 0.1f)), to + Vector3.Up * (y + s.Next(-0.1f, 0.1f)), 0.2f, p.Planks[0]);
            }
        }
    }

    // Poles with a sagging wire between them. The last number is the height.
    private void Wires(params (float X, float Z, float H)[] by)
    {
        for (int i = 0; i < by.Length; i++)
        {
            var (x, z, h) = by[i];
            Beam(new(x, 0, z), new(x + 0.2f, h, z), 0.34f, p.Planks[1]);
            Beam(new(x - 1, h - 0.7f, z), new(x + 1.2f, h - 0.7f, z), 0.22f, p.Planks[1]);
            if (i == 0) continue;
            Vector3 a = new(by[i - 1].X, by[i - 1].H - 0.6f, by[i - 1].Z), b = new(x, h - 0.6f, z), low = (a + b) / 2 + Vector3.Down * 1.6f;
            s.Stroke(a, low, 0.1f, 3);
            s.Stroke(low, b, 0.1f, 3);
        }
    }

    private void Cart(Vector3 at, float turn, string load) => s.Within(Sketch.At(at.X, at.Y, at.Z, turn), () =>
    {
        s.Box(0, 1.2f, 0, 2.6f, 1.2f, 1.7f, p.Sheets[2], Stuff.Rust, 0.12f);
        s.Tube(Sketch.At(0, 2, 0), 1.1f, 0.3f, 0.8f, load, Stuff.Leaf, 7, 0.09f);
        s.Box(0, 0.4f, 0, 2.2f, 0.5f, 1.9f, Dark, Stuff.Metal, 0.09f);
    });

    // The body of an old car.
    private void Hulk(float x, float z, float turn) => s.Within(Sketch.At(x, 0, z, turn, s.Next(-0.05f, 0.05f), s.Next(-0.08f, 0.08f)), () =>
    {
        string color = s.Pick(p.Sheets[2], p.Sheets[1], p.Water[0]);
        s.Box(0, 1.1f, 0, 5, 1.3f, 2.3f, color, Stuff.Rust, 0.14f);
        s.Box(-0.4f, 2.2f, 0, 2.5f, 1.1f, 2, color, Stuff.Rust, 0.13f);
        s.Box(-0.4f, 2.2f, 0, 2.2f, 0.7f, 2.1f, Dark, Stuff.Glass, 0.07f);
    });

    // Barrels, crates and boards around a place. The last number says how many.
    private void Clutter(params (float X, float Z, int Count)[] places)
    {
        foreach (var (x, z, count) in places)
            for (int i = 0; i < count; i++)
            {
                float a = i * 2.4f, r = 1.1f * MathF.Sqrt(i + 0.3f), px = x + MathF.Cos(a) * r * 1.3f, pz = z + MathF.Sin(a) * r * 1.3f;
                if (i % 2 == 0) s.Tube(Sketch.At(px, 0.9f, pz), 0.7f, 0.7f, 1.8f, s.Pick(p.Sheets[2], p.Sheets[1], p.Water[0]), Stuff.Rust, 8, 0.1f);
                else s.Box(Sketch.At(px, 0.75f, pz, s.Next(0, 3)), new(1.7f, 1.5f, 1.5f), p.Planks[0], Stuff.Wood, 0.11f);
            }
    }

    // Dead trees at the edge. The last number is the height.
    private void Snags(params (float X, float Z, float H)[] places)
    {
        foreach (var (x, z, h) in places)
        {
            Vector3 root = new(x, -0.2f, z), top = root + new Vector3(s.Next(-1, 1), h, s.Next(-1, 1));
            s.Limb(root, top, h * 0.05f, h * 0.02f, p.Bark, Stuff.Wood, 5, 0.12f);
            for (int i = 0; i < 6; i++)
            {
                Vector3 from = root.Lerp(top, s.Next(0.4f, 0.95f)), to = from + new Vector3(s.Next(-0.35f, 0.35f), s.Next(0.08f, 0.3f), s.Next(-0.35f, 0.35f)) * h;
                s.Limb(from, to, h * 0.018f, h * 0.008f, p.Bark, Stuff.Wood, 4, 0.08f);
                s.Stroke(to, to + new Vector3(s.Next(-0.12f, 0.12f), s.Next(0, 0.12f), s.Next(-0.12f, 0.12f)) * h, 0.14f, 1);
            }
        }
    }

    // Stones around the edge of the yard.
    private void Boulders(int count, string color)
    {
        for (int i = 0; i < count; i++)
        {
            float a = (i + s.Next(0, 0.8f)) * Mathf.Tau / count, r = s.Next(36, 41), size = s.Next(0.7f, 1.9f);
            Lump(MathF.Cos(a) * r, 0, MathF.Sin(a) * r, size, color);
            if (s.Chance(0.5)) Lump(MathF.Cos(a) * r + size * 1.2f, 0, MathF.Sin(a) * r + size * 0.5f, size * 0.55f, color);
        }
    }
}
