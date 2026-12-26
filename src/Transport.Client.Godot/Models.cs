using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Simulation;
using Resource = Transport.Simulation.Resource;

// The drawings themselves. Trains face positive x.
internal static class Models
{
    // Trains, signals and rails look the same on every map. The rest takes its colors from a palette.
    private const string Dark = "2d2430", Cream = "dcc8a0", Rust = "a8583c", Rust2 = "84473a", Tie = "7a6153", Plinth = "bfae98", Glow = "ffd873";

    // A vehicle fills 12.5 of its 13 metres.
    private static Sketch Vehicle(int seed) => new(seed) { Wobble = 0.025f, Frame = new(Basis.FromScale(new(1.18f, 1.2f, 1.42f)), Vector3.Zero) };

    private static void Bogie(Sketch s, float x)
    {
        s.Box(x, 0.62f, 0, 2.3f, 0.3f, 1.7f, Dark, inked: 0.7f);
        foreach (int side in new[] { -1, 1 })
        {
            foreach (float q in new[] { -0.75f, 0.75f })
            {
                s.Tube(Sketch.At(x + q, 0.5f, side * 0.8f, tilt: Mathf.Pi / 2), 0.44f, 0.44f, 0.16f, Dark, Stuff.Metal, sides: 12, width: 0.08f);
                s.Tube(Sketch.At(x + q, 0.5f, side * 0.84f, tilt: Mathf.Pi / 2), 0.16f, 0.16f, 0.2f, Rust, sides: 6, width: 0.05f);
            }
            s.Box(x, 0.62f, side * 0.95f, 1.9f, 0.18f, 0.1f, Rust2);
        }
    }

    public static (ArrayMesh Near, ArrayMesh Far) Engine(string body, string roof)
    {
        var s = Vehicle(40);
        s.Own = body;
        Bogie(s, -3);
        Bogie(s, 3);
        s.Box(0, 1.05f, 0, 10.4f, 0.35f, 2.5f, Dark, Stuff.Metal, width: 0.13f);
        s.Box(0, 1.32f, 0, 10.4f, 0.22f, 2.56f, Cream, Stuff.Metal);
        s.Box(1.9f, 2.3f, 0, 6, 1.75f, 1.8f, body, Stuff.Rust, 0.15f);
        s.Box(1.9f, 3.24f, 0, 5.6f, 0.16f, 1.5f, body, Stuff.Metal);
        foreach (int side in new[] { -1, 1 })
        {
            for (int i = 0; i < 7; i++)
            {
                float x = -0.55f + i * 0.8f;
                s.Box(x, 2.25f, side * 0.92f, 0.66f, 1.3f, 0.05f, body, Stuff.Rust, 0.06f);
                for (int j = 0; j < 5 && i % 2 == 1; j++) s.Stroke(new(x - 0.2f, 1.95f + j * 0.14f, side * 0.97f), new(x + 0.2f, 1.95f + j * 0.14f, side * 0.97f), 0.07f);
            }
            s.Box(-3.05f, 3.35f, side * 1.21f, 0.85f, 0.85f, 0.06f, Glow, Stuff.Glow);
            s.Box(-1.95f, 3.35f, side * 1.21f, 0.8f, 0.85f, 0.06f, Dark, Stuff.Glass);
            s.Box(-1.95f, 2.2f, side * 1.22f, 0.7f, 1.1f, 0.05f, body, Stuff.Metal, width: 0.07f);
            s.Box(-1.22f, 3.45f, side * 0.65f, 0.06f, 0.8f, 0.75f, Dark, Stuff.Glass);
            for (int i = 0; i < 8; i++) s.Stroke(new(-1 + i * 0.85f, 1.4f, side * 1.22f), new(-1 + i * 0.85f, 2.2f, side * 1.22f), 0.09f);
            s.Stroke(new(-1.1f, 2.2f, side * 1.22f), new(2.2f, 2.2f, side * 1.22f), 0.09f);
            s.Stroke(new(2.1f, 2.2f, side * 1.22f), new(5.1f, 2.2f, side * 1.22f), 0.09f);
            s.Tube(Sketch.At(4.97f, 2.75f, side * 0.5f, roll: Mathf.Pi / 2), 0.17f, 0.17f, 0.14f, Glow, Stuff.Glow, 9);
            s.Tube(Sketch.At(5.4f, 1.1f, side * 0.8f, roll: Mathf.Pi / 2), 0.2f, 0.2f, 0.25f, Dark, Stuff.Metal, sides: 9);
        }
        s.Box(-2.5f, 2.8f, 0, 2.5f, 2.75f, 2.4f, body, Stuff.Rust, 0.15f);
        s.Box(-2.5f, 4.25f, 0, 3, 0.2f, 2.75f, roof, Stuff.Metal, width: 0.14f);
        s.Box(-4.4f, 2.1f, 0, 1.4f, 1.35f, 1.7f, body, Stuff.Rust, 0.13f);
        s.Tube(Sketch.At(3.1f, 3.65f, 0), 0.26f, 0.22f, 0.8f, Dark, Stuff.Metal, sides: 9);
        s.Tube(Sketch.At(0.4f, 3.4f, 0), 0.32f, 0.32f, 0.3f, Dark, Stuff.Metal, sides: 9);
        s.Box(1.7f, 3.4f, 0, 1, 0.3f, 0.9f, Dark, Stuff.Metal);
        s.Box(5.2f, 0.95f, 0, 0.2f, 0.7f, 2.5f, Rust);
        return s.Both(false);
    }

    // What lies on a loaded wagon.
    public static ArrayMesh Load(Resource kind)
    {
        var s = Vehicle(42 + (int)kind);
        if (kind == Resource.Steel)
            for (int i = 0; i < 6; i++) s.Box(Sketch.At(s.Next(-0.3f, 0.3f), 1.6f + i / 3 * 0.42f, (i % 3 - 1) * 0.72f), new(9, 0.38f, 0.6f), i % 2 == 0 ? "8fa0a8" : "7a8b95", Stuff.Metal, 0.08f);
        else if (kind == Resource.Scrap)
            for (int i = 0; i < 16; i++) Junk(s, s.Next(-4.4f, 4.4f), 1.7f + s.Next(0, 0.9f), s.Next(-0.7f, 0.7f), s.Next(0.7f, 1.7f));
        else
            foreach (float x in new[] { -3.3f, 0, 3.3f })
                s.Tube(Sketch.At(x + s.Next(-0.2f, 0.2f), 2.1f, 0, s.Next(0, 3)), 1.75f, 0.5f, 1.1f, Heap(kind), Stuff.Plain, 8, 0.1f);
        return s.Both(false).Near;
    }
    private static void Junk(Sketch s, float x, float y, float z, float size) =>
        s.Box(Sketch.At(x, y, z, s.Next(0, 3), s.Next(-0.7f, 0.7f), s.Next(-0.7f, 0.7f)), new(size, size * s.Next(0.15f, 0.5f), size * s.Next(0.4f, 0.8f)), s.Pick("9b6a50", "7d8790", "84473a", "6b6470"), Stuff.Rust, 0.08f, 0.8f);
    private static string Heap(Resource kind) => kind == Resource.Coal ? "3b3540" : "7a5a48";

    public static (ArrayMesh Near, ArrayMesh Far) Wagon(WagonKind kind)
    {
        var s = Vehicle(41);
        Bogie(s, -3.4f);
        Bogie(s, 3.4f);
        s.Box(0, 1.05f, 0, 10.4f, 0.32f, 2.3f, Dark, Stuff.Metal, width: 0.13f);
        for (float x = -5.1f; x < 5.2f; x += 0.46f)
            s.Box(Sketch.At(x + s.Next(-0.03f, 0.03f), 1.3f + s.Next(0, 0.05f), s.Next(-0.05f, 0.05f), s.Next(-0.02f, 0.02f)), new(0.42f, 0.14f, 2.5f), s.Pick("b8987a", "b8987a", "c9ab88", "9c7d66"), Stuff.Wood, 0.06f, 0.8f);
        if (kind == WagonKind.Covered)
        {
            // A body of boards with a sliding door under a round roof.
            s.Box(0, 2.6f, 0, 10.2f, 2.5f, 2.4f, "8a4a38", Stuff.Wood, 0.15f);
            s.Box(0, 4, 0, 10.7f, 0.35f, 2.2f, "6b6470", Stuff.Metal, width: 0.13f);
            s.Box(0, 3.85f, 0, 10.8f, 0.25f, 2.8f, "57505c", Stuff.Metal, width: 0.13f);
            foreach (int side in new[] { -1, 1 })
            {
                s.Box(0.2f, 2.55f, side * 1.24f, 2.6f, 2.2f, 0.1f, "a8644a", Stuff.Wood, 0.12f);
                foreach (float x in new[] { -4.9f, -2.9f, 3.1f, 4.9f }) s.Box(x, 2.6f, side * 1.22f, 0.16f, 2.4f, 0.1f, Rust2, Stuff.Rust, 0.08f);
            }
            return s.Both(false);
        }
        if (kind == WagonKind.Open)
        {
            // Iron walls that keep loose goods in.
            foreach (int side in new[] { -1, 1 })
            {
                s.Box(0, 1.95f, side * 1.2f, 10.3f, 1.3f, 0.14f, "6f8478", Stuff.Rust, 0.14f);
                for (int i = -2; i <= 2; i++) s.Box(i * 2.4f, 1.95f, side * 1.3f, 0.18f, 1.35f, 0.12f, "566a60", Stuff.Rust, 0.08f);
                s.Box(side * 5.1f, 1.95f, 0, 0.14f, 1.3f, 2.4f, "6f8478", Stuff.Rust, 0.12f);
            }
            return s.Both(false);
        }
        foreach (int side in new[] { -1, 1 })
        {
            for (int i = -2; i <= 2; i++) s.Box(Sketch.At(i * 2.4f, 1.9f, side * 1.22f, roll: s.Next(-0.05f, 0.05f)), new(0.16f, 1.3f, 0.13f), Rust2, Stuff.Rust, 0.08f);
            s.Box(side * 5.1f, 1.85f, 0, 0.14f, 1.1f, 2.4f, Rust, Stuff.Rust, 0.12f);
        }
        return s.Both(false);
    }

    // The houses of a city in the order in which they are built. The first four are there from the start.
    private static readonly (float X, float Z, float W, float H, float D)[] Houses =
    [
        (-22, -14, 14, 30, 12), (24, 3, 14, 24, 13), (-10, 24, 18, 14, 11), (-4, -22, 16, 20, 11), (-25, 6, 12, 16, 14), (16, -18, 12, 36, 12), (13, 23, 13, 28, 12),
        (-10.5f, -9, 7, 12, 9), (11, 10, 8, 15, 8), (-12, 9, 8, 20, 10), (10, -5, 7, 11, 9), (27, -13, 8, 17, 8), (1.5f, 14, 8, 10, 6), (26, 16, 8, 21, 8)
    ];
    // After this many steps a city looks the same.
    public const int CityLooks = 10;
    private static int Homes(int size) => 4 + Math.Min(size, CityLooks);
    // The tops of chimneys that smoke. One more every other step.
    public static IEnumerable<Vector3> Chimneys(int size) => Houses.Take((Math.Min(size, CityLooks) + 1) / 2).Select(h => new Vector3(h.X + h.W * 0.2f, h.H + 4.2f, h.Z - h.D * 0.15f));

    // A flat lump of smoke, one metre wide before it is stretched.
    public static (ArrayMesh Near, ArrayMesh Far) Puff(Palette p)
    {
        var s = new Sketch(71) { Wobble = 0.04f, Own = p.Footing };
        s.Tube(Sketch.At(0, -0.22f, 0), 0.3f, 0.5f, 0.3f, p.Footing, Stuff.Plain, 8, 0.12f, 0.7f);
        s.Tube(Sketch.At(0, 0.13f, 0), 0.5f, 0.24f, 0.4f, p.Footing, Stuff.Plain, 8, 0.12f, 0.7f);
        return s.Both(true);
    }

    // Everything of an actor stands within 38 m of its middle. Track keeps farther away.
    public static (ArrayMesh Near, ArrayMesh Far) Actor(Palette p, ActorKind kind, int size = 0)
    {
        var s = new Sketch(60 + (int)kind) { Wobble = 0.12f, Own = p.Footing };
        switch (kind)
        {
            case ActorKind.CoalMine: Mine(Resource.Coal, 30, -1); break;
            case ActorKind.IronMine: Mine(Resource.Iron, 19, 1); break;
            case ActorKind.Steelworks: Works(); break;
            case ActorKind.City: Town(); break;
            case ActorKind.Farm: Farm(true); break;
            case ActorKind.OwnFarm: Farm(false); break;
            case ActorKind.ScrapPile: Scrap(); break;
            default: Wreck(); break;
        }
        return s.Both(true);

        // A coal mine has one tall tower. An iron mine is lower, wide and red, with two hoppers.
        void Mine(Resource resource, float tower, int side)
        {
            bool coal = resource == Resource.Coal;
            House(-14, side * 13, 22, 12, 15, p.Brick, 2);
            House(17, side * 18, 14, 8, 10, p.Planks[0], 1);
            // The tower with its winding wheel leans over the shaft.
            foreach (int x in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 }) s.Limb(new(6 + x * 6, 0, z * 5 - side * 6), new(6 + x * 2, tower, z * 2 - side * 6), 0.8f, 0.6f, p.Sheets[2], Stuff.Rust, 5, 0.18f);
            for (int i = 1; i < 4; i++)
            {
                float y = tower * i / 4, wide = 12 - 8f * i / 4;
                s.Box(6, y, -side * 6, wide + 1, 0.7f, wide * 0.85f, p.Planks[1], Stuff.Rust, 0.16f);
            }
            s.Box(6, tower, -side * 6, 7, 1, 6, p.Trim, Stuff.Wood, 0.18f);
            s.Tube(Sketch.At(6, tower + 3.2f, -side * 6, tilt: Mathf.Pi / 2), 3.4f, 3.4f, 0.9f, Dark, Stuff.Metal, 14, 0.2f);
            s.Limb(new(6, tower + 2, -side * 6), new(-12, 13, side * 10), 0.35f, 0.35f, Dark, Stuff.Metal, 4, 0.1f);
            // A covered belt carries everything to the heaps.
            s.Limb(new(6, tower * 0.45f, -side * 6), new(-22, 9, -side * 18), 1.7f, 1.7f, p.Sheets[0], Stuff.Rust, 4, 0.16f);
            foreach (var (x, z, r) in coal ? [(-24f, -20f, 9f), (-10, -25, 7), (-30, -8, 6)] : new[] { (-24f, -20f, 8f), (-6, -26, 6) })
                s.Tube(Sketch.At(x, r * 0.4f, side * z, s.Next(0, 3)), r, r * 0.15f, r * 0.8f, Heap(resource), Stuff.Plain, 9, 0.16f);
            if (coal) return;
            foreach (float x in new[] { 20f, 30f })
            {
                s.Tube(Sketch.At(x, 9, -side * 14), 2, 4.6f, 5, p.Sheets[2], Stuff.Rust, 10, 0.16f);
                s.Tube(Sketch.At(x, 15, -side * 14), 4.6f, 4.6f, 7, p.Sheets[0], Stuff.Rust, 10, 0.18f);
                for (int i = 0; i < 4; i++) s.Limb(new(x + (i % 2 * 2 - 1) * 3, 0, -side * 14 + (i / 2 * 2 - 1) * 3), new(x + (i % 2 * 2 - 1) * 3, 12, -side * 14 + (i / 2 * 2 - 1) * 3), 0.4f, 0.4f, p.Planks[1], Stuff.Rust);
            }
        }

        // Furnaces, a hall with a toothed roof and three chimneys.
        void Works()
        {
            s.Box(-5, 7, 14, 46, 14, 20, p.Brick, Stuff.Brick, 0.2f);
            for (int i = 0; i < 5; i++)
                s.Box(Sketch.At(-23.5f + i * 9.2f, 14.6f, 14, roll: 0.42f), new(9.4f, 0.7f, 21), p.Sheets[i % 3], Stuff.Rust, 0.18f);
            for (int i = 0; i < 6; i++) s.Box(-23 + i * 7.2f, 7, 3.9f, 4, 7, 0.4f, i is 1 or 4 ? Glow : Dark, i is 1 or 4 ? Stuff.Glow : Stuff.Glass, 0.14f);
            foreach (float x in new[] { -14f, 6f })
            {
                s.Tube(Sketch.At(x, 5, -13), 7.4f, 6.2f, 10, p.Planks[1], Stuff.Rust, 12, 0.2f);
                s.Tube(Sketch.At(x, 15.5f, -13), 6.2f, 3.6f, 11, p.Sheets[2], Stuff.Rust, 12, 0.2f);
                s.Tube(Sketch.At(x, 23.5f, -13), 3.8f, 3.8f, 5, Dark, Stuff.Metal, 12, 0.18f);
                s.Box(x, 2.4f, -20.2f, 4, 3.4f, 0.8f, Glow, Stuff.Glow, 0.14f);
                s.Limb(new(x, 25, -13), new(x + 9, 14, 6), 1.2f, 1.2f, p.Sheets[1], Stuff.Rust, 6, 0.16f);
            }
            for (int i = 0; i < 3; i++)
            {
                s.Tube(Sketch.At(24 + i * 0.6f, 19, -14 + i * 13), 2.6f, 1.9f, 38 - i * 5, p.Brick, Stuff.Brick, 10, 0.2f);
                s.Tube(Sketch.At(24 + i * 0.6f, 37.5f - i * 2.5f, -14 + i * 13), 2.4f, 2.4f, 1.4f, p.Footing, Stuff.Plaster, 10, 0.16f);
            }
        }

        // Rows of crops around a barn. The large farm has a second barn and two silos.
        void Farm(bool large)
        {
            Barn(-10, -12, 20, 12);
            if (large)
            {
                Barn(16, -16, 16, 11);
                foreach (float x in new[] { -28f, -21 })
                {
                    s.Tube(Sketch.At(x, 9, 4), 3.2f, 3.2f, 18, p.Sheets[0], Stuff.Rust, 10, 0.18f);
                    s.Tube(Sketch.At(x, 19, 4), 3.4f, 0.6f, 2.4f, p.Sheets[1], Stuff.Rust, 10, 0.16f);
                }
            }
            else House(17, -10, 9, 7, 8, p.Planks[0], 1);
            for (int row = 0; row < (large ? 7 : 5); row++)
            {
                float z = 7 + row * 4, half = MathF.Sqrt(36 * 36 - z * z) * (large ? 1 : 0.62f), first = large ? Math.Max(-half, -16) : -half;
                s.Box((first + half) / 2, 0.25f, z, half - first, 0.5f, 2.6f, p.Planks[2], Stuff.Plain, 0.12f);
                for (float x = first + 1; x < half - 1; x += 1.7f)
                    s.Box(Sketch.At(x, 1.1f, z + s.Next(-0.3f, 0.3f), s.Next(-0.3f, 0.3f), s.Next(-0.12f, 0.12f)), new(1.1f, s.Next(1, 1.7f), 1.5f), row % 2 == 0 ? "d9b25a" : "c79c48", Stuff.Leaf, 0.08f, 0.6f);
            }
        }

        void Barn(float x, float z, float w, float d)
        {
            s.Box(x, 4.2f, z, w, 7.4f, d, "a8583c", Stuff.Wood, 0.2f);
            float slope = 0.62f, reach = d / 2 + 0.8f;
            foreach (int side in new[] { -1, 1 })
                s.Box(Sketch.At(x, 7.8f + reach * MathF.Tan(slope) / 2, z + side * reach / 2, tilt: side * slope), new(w + 1.4f, 0.6f, reach / MathF.Cos(slope)), p.Sheets[side < 0 ? 0 : 1], Stuff.Rust, 0.18f);
            s.Box(x, 9.2f, z, w - 0.4f, 2.8f, d * 0.42f, "a8583c", Stuff.Wood, 0.14f);
            s.Box(x, 3.2f, z + d / 2 + 0.1f, 5, 5.4f, 0.3f, Dark, Stuff.Wood, 0.14f);
            foreach (int e in new[] { -1, 1 }) s.Box(x + e * w * 0.35f, 4.4f, z + d / 2 + 0.1f, 1.8f, 1.8f, 0.3f, e < 0 ? Glow : Dark, e < 0 ? Stuff.Glow : Stuff.Glass, 0.1f);
        }

        // Heaps of plates, beams and barrels.
        void Scrap()
        {
            foreach (var (x, z, r) in new[] { (-10f, -6f, 13f), (12, 6, 11), (-4, 17, 8), (16, -16, 7) })
            {
                s.Tube(Sketch.At(x, r * 0.25f, z, s.Next(0, 3)), r, r * 0.25f, r * 0.5f, Rust2, Stuff.Rust, 9, 0.16f);
                for (int i = 0; i < r * 4; i++)
                {
                    float a = s.Next(0, Mathf.Tau), far = s.Next(0, 1);
                    Junk(s, x + MathF.Cos(a) * far * r, r * 0.55f * (1 - far * 0.9f) + 0.3f, z + MathF.Sin(a) * far * r, s.Next(2, 5));
                }
            }
            for (int i = 0; i < 5; i++) s.Limb(new(s.Next(-14, 14), 2, s.Next(-10, 10)), new(s.Next(-16, 16), s.Next(8, 13), s.Next(-12, 12)), 0.4f, 0.4f, p.Sheets[2], Stuff.Rust, 4, 0.12f);
        }

        // A huge machine that broke in two. Its ribs stand open.
        void Wreck()
        {
            s.Box(Sketch.At(-16, 6, -2, 0.12f, 0.16f, -0.1f), new(28, 11, 13), p.Sheets[2], Stuff.Rust, 0.22f);
            s.Box(Sketch.At(-22, 14, -3, 0.12f, 0.16f, -0.1f), new(11, 8, 10), p.Sheets[0], Stuff.Rust, 0.2f);
            s.Box(Sketch.At(-27.2f, 15, -3, 0.12f, 0.16f, -0.1f), new(1, 3, 7), Dark, Stuff.Glass, 0.14f);
            for (int i = 0; i < 5; i++)
            {
                float x = 3 + i * 5.2f, high = 11.5f - i * 1.4f, z = 3 + i * 0.8f;
                s.Limb(new(x, 0, z - 6), new(x + 0.8f, high, z - 4.5f), 0.7f, 0.5f, p.Planks[1], Stuff.Rust, 5, 0.16f);
                s.Limb(new(x, 0, z + 6), new(x + 0.8f, high, z + 4.5f), 0.7f, 0.5f, p.Planks[1], Stuff.Rust, 5, 0.16f);
                if (i % 2 == 0) s.Limb(new(x + 0.8f, high, z - 4.5f), new(x + 0.8f, high, z + 4.5f), 0.5f, 0.5f, p.Planks[1], Stuff.Rust, 5, 0.16f);
            }
            foreach (var (x, z) in new[] { (-24f, 9f), (-12, 10), (14, 18), (24, -14) })
                s.Tube(Sketch.At(x, 2.4f, z, 0.3f, tilt: x < 0 ? Mathf.Pi / 2 : 0.2f), 4, 4, 1.8f, Dark, Stuff.Metal, 14, 0.2f);
            s.Limb(new(-10, 11, -2), new(2, 26, -9), 1.5f, 1.1f, p.Sheets[1], Stuff.Rust, 8, 0.2f);
            for (int i = 0; i < 16; i++) Junk(s, s.Next(-28, 30), 0.8f, s.Next(-22, 22), s.Next(1.6f, 3.6f));
        }

        // Blocks of flats of different heights around a water tower. Each step of growth adds one and lights more windows.
        void Town()
        {
            for (int i = 0; i < Homes(size); i++)
            {
                // Every house keeps its color and its lamps while the city grows.
                var own = new Random(100 + i);
                var (x, z, w, h, d) = Houses[i];
                House(x, z, w, h, d, new[] { p.Footing, p.Concrete[3], p.Brick }[own.Next(3)], Math.Max(2, (int)(h / 6)), () => own.NextDouble() < 0.06 + 0.045 * Math.Min(size, CityLooks));
            }
            foreach (int x in new[] { -1, 1 })
                foreach (int z in new[] { -1, 1 }) s.Limb(new(x * 4, 0, z * 4 + 2), new(x * 3, 17, z * 3 + 2), 0.55f, 0.5f, p.Planks[1], Stuff.Rust, 5, 0.16f);
            s.Tube(Sketch.At(0, 21, 2), 5.4f, 5.4f, 8, p.Sheets[2], Stuff.Rust, 12, 0.2f);
            s.Tube(Sketch.At(0, 26.4f, 2), 5.8f, 0.6f, 3, p.Sheets[1], Stuff.Rust, 12, 0.18f);
        }

        // Walls on a footing, a flat roof with an edge and rows of windows on the two long sides.
        void House(float x, float z, float w, float h, float d, string color, int floors, Func<bool>? lamp = null)
        {
            s.Box(x, 0.4f, z, w + 1.4f, 2.4f, d + 1.4f, p.Footing, Stuff.Plaster, 0.16f);
            s.Box(x, h / 2 + 1, z, w, h, d, color, color == p.Brick ? Stuff.Brick : color == p.Planks[0] ? Stuff.Wood : Stuff.Plaster, 0.2f);
            s.Box(x, h + 1.3f, z, w + 0.9f, 0.9f, d + 0.9f, p.Sheets[1], Stuff.Rust, 0.18f);
            s.Box(x + w * 0.2f, h + 2.8f, z - d * 0.15f, 2.6f, 2.6f, 2.6f, p.Brick, Stuff.Brick, 0.14f);
            int columns = Math.Max(2, (int)(w / 4));
            for (int floor = 0; floor < floors; floor++)
                for (int i = 0; i < columns; i++)
                    foreach (int e in new[] { -1, 1 })
                    {
                        bool lit = lamp?.Invoke() ?? s.Chance(0.14);
                        s.Box(x + (i + 0.5f - columns / 2f) * w / columns, 1 + h * (floor + 0.5f) / floors, z + e * d / 2, w / columns * 0.5f, h / floors * 0.48f, 0.4f, lit ? Glow : Dark, lit ? Stuff.Glow : Stuff.Glass, 0.1f, 0.7f);
                    }
        }
    }

    // A platform beside the track. Trains stop in its middle.
    public static (ArrayMesh Near, ArrayMesh Far) Platform(Palette p)
    {
        var s = new Sketch(66) { Wobble = 0.05f, Own = p.Footing };
        s.Box(0, 0.7f, 0, 30, 1.4f, 4.4f, p.Footing, Stuff.Plaster, 0.16f);
        s.Box(0, 1.5f, -2, 30, 0.25f, 0.6f, p.Trim, Stuff.Wood, 0.1f);
        foreach (float x in new[] { -9f, 0, 9f }) s.Limb(new(x, 1.4f, 1), new(x, 6.4f, 1), 0.28f, 0.24f, Rust2, Stuff.Rust, 5, 0.12f);
        s.Box(Sketch.At(0, 6.6f, 0.4f, tilt: 0.14f), new(22, 0.35f, 4.6f), p.Sheets[2], Stuff.Rust, 0.16f);
        foreach (float x in new[] { -5f, 4.5f }) s.Box(x, 2.3f, 1.2f, 2.2f, 1.8f, 1.8f, p.Planks[0], Stuff.Wood, 0.12f);
        return s.Both(true);
    }

    // Fifteen metres long and open towards positive x, where trains come out.
    public static (ArrayMesh Near, ArrayMesh Far) Shed(Palette p)
    {
        var s = new Sketch(12) { Wobble = 0.07f };
        const float half = 3.5f, wall = 5.4f, rise = 2.5f, reach = 4.3f;
        float slope = MathF.Atan2(rise, half), long2 = MathF.Sqrt(half * half + rise * rise) * reach / half;
        foreach (int side in new[] { -1, 1 })
        {
            s.Box(0, 0.35f, side * half, 15.2f, 0.8f, 0.9f, p.Footing, Stuff.Plaster, 0.12f);
            Planks(15, 0, Sketch.At(0, 0.6f, side * half, side < 0 ? Mathf.Pi : 0));
            foreach (float x in new[] { -4.6f, 0, 4.6f }) Window(Sketch.At(x, 3.2f, side * (half + 0.1f), side < 0 ? Mathf.Pi : 0), x == 0);
            // Boards under the sheets show where one is missing.
            s.Box(Sketch.At(0, 0.6f + wall + rise / 2 - 0.35f, side * reach / 2, tilt: side * slope), new(15.6f, 0.12f, long2), p.Planks[1], Stuff.Wood, 0.12f, 0.6f);
            for (int i = 0; i < 9; i++)
                for (int row = 0; row < 2; row++)
                {
                    if (s.Chance(0.1)) continue;
                    float t = row == 0 ? 0.74f : 0.27f;
                    var pose = new Transform3D(new Basis(new Vector3(side, 0, 0), new Vector3(0, MathF.Sin(slope), -side * MathF.Cos(slope)), new Vector3(0, MathF.Cos(slope), side * MathF.Sin(slope))),
                        new Vector3(-7 + i * 1.75f + s.Next(-0.1f, 0.1f), 0.6f + wall + rise - rise * reach / half * (1 - t) + 0.02f + (1 - row) * 0.09f + s.Next(0, 0.06f), side * reach * (1 - t)));
                    s.Sheet(pose, 1.95f, long2 / 2 + 0.3f, s.Pick(p.Sheets[0], p.Sheets[1], p.Sheets[2], p.Sheets[0]), s.Chance(0.3) ? 0.3f : 0.05f);
                }
            // The gate has a frame but no doors.
            s.Box(Sketch.At(7.5f, 3, side * 2.9f), new(0.5f, 5.2f, 0.5f), p.Trim, Stuff.Wood, 0.13f);
        }
        Planks(half * 2, rise, Sketch.At(-7.4f, 0.6f, 0, -Mathf.Pi / 2));
        s.Box(7.5f, 5.7f, 0, 0.5f, 0.6f, 6.4f, p.Trim, Stuff.Wood, 0.13f);
        s.Within(Sketch.At(7.4f, 6, 0, Mathf.Pi / 2), () => Boards(half * 2, 0, rise));
        s.Box(0, 0.6f + wall + rise + 0.12f, 0, 15.8f, 0.2f, 0.5f, Rust2, Stuff.Rust, 0.12f);
        s.Box(-3.5f, 9.1f, -1.4f, 1.1f, 2.4f, 1.1f, p.Brick, Stuff.Brick, 0.12f);
        s.Box(-3.5f, 10.4f, -1.4f, 1.4f, 0.25f, 1.4f, p.Footing);
        return s.Both(true);

        void Planks(float width, float gable, Transform3D pose) => s.Within(pose, () =>
        {
            Boards(width, wall, gable);
            // Darkness behind the gaps.
            s.Box(0, wall / 2, -0.16f, width - 0.2f, wall, 0.08f, Dark, inked: 0);
        });

        void Boards(float width, float height, float gable)
        {
            for (float x = -width / 2; x < width / 2 - 0.1f;)
            {
                float w = Math.Min(s.Next(0.5f, 0.95f), width / 2 - x), middle = x + w / 2;
                float h = height + gable * (1 - MathF.Abs(middle) / (width / 2)) + s.Next(-0.08f, 0.1f);
                x += w;
                if (h < 0.2f || height > 0 && s.Chance(0.03)) continue;
                s.Box(Sketch.At(middle, h / 2, s.Next(-0.03f, 0.04f), roll: s.Next(-0.01f, 0.01f)), new(w - 0.03f, h, 0.14f), s.Pick(p.Planks[0], p.Planks[0], p.Planks[0], p.Planks[1], p.Planks[2]), Stuff.Wood, 0.07f, 0.8f);
            }
        }

        void Window(Transform3D pose, bool lit) => s.Within(pose, () =>
        {
            s.Box(0, 0, 0.1f, 1.8f, 2, 0.08f, lit ? Glow : Dark, lit ? Stuff.Glow : Stuff.Glass, inked: 0);
            foreach (int e in new[] { -1, 1 })
            {
                s.Box(e * 0.9f, 0, 0.17f, 0.2f, 2.4f, 0.2f, p.Trim, Stuff.Wood, 0.09f);
                s.Box(0, e, 0.18f, 2.3f, 0.2f, 0.22f, p.Trim, Stuff.Wood, 0.09f);
            }
            s.Box(0, 0, 0.16f, 0.12f, 2, 0.14f, p.Trim, width: 0.07f);
            s.Box(0, 0.1f, 0.16f, 1.8f, 0.1f, 0.14f, p.Trim, width: 0.07f);
            for (int i = 0; i < 2 && !lit; i++)
                s.Box(Sketch.At(s.Next(-0.1f, 0.1f), s.Next(-0.6f, 0.6f), 0.33f, roll: s.Next(-0.3f, 0.3f)), new(s.Next(2.1f, 2.6f), 0.34f, 0.1f), p.Planks[0], Stuff.Wood, 0.09f);
        });
    }

    // A signal without lamps. The board points along positive x.
    public static ArrayMesh SignalPost()
    {
        var s = new Sketch(5);
        s.Box(0, 0.6f, 0, 1.6f, 1.2f, 1.6f, Plinth, Stuff.Plaster, 0.13f);
        s.Box(0, 3, 0, 0.55f, 6, 0.55f, Cream, Stuff.Metal, width: 0.12f);
        s.Box(0, 6.4f, 0, 1.7f, 1.7f, 1.7f, Dark, Stuff.Metal, width: 0.14f);
        return s.Both(true).Near;
    }

    public static ArrayMesh SignalBoard()
    {
        var s = new Sketch(6) { Wobble = 0.03f };
        s.Box(1.4f, 4.2f, 0, 2, 0.8f, 0.8f, Cream, Stuff.Metal, width: 0.12f);
        Vector3 a = new(2, 3.3f, 0.4f), b = new(2, 5.1f, 0.4f), c = new(4.6f, 4.2f, 0.4f), z = new(0, 0, -0.8f);
        s.Faces([a, c, b, a + z, b + z, c + z, a, b + z, a + z, a, b, b + z, b, c, c + z, b, c + z, b + z, c, a, a + z, c, a + z, c + z], Cream, Stuff.Metal, width: 0.13f);
        return s.Both(true).Near;
    }

    // Unit pieces that scenery scales. Strokes keep their width when a piece is stretched.
    public static Sketch Sleeper()
    {
        var s = new Sketch(7) { Wobble = 0, Rows = 2 };
        s.Box(0, 0, 0, 1, 1, 1, Tie, Stuff.Wood, 0.08f, 0.8f);
        return s;
    }

    public static Sketch Bed(Palette p)
    {
        var s = new Sketch(8) { Wobble = 0 };
        s.Box(0, 0, 0, 1, 1, 1, p.Bed, Stuff.Bed, inked: 0);
        return s;
    }

    public static Sketch Rail()
    {
        var s = new Sketch(9) { Wobble = 0 };
        s.Box(0, 0, 0, 1, 1, 1, "d8cbbd", Stuff.Metal, inked: 0);
        foreach (int side in new[] { -1, 1 }) s.Stroke(new(-0.51f, 0.4f, side * 0.6f), new(0.51f, 0.4f, side * 0.6f), 0.1f, 3);
        // Drawn over the shade, so that track stays easy to follow.
        s.Stroke(new(-0.51f, 0.6f, 0), new(0.51f, 0.6f, 0), 0.13f, 3, 0, "e9dccb");
        s.Streak(new(-0.51f, 0.7f, 0), new(0.51f, 0.7f, 0), 0.3f);
        return s;
    }

    // Trees are one metre high. The last kind is the bright one.
    public static Sketch Pine(Palette p, int kind)
    {
        var s = new Sketch(20 + kind) { Wobble = 0, Rows = 2 };
        string color = kind < p.Pines.Length ? p.Pines[kind] : p.BrightPine;
        s.Limb(Vector3.Zero, new(0, 0.3f, 0), 0.03f, 0.025f, Tie, sides: 4, width: 0.09f);
        const int sides = 7, layers = 4;
        for (int i = 0; i < layers; i++)
        {
            float t = (float)i / layers, r = 0.25f * (1 - t * 0.8f), low = 0.13f + t * 0.72f, spin = s.Next(0, 6);
            var rim = new Vector3[sides];
            for (int j = 0; j < sides; j++)
            {
                float k = s.Next(0.72f, 1.25f), a = spin + Mathf.Tau * j / sides;
                rim[j] = new(MathF.Cos(a) * r * k, low - (k - 1) * 0.1f, MathF.Sin(a) * r * k);
            }
            var top = new Vector3(s.Next(-0.008f, 0.008f), low + 0.34f, 0);
            var corners = new List<Vector3>();
            for (int j = 0; j < sides; j++) corners.AddRange([rim[j], top, rim[(j + 1) % sides]]);
            s.Faces(corners, color, Stuff.Leaf, 0.13f, 1, true, 100);
        }
        return s;
    }

    // A short trunk with a few lumps of leaves.
    public static Sketch Leafy(Palette p, int kind)
    {
        var s = new Sketch(40 + kind) { Wobble = 0, Rows = 2 };
        string color = p.Leaves[kind];
        s.Limb(Vector3.Zero, new(0.02f, 0.75f, 0), 0.04f, 0.02f, Tie, sides: 4, width: 0.09f);
        const int sides = 5, lumps = 7;
        for (int n = 0; n < lumps; n++)
        {
            float a = n * 2.4f + kind, far = n == 0 ? 0 : s.Next(0.15f, 0.24f), r = n == 0 ? 0.2f : s.Next(0.12f, 0.17f), y = n == 0 ? 0.82f : s.Next(0.5f, 0.78f);
            var middle = new Vector3(MathF.Cos(a) * far, y, MathF.Sin(a) * far);
            Vector3 low = middle + Vector3.Down * r * 0.55f, top = middle + new Vector3(s.Next(-0.03f, 0.03f), r * 0.95f, s.Next(-0.03f, 0.03f));
            Vector3[] Ring(float height, float wide) => [.. Enumerable.Range(0, sides).Select(j =>
            {
                float k = wide * s.Next(0.82f, 1.15f), t = Mathf.Tau * (j + n * 0.4f) / sides;
                return middle + new Vector3(MathF.Cos(t) * r * k, height * r * s.Next(0.8f, 1.2f), MathF.Sin(t) * r * k);
            })];
            Vector3[] wide = Ring(-0.1f, 1), narrow = Ring(0.55f, 0.72f);
            var corners = new List<Vector3>();
            for (int j = 0; j < sides; j++)
            {
                int next = (j + 1) % sides;
                corners.AddRange([low, wide[j], wide[next], wide[j], narrow[j], wide[next], wide[next], narrow[j], narrow[next], narrow[j], top, narrow[next]]);
            }
            s.Faces(corners, color, Stuff.Leaf, 0.12f, 1, true, 100);
        }
        return s;
    }

    public static Sketch DeadTree(Palette p)
    {
        var s = new Sketch(33) { Wobble = 0, Own = p.Bark };
        void Grow(Vector3 from, Vector3 way, float length, float radius, int left)
        {
            var end = from + way * length;
            s.Limb(from, end, radius, radius * 0.68f, p.Bark, sides: 5, width: 0.1f);
            for (int i = 0; i < (left == 0 ? 2 : 3); i++)
            {
                if (left == 0) { s.Stroke(end, end + new Vector3(s.Next(-0.12f, 0.12f), s.Next(0.02f, 0.15f), s.Next(-0.12f, 0.12f)), 0.09f, 1, s.Next(-0.15f, 0.15f)); continue; }
                Grow(from + way * length * s.Next(0.75f, 1), new Vector3(way.X * 0.7f + s.Next(-0.85f, 0.85f), way.Y * 0.75f + s.Next(0.05f, 0.5f), way.Z * 0.7f + s.Next(-0.85f, 0.85f)).Normalized(),
                    length * s.Next(0.55f, 0.8f), radius * 0.6f, left - 1);
            }
        }
        Grow(new(0, -0.02f, 0), new Vector3(0.08f, 1, 0.03f).Normalized(), 0.42f, 0.045f, 2);
        return s;
    }

    // Grass is ink alone. One clump is a few metres wide.
    public static Sketch Grass(Palette p, int kind)
    {
        var s = new Sketch(60 + kind) { Wobble = 0, Rows = 2, Own = p.Blades };
        for (int n = 0; n < 5; n++)
        {
            float x = s.Next(-2.6f, 2.6f), z = s.Next(-1.1f, 1.1f), size = s.Next(0.8f, 1.7f), spin = s.Next(0, 6);
            string? color = n < 3 ? null : s.Pick(p.Tips);
            int blades = n < 3 ? 7 : 5;
            for (int i = 0; i < blades; i++)
            {
                float t = (i / (blades - 1f) - 0.5f) * 2, a = spin + i * 2.4f, h = size * (1.1f - MathF.Abs(t) * 0.55f) * s.Next(0.7f, 1.2f);
                s.Stroke(new(x + MathF.Cos(a) * size * 0.14f, -0.05f, z + MathF.Sin(a) * size * 0.14f),
                    new(x + MathF.Cos(a) * MathF.Abs(t) * size * 0.75f, h, z + MathF.Sin(a) * size * 0.6f), size * 0.12f, 1, -t * 0.16f, color);
            }
        }
        for (int n = 0; n < 2; n++)
        {
            float x = s.Next(-3, 1), z = s.Next(-1.4f, 1.4f);
            for (int i = 0; i < 5; i++)
            {
                float h = s.Next(0.5f, 1);
                s.Stroke(new(x + i * 0.3f, 0, z), new(x + i * 0.3f + 0.4f, h, z), 0.1f, 2);
            }
        }
        return s;
    }

    // Tall thin stalks in a clump, some with a dark head.
    // Lush ones stand in lakes, where thin stalks would get lost.
    public static Sketch Reeds(Palette p, int kind, bool lush = false)
    {
        var s = new Sketch(90 + kind) { Wobble = 0, Rows = 2, Own = p.Reeds[0] };
        for (int i = 0; i < (lush ? 21 : 15); i++)
        {
            float a = s.Next(0, Mathf.Tau), r = 1.3f * MathF.Sqrt(s.Next(0, 1)), h = s.Next(1.3f, 2.7f), lean = s.Next(0.05f, 0.45f);
            Vector3 root = new(MathF.Cos(a) * r, -0.05f, MathF.Sin(a) * r), tip = root + new Vector3(MathF.Cos(a) * lean + 0.12f, h, MathF.Sin(a) * lean);
            s.Stroke(root, tip, lush ? 0.2f : 0.13f, 1, s.Next(-0.12f, 0.12f), i % 3 == 0 ? p.Reeds[1] : p.Reeds[0]);
            if (i % 4 == 1) s.Stroke(root.Lerp(tip, 0.8f), root.Lerp(tip, 1.02f), 0.26f, 1, 0, p.Reeds[2]);
        }
        return s;
    }

    // Broad blades with a few flowers, for the edge of a lake.
    public static Sketch Irises(Palette p)
    {
        var s = new Sketch(110) { Wobble = 0, Rows = 2, Own = p.Fern[0] };
        for (int i = 0; i < 11; i++)
        {
            float a = i * 2.4f, r = MathF.Sqrt(i / 11f), h = s.Next(0.9f, 1.7f), lean = s.Next(0.15f, 0.55f);
            Vector3 way = new(MathF.Cos(a), 0, MathF.Sin(a)), side = new(-way.Z * 0.13f, 0, way.X * 0.13f), root = way * r + Vector3.Down * 0.05f;
            s.Faces([root - side, root + side, root + way * lean + Vector3.Up * h], i % 3 == 0 ? p.Fern[1] : p.Fern[0], Stuff.Leaf, 0.05f, 0.6f);
            if (i % 4 != 1) continue;
            var head = root + way * 0.1f + Vector3.Up * (h + 0.25f);
            s.Stroke(root, head, 0.07f, 3, 0, p.Stems[0]);
            for (int j = 0; j < 3; j++)
            {
                float t = a + Mathf.Tau * j / 3;
                Vector3 petal = new(MathF.Cos(t) * 0.36f, -0.08f, MathF.Sin(t) * 0.36f), wide = new(-petal.Z * 0.5f, 0.06f, petal.X * 0.5f);
                s.Faces([head, head + petal * 0.7f + wide, head + petal, head, head + petal, head + petal * 0.7f - wide], p.Petals[2], inked: 0);
            }
        }
        return s;
    }

    // Round leaves with a notch that float on the water, and a pale flower on some.
    public static Sketch Lilies(Palette p, int kind)
    {
        var s = new Sketch(120 + kind) { Wobble = 0, Rows = 2, Own = p.Fern[0] };
        const int parts = 9;
        for (int i = 0; i < 6 + kind; i++)
        {
            float a = i * 2.4f + kind, far = 1.9f * MathF.Sqrt((i + 0.3f) / (6 + kind)), r = s.Next(0.38f, 0.68f), notch = s.Next(0, Mathf.Tau);
            // A little higher than the last one, so that leaves that overlap do not flicker.
            Vector3 middle = new(MathF.Cos(a) * far, 0.06f + i * 0.012f, MathF.Sin(a) * far);
            var corners = new List<Vector3>();
            Vector3 Rim(int j)
            {
                float t = notch + 0.3f + (Mathf.Tau - 0.6f) * j / parts;
                return middle + new Vector3(MathF.Cos(t) * r, 0, MathF.Sin(t) * r);
            }
            for (int j = 0; j < parts; j++) corners.AddRange([middle, Rim(j + 1), Rim(j)]);
            s.Faces(corners, i % 3 == 0 ? p.Fern[1] : p.Fern[0], Stuff.Leaf, 0.07f, 0.6f);
            if (i != 2 && (i != 5 || kind == 0)) continue;
            var heart = middle + Vector3.Up * 0.16f;
            for (int j = 0; j < 6; j++)
            {
                float t = notch + Mathf.Tau * j / 6;
                Vector3 P(float turn, float reach, float up) => heart + new Vector3(MathF.Cos(turn) * reach, up, MathF.Sin(turn) * reach);
                s.Faces([heart, P(t + 0.4f, 0.22f, 0.08f), P(t - 0.4f, 0.22f, 0.08f), P(t - 0.4f, 0.22f, 0.08f), P(t + 0.4f, 0.22f, 0.08f), P(t, 0.4f, 0.16f)], p.Petals[0], inked: 0);
            }
            s.Stroke(heart + new Vector3(-0.07f, 0.1f, 0), heart + new Vector3(0.07f, 0.1f, 0), 0.14f, 3, 0, p.Petals[1]);
        }
        return s;
    }

    public static Sketch Fern(Palette p)
    {
        var s = new Sketch(70) { Wobble = 0, Own = p.Fern[0] };
        const int leaves = 7, steps = 6;
        for (int i = 0; i < leaves; i++)
        {
            float a = Mathf.Tau * i / leaves + s.Next(0, 0.8f), length = s.Next(1.2f, 2), up = s.Next(0.7f, 1.3f);
            var side = new Vector3(-MathF.Sin(a), 0, MathF.Cos(a));
            Vector3 P(float t) => new(MathF.Cos(a) * length * t, up * MathF.Sin(t * 2.3f), MathF.Sin(a) * length * t);
            var corners = new List<Vector3>();
            for (int j = 1; j < steps; j++)
                foreach (int q in new[] { -1, 1 })
                {
                    float t = (float)j / steps, l = 0.62f * MathF.Sin((1 - t) * 2.6f + 0.25f);
                    var tip = P(Math.Min(1, t + 0.18f)) + side * q * l + Vector3.Down * 0.08f;
                    corners.AddRange(q > 0 ? [P(t), tip, P(t + 0.11f)] : [P(t), P(t + 0.11f), tip]);
                }
            s.Faces(corners, i % 3 == 0 ? p.Fern[1] : p.Fern[0], Stuff.Leaf, 0.06f, 0.2f);
            s.Stroke(P(0), P(0.5f), 0.09f);
            s.Stroke(P(0.5f), P(1), 0.09f, 1);
        }
        return s;
    }

    // A clump of eight flowers, larger than life so that they can be seen.
    public static Sketch Flowers(Palette p, int kind)
    {
        string color = p.Petals[kind];
        var s = new Sketch(90 + kind) { Wobble = 0, Rows = 2, Own = p.Blades };
        for (int i = 0; i < 8; i++)
        {
            float a = i * 2.4f, far = MathF.Sqrt(i / 8f) * 1.5f, h = s.Next(0.7f, 1.4f), r = s.Next(0.3f, 0.42f);
            var root = new Vector3(MathF.Cos(a) * far, -0.05f, MathF.Sin(a) * far);
            var head = root + new Vector3(s.Next(-0.2f, 0.2f), h, s.Next(-0.15f, 0.15f));
            s.Stroke(root, head, 0.07f, 3, 0, p.Stems[0]);
            s.Stroke(root, root + new Vector3(s.Next(-0.4f, 0.4f), h * 0.5f, s.Next(-0.3f, 0.3f)), 0.14f, 1, 0, p.Stems[1]);
            var corners = new List<Vector3>();
            float spin = s.Next(0, 6);
            Vector3 P(float turn, float reach, float up) => head + new Vector3(MathF.Cos(turn) * reach, up, MathF.Sin(turn) * reach);
            for (int j = 0; j < 5; j++)
            {
                float t = spin + Mathf.Tau * j / 5;
                Vector3 a1 = P(t - 0.5f, r * 0.62f, 0.05f), a2 = P(t + 0.5f, r * 0.62f, 0.05f), tip = P(t, r, 0.1f);
                corners.AddRange([head, a2, a1, a1, a2, tip]);
            }
            s.Faces(corners, color, Stuff.Plain, inked: 0);
            s.Stroke(head + new Vector3(-0.06f, 0.06f, 0), head + new Vector3(0.06f, 0.06f, 0), 0.13f, 3, 0, "4a3530");
        }
        return s;
    }

    // Low grass that leans towards positive x.
    public static Sketch Tuft(Palette p, int kind)
    {
        var s = new Sketch(95 + kind) { Wobble = 0, Rows = 2, Own = p.Blades };
        for (int i = 0; i < 20; i++)
        {
            float z = s.Next(-1.5f, 1.5f), h = s.Next(0.3f, 0.6f) * (1.15f - MathF.Abs(z) * 0.4f), w = s.Next(0.1f, 0.18f), lean = s.Next(0.7f, 1.3f), x = s.Next(-1, -0.3f);
            Vector3 tip = new(x + lean, h, z + s.Next(-0.25f, 0.25f));
            s.Faces([new(x, -0.05f, z - w), new(x, -0.05f, z + w), tip], s.Pick(p.Tuft), Stuff.Leaf, 0.05f, 0.5f);
            if (i % 3 == 0) s.Stroke(new(x + 0.1f, -0.05f, z), tip + new Vector3(0.15f, -0.1f, 0.1f), 0.09f, 1);
        }
        return s;
    }

    // Broken concrete with rusty rods.
    public static Sketch Rubble(Palette p, int kind)
    {
        var s = new Sketch(100 + kind) { Wobble = 0.06f, Rows = 2 };
        for (int i = 0; i < 3; i++)
        {
            float w = s.Next(0.9f, 1.9f) * (i == 0 ? 1.2f : 0.7f), d = s.Next(0.8f, 1.3f) * (i == 0 ? 1.2f : 0.7f), a = i * 2.1f + kind;
            var pose = Sketch.At(i == 0 ? 0 : MathF.Cos(a) * 1.5f, 0.18f, i == 0 ? 0 : MathF.Sin(a) * 1.3f, s.Next(0, 3), s.Next(-0.3f, 0.3f), s.Next(-0.35f, 0.35f));
            s.Box(pose, new(w, 0.36f, d), s.Pick(p.Rubble), Stuff.Plaster, 0.1f);
            if (i > 1) continue;
            for (int j = 0; j < 2; j++)
            {
                var root = pose * new Vector3(w * 0.45f, 0.02f, (j - 0.5f) * d * 0.5f);
                var bend = root + pose.Basis.X * 0.45f + Vector3.Up * 0.1f;
                s.Stroke(root, bend, 0.09f, 3, 0, Rust2);
                s.Stroke(bend, bend + new Vector3(s.Next(-0.1f, 0.3f), s.Next(0.2f, 0.5f), s.Next(-0.2f, 0.2f)), 0.09f, 3, 0, Rust2);
            }
        }
        return s;
    }

    public static Sketch Rock(Palette p)
    {
        var s = new Sketch(80) { Wobble = 0.22f };
        s.Tube(Sketch.At(0, 0.2f, 0), 1.15f, 0.95f, 0.5f, p.Rock, Stuff.Plaster, 7, 0.12f, 1, false);
        s.Tube(Sketch.At(0, 0.65f, 0), 0.95f, 0.35f, 0.4f, p.Rock, Stuff.Plaster, 7, 0.12f);
        return s;
    }
}
