using Godot;
using System;
using System.Collections.Generic;

// The drawings of what is left of the old world. Everything is gray and dusty, and nothing has a light, so that nobody takes it for
// a working place. Fronts look to positive z, where the street is.
internal static class RelicModels
{
    // Plaster would get brown stains. These walls stay gray.
    private const Stuff Stone = Stuff.Leaf;
    public const int Houses = 4, Halls = 2, Cars = 3;
    // Where wires hang on a pylon: metres above the ground and to the side of the line.
    public static readonly (float Up, float Side)[] Arms = [(16.4f, -6.5f), (16.4f, 6.5f), (21.4f, -4.6f), (21.4f, 4.6f)];

    // A wall of broken pieces. Low ones are where windows and doors were.
    private static void Wall(Sketch s, Vector3 a, Vector3 b, float high, float ruin, string color, float piece = 2.5f, float thick = 0.6f)
    {
        int count = Math.Max(1, Mathf.RoundToInt(a.DistanceTo(b) / piece));
        float length = a.DistanceTo(b) / count, turn = -MathF.Atan2(b.Z - a.Z, b.X - a.X), worn = s.Next(0, 6);
        for (int i = 0; i < count; i++)
        {
            // The top of a wall falls away in one long slope with bites out of it.
            float left = 1 - ruin * (0.5f + 0.5f * MathF.Sin(i * 0.9f + worn)), h = high * Math.Max(0.12f, left * s.Next(0.86f, 1.04f));
            if (i % 2 == 1 && s.Chance(0.55)) h = Math.Min(h, high * 0.3f);
            var at = a.Lerp(b, (i + 0.5f) / count);
            s.Box(Sketch.At(at.X, h / 2 - 0.2f, at.Z, turn), new(length * 1.02f, h + 0.4f, thick), color, Stone, 0.13f, 0.6f);
        }
    }

    private static void Debris(Sketch s, Palette p, int count, float w, float d)
    {
        for (int i = 0; i < count; i++)
            s.Box(Sketch.At(s.Next(-w, w), 0.25f, s.Next(-d, d), s.Next(0, 3), s.Next(-0.3f, 0.3f), s.Next(-0.3f, 0.3f)), new(s.Next(0.9f, 2.4f), s.Next(0.4f, 0.8f), s.Next(0.8f, 1.6f)), s.Pick(p.Rubble), Stone, 0.1f);
    }

    // Four walls without a roof, 13 m wide and a little too large, like everything here, with what fell down inside.
    public static Sketch House(Palette p, int kind)
    {
        var s = new Sketch(140 + kind) { Wobble = 0.12f, Own = p.Concrete[2], Frame = new(Basis.FromScale(Vector3.One * 1.35f), Vector3.Zero) };
        string wall = kind % 2 == 0 ? p.Concrete[3] : p.Concrete[2];
        float w = kind == 2 ? 4 : 5, d = kind == 1 ? 4.2f : 3.6f, high = kind == 3 ? 8 : 5.2f, ruin = 0.45f + 0.12f * kind;
        Vector3 a = new(-w, 0, -d), b = new(w, 0, -d), c = new(w, 0, d), e = new(-w, 0, d);
        s.Box(0, 0.05f, 0, 2 * w + 1, 0.4f, 2 * d + 1, p.Concrete[1], Stone, 0.14f);
        Wall(s, a, b, high, ruin * 0.7f, wall);
        Wall(s, b, c, high, ruin, wall);
        Wall(s, c, e, high, Math.Min(0.95f, ruin * 1.3f), wall);
        Wall(s, e, a, high, ruin * 0.8f, wall);
        // One gable still stands, and so does the chimney.
        if (kind != 1)
        {
            float x = -w, t = 0.5f;
            Vector3 P(float z, float y, int side) => new(x + side * t / 2, y, z);
            s.Faces([P(-d, high * 0.8f, -1), P(d, high * 0.8f, -1), P(0, high + 3, -1), P(-d, high * 0.8f, 1), P(0, high + 3, 1), P(d, high * 0.8f, 1),
                P(-d, high * 0.8f, -1), P(0, high + 3, -1), P(0, high + 3, 1), P(-d, high * 0.8f, -1), P(0, high + 3, 1), P(-d, high * 0.8f, 1),
                P(d, high * 0.8f, -1), P(0, high + 3, 1), P(0, high + 3, -1), P(d, high * 0.8f, -1), P(d, high * 0.8f, 1), P(0, high + 3, 1)], wall, Stone, 0.16f);
            s.Box(-w, high * 0.4f, 0, 0.5f, high * 0.84f, 2 * d, wall, Stone, 0.15f);
        }
        s.Box(Sketch.At(w * 0.45f, high * 0.65f, -d * 0.55f, 0.05f), new(1.3f, high * 1.3f, 1.3f), p.Rubble[1], Stone, 0.14f);
        // Beams of the fallen roof.
        for (int i = 0; i < 3; i++)
            s.Limb(new(s.Next(-w, w), s.Next(2, high * 0.8f), -d), new(s.Next(-w, w), 0.4f, s.Next(0, d)), 0.17f, 0.15f, p.Planks[1], Stuff.Wood, 4, 0.1f);
        Debris(s, p, 4, w * 0.8f, d * 0.8f);
        return s;
    }

    // The frame of a factory with a few panels left, 38 m long.
    public static Sketch Hall(Palette p, int kind)
    {
        var s = new Sketch(150 + kind) { Wobble = 0.14f, Own = p.Concrete[1] };
        const float half = 19, deep = 8, high = 10;
        s.Box(0, 0.05f, 0, 2 * half + 1.5f, 0.4f, 2 * deep + 1.5f, p.Concrete[1], Stone, 0.16f);
        for (int i = 0; i < 6; i++)
        {
            float x = -half + 1 + i * (2 * half - 2) / 5;
            // Two of the frames have fallen.
            bool fallen = i == 2 + kind || i == 5 - kind * 5;
            foreach (int side in new[] { -1, 1 }) s.Box(x, (fallen && side > 0 ? 3.2f : high) / 2, side * deep, 0.9f, fallen && side > 0 ? 3.2f : high, 0.9f, p.Concrete[3], Stone, 0.16f);
            if (fallen)
            {
                s.Limb(new(x, high, -deep), new(x + 2, 0.5f, deep * 0.5f), 0.4f, 0.35f, p.Concrete[1], Stone, 4, 0.14f);
                continue;
            }
            foreach (int side in new[] { -1, 1 }) s.Limb(new(x, high, side * deep), new(x, high + 3.4f, 0), 0.4f, 0.4f, p.Concrete[1], Stone, 4, 0.15f);
            s.Limb(new(x, high, -deep), new(x, high, deep), 0.25f, 0.25f, p.Concrete[1], Stone, 4, 0.12f);
        }
        Wall(s, new(-half, 0, -deep), new(half, 0, -deep), 8.5f, 0.55f, p.Concrete[2], 3.6f);
        Wall(s, new(-half, 0, deep), new(half, 0, deep), 7, 0.85f, p.Concrete[2], 3.6f);
        Wall(s, new(-half, 0, -deep), new(-half, 0, deep), 9, 0.4f, p.Concrete[2], 3.2f);
        Wall(s, new(half, 0, -deep), new(half, 0, deep), 9, 0.75f, p.Concrete[2], 3.2f);
        // What is left of the roof.
        foreach (int i in kind == 0 ? new[] { 0, 3 } : [3, 2])
        {
            float x = -half + 1 + (i + 0.5f) * (2 * half - 2) / 5;
            s.Box(Sketch.At(x, high + 1.9f, -deep / 2, tilt: -0.4f), new(7.4f, 0.25f, deep * 1.06f), p.Sheets[1], Stone, 0.16f);
        }
        Debris(s, p, 16, half * 0.9f, deep * 0.8f);
        return s;
    }

    // The stump of a tall chimney, and the rest of it in pieces beside the stump.
    public static Sketch Chimney(Palette p)
    {
        var s = new Sketch(156) { Wobble = 0.1f, Own = p.Concrete[1] };
        s.Box(-11, 0.5f, 0, 5.4f, 1.6f, 5.4f, p.Concrete[0], Stone, 0.15f);
        s.Tube(Sketch.At(-11, 4.2f, 0), 2, 1.8f, 7.5f, p.Concrete[2], Stone, 10, 0.17f);
        s.Tube(Sketch.At(-11, 8, 0), 1.3f, 1.2f, 0.4f, Models.Dark, Stuff.Plain, 10, 0.1f);
        float x = -6;
        for (int i = 0; i < 4; i++)
        {
            float r = 1.75f - i * 0.16f, length = 5.4f - i * 0.7f;
            s.Tube(Sketch.At(x + length / 2, r * 0.9f, s.Next(-0.7f, 0.7f), s.Next(-0.14f, 0.14f)) * new Transform3D(new Basis(Vector3.Back, -Mathf.Pi / 2), Vector3.Zero), r, r - 0.12f, length, i % 2 == 0 ? p.Concrete[2] : p.Concrete[1], Stone, 10, 0.16f);
            x += length + 0.5f;
        }
        Debris(s, p, 10, 11, 3);
        return s;
    }

    public static Sketch Car(Palette p, int kind)
    {
        var s = new Sketch(160 + kind) { Wobble = 0.07f, Own = p.Sheets[1] };
        string color = new[] { p.Sheets[1], p.Concrete[2], p.Rubble[1] }[kind];
        s.Within(Sketch.At(0, kind == 2 ? 0.1f : -0.1f, 0, 0, kind == 2 ? 0.16f : 0.03f, kind == 1 ? 0.07f : -0.04f), () =>
        {
            s.Box(0, 1.05f, 0, 5.4f, 1.2f, 2.4f, color, Stone, 0.14f);
            s.Box(-0.4f, 2.1f, 0, 2.8f, 1.1f, 2.1f, color, Stone, 0.13f);
            s.Box(-0.4f, 2.1f, 0, 2.3f, 0.7f, 2.2f, Models.Dark, Stuff.Plain, 0.07f);
            s.Box(-0.4f, 2.1f, 0, 2.9f, 0.7f, 1.6f, Models.Dark, Stuff.Plain, 0.07f);
            foreach (float x in new[] { -1.7f, 1.7f }) s.Box(x, 0.4f, 0, 0.9f, 0.7f, 2.5f, Models.Dark, Stuff.Plain, 0.08f);
        });
        return s;
    }

    // A lattice of steel, 25 m high, with two arms across its line, which runs along x. A fallen one lies across the line.
    public static Sketch Pylon(Palette p, bool fallen)
    {
        var s = new Sketch(fallen ? 171 : 170) { Wobble = fallen ? 0.35f : 0.08f, Own = p.Sheets[1] };
        string steel = p.Sheets[1];
        void Beam(Vector3 a, Vector3 b, float thick) => s.Limb(a, b, thick / 2, thick / 2, steel, Stuff.Metal, 4, 0.1f);
        void Draw()
        {
            const float high = 25;
            const int levels = 5;
            Vector3 P(int corner, float t)
            {
                float r = Mathf.Lerp(2.3f, 0.45f, MathF.Pow(t, 0.75f));
                return new(corner is 0 or 3 ? -r : r, t * high, corner < 2 ? -r : r);
            }
            for (int c = 0; c < 4; c++)
                for (int i = 0; i < levels; i++)
                {
                    int next = (c + 1) % 4;
                    float a = (float)i / levels, b = (i + 1f) / levels;
                    Beam(P(c, a), P(c, b), 0.42f);
                    Beam(P(i % 2 == 0 ? c : next, a), P(i % 2 == 0 ? next : c, b), 0.26f);
                    if (i < 4) Beam(P(c, b), P(next, b), 0.26f);
                }
            foreach (var (up, side) in Arms)
            {
                Beam(new(0, up + 0.9f, 0), new(0, up + 0.9f, side), 0.36f);
                Beam(new(0, up + 2.6f, 0), new(0, up + 0.9f, side), 0.24f);
                s.Box(0, up + 0.35f, side, 0.35f, 1.1f, 0.35f, Models.Dark, Stuff.Plain, 0.08f);
            }
        }
        if (!fallen) Draw();
        else s.Within(new Transform3D(new Basis(Vector3.Up, 0.5f) * new Basis(Vector3.Right, 1.42f), new(0, 1.6f, -9)), Draw);
        if (!fallen) foreach (int a in new[] { -1, 1 }) foreach (int b in new[] { -1, 1 }) s.Box(a * 2.3f, 0.2f, b * 2.3f, 1.2f, 0.9f, 1.2f, p.Concrete[1], Stone, 0.11f);
        return s;
    }

    // A wire from the origin to (1, 0, 0). Clients stretch it between two pylons. It sags by so many metres.
    public static Sketch Wire()
    {
        var s = new Sketch(180);
        const int pieces = 10;
        Vector3 P(int i) => new((float)i / pieces, -20f * i / pieces * (1 - (float)i / pieces), 0);
        for (int i = 0; i < pieces; i++) s.Stroke(P(i), P(i + 1), 0.13f, 3, 0, Sketch.Black);
        return s;
    }

    // A torn wire that hangs down from an arm and ends on the ground.
    public static Sketch Strand()
    {
        var s = new Sketch(181);
        Vector3[] by = [new(0, 0, 0), new(0.4f, -5, 0.2f), new(1.2f, -10, 0.1f), new(2.6f, -14, -0.3f)];
        for (int i = 0; i + 1 < by.Length; i++) s.Stroke(by[i], by[i + 1], 0.13f, 3, 0, Sketch.Black);
        return s;
    }
}
