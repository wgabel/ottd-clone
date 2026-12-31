using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Transport.Presentation;

// The buildings of a city. There are few models, and the scenery stretches each one a little to the size of its building. Towers are boxes
// of several floors stacked on each other with a roof on top. TownPlan.cs says what stands where. Fronts face positive z.
internal sealed class TownModels
{
    // Models in the order of Drawings. Slabs have 4, 6 and 10 floors.
    private const int House = 0, Houses = 5, Tenement = House + Houses, Tenements = 3, Villa = Tenement + Tenements, Villas = 3, Slab = Villa + Villas, Slabs = 3, Hall = Slab + Slabs, Halls = 3,
        Stack = Hall + Halls, Tank = Stack + 1, Church = Tank + 1, Dome = Church + 1, Floors = Dome + 1, FloorKinds = 6, Crown = Floors + FloorKinds, Crowns = 3, Pond = Crown + Crowns;
    public const int Count = Pond + 1;
    // The size at which each model is drawn, in metres. Roofs come on top.
    private static readonly Vector3 HouseSize = new(9, 7.5f, 8.5f), TenementSize = new(17, 11, 10), VillaSize = new(9, 5, 8), HallSize = new(42, 9, 28), StackSize = new(4.4f, 40, 4.4f), TankSize = new(19, 13, 19),
        ChurchSize = new(28, 44, 12), DomeSize = new(36, 30, 22), FloorSize = new(15, 13, 11);
    private static readonly float[] SlabHeights = [12, 18, 30];
    private const float Storey = 3;

    // Which models make up a building and where. Shade makes a model darker or lighter.
    public static void Add(TownBuilding b, float ground, Action<int, Transform3D, float> put)
    {
        var pose = new Transform3D(new Basis(Vector3.Up, (float)b.Turn), new((float)b.X, ground, (float)b.Y));
        float shade = 0.88f + b.Tint / 255f * 0.22f;
        void One(int model, Vector3 size) => put(model, pose * new Transform3D(Basis.FromScale(new Vector3(b.Width, b.Height, b.Depth) / size), Vector3.Zero), shade);
        switch (b.Kind)
        {
            case TownKind.House: One(House + b.Tint % Houses, HouseSize); break;
            case TownKind.Tenement: One(Tenement + b.Tint % Tenements, TenementSize); break;
            case TownKind.Villa: One(Villa + b.Tint % Villas, VillaSize); break;
            case TownKind.Slab:
                int tall = b.Height < 15.1f ? 0 : b.Height < 24 ? 1 : 2;
                One(Slab + tall, new(42, SlabHeights[tall], 10));
                break;
            case TownKind.Hall: One(Hall + b.Tint % Halls, HallSize); break;
            case TownKind.Stack: One(Stack, StackSize); break;
            case TownKind.Tank: One(Tank, TankSize); break;
            case TownKind.Church: One(Church, ChurchSize); break;
            case TownKind.Dome: One(Dome, DomeSize); break;
            case TownKind.Pond: One(Pond, new(2, 1, 2)); break;
            case TownKind.Tower: Tower(); break;
        }

        // Every box is a little smaller than the one below and stands a little beside its middle. The highest towers are the lightest, so
        // that the middle of a city can be seen from far away.
        void Tower()
        {
            var own = new Random(b.Tint * 7919 + (int)(b.X * 13) + (int)(b.Y * 31));
            float Next(float a, float c) => a + own.NextSingle() * (c - a);
            int parts = Math.Max(2, Mathf.RoundToInt(b.Height / FloorSize.Y));
            float high = b.Height / parts, wide = b.Width, deep = b.Depth, x = 0, z = 0, light = shade + 0.22f * Math.Min(1, b.Height / 200);
            for (int i = 0; i < parts; i++)
            {
                Piece(Floors + own.Next(FloorKinds), i * high, new Vector3(wide, high, deep) / FloorSize, own.Next(2) * Mathf.Pi);
                if (i == parts - 1) break;
                // Tall ones get narrow slowly.
                float less = Math.Min(0.16f, 1.1f / parts);
                (float before, float behind) = (wide, deep);
                (wide, deep) = (wide * Next(1 - less, 1), deep * Next(1 - less, 1));
                (x, z) = (x + Next(-1, 1) * (before - wide) / 2, z + Next(-1, 1) * (behind - deep) / 2);
            }
            Piece(Crown + own.Next(Crowns), b.Height, new Vector3(wide, Math.Min(wide, 12), deep) / new Vector3(FloorSize.X, 12, FloorSize.Z), own.Next(2) * Mathf.Pi);

            void Piece(int model, float y, Vector3 scale, float turn) => put(model, pose * new Transform3D(new Basis(Vector3.Up, turn) * Basis.FromScale(scale), new(x, y, z)), light);
        }
    }

    // Where the smoke of a chimney rises, above its foot.
    public static float Smoke(TownBuilding stack) => stack.Height + 1.5f;

    // All models, each drawn when it is asked for.
    public static IEnumerable<Sketch> Drawings(Palette p)
    {
        for (int i = 0; i < Count; i++)
        {
            var m = new TownModels(p, 900 + i);
            m.Draw(i);
            yield return m.s;
        }
    }

    private readonly Palette p;
    private readonly Sketch s;
    private TownModels(Palette palette, int seed) => (p, s) = (palette, new(seed) { Wobble = 0.08f, Own = palette.Footing });

    private void Draw(int model)
    {
        int Of(int first, int count) => model >= first && model < first + count ? model - first : -1;
        if (Of(House, Houses) is >= 0 and var house) DrawHouse(house);
        else if (Of(Tenement, Tenements) is >= 0 and var tenement) DrawTenement(tenement);
        else if (Of(Villa, Villas) is >= 0 and var villa) DrawVilla(villa);
        else if (Of(Slab, Slabs) is >= 0 and var slab) DrawSlab(SlabHeights[slab], p.Slabs[slab % p.Slabs.Length]);
        else if (Of(Hall, Halls) is >= 0 and var hall) DrawHall(hall);
        else if (Of(Floors, FloorKinds) is >= 0 and var floors) DrawFloors(floors);
        else if (Of(Crown, Crowns) is >= 0 and var crown) DrawCrown(crown);
        else if (model == Stack) DrawStack();
        else if (model == Tank) DrawTank();
        else if (model == Church) DrawChurch();
        else if (model == Dome) DrawDome();
        else DrawPond();
    }

    // Walls from the ground up with a foot that reaches into a slope.
    private void Walls(float x, float z, float w, float h, float d, string color, Stuff stuff = Stuff.Plaster)
    {
        s.Box(x, -1.7f, z, w + 0.4f, 4.6f, d + 0.4f, p.Footing, Stuff.Plaster, 0.1f, 0.5f);
        s.Box(x, h / 2, z, w, h, d, color, stuff, 0.14f);
    }

    // Windows on one side. The pose stands at the foot of the wall in its middle and looks out along z. Some are lit.
    private void Windows(Transform3D pose, float w, float h, float gap = 3, double lit = 0.12, float from = 0)
    {
        int columns = Math.Max(1, (int)(w / gap)), rows = Math.Max(1, (int)((h - from) / Storey));
        for (int j = 0; j < rows; j++)
            for (int i = 0; i < columns; i++)
            {
                bool glows = s.Chance(lit);
                Pane(pose * new Transform3D(Basis.Identity, new((i + 0.5f - columns / 2f) * w / columns, from + (j + 0.55f) * (h - from) / rows, 0.09f)), 1.1f, 1.5f, glows ? Models.Glow : Models.Dark, glows ? Stuff.Glow : Stuff.Glass);
            }
    }
    private void Pane(Transform3D pose, float w, float h, string color, Stuff stuff)
    {
        Vector3 a = pose * new Vector3(-w / 2, -h / 2, 0), b = pose * new Vector3(w / 2, -h / 2, 0), c = pose * new Vector3(w / 2, h / 2, 0), d = pose * new Vector3(-w / 2, h / 2, 0);
        s.Faces([a, b, c, a, c, d], color, stuff, 0.06f, 0);
    }
    private static Transform3D Side(float x, float y, float z, float turn) => Sketch.At(x, y, z, turn);

    // Both long sides, and the ends too if asked.
    private void Around(float x, float y, float z, float w, float h, float d, bool ends, float gap = 3, double lit = 0.12)
    {
        Windows(Side(x, y, z + d / 2, 0), w, h, gap, lit);
        Windows(Side(x, y, z - d / 2, Mathf.Pi), w, h, gap, lit);
        if (!ends) return;
        Windows(Side(x + w / 2, y, z, Mathf.Pi / 2), d, h, gap, lit);
        Windows(Side(x - w / 2, y, z, -Mathf.Pi / 2), d, h, gap, lit);
    }

    // A pitched roof with its ridge along x, and the walls below its ends.
    private void Roof(float x, float y, float z, float w, float d, float rise, string color, string wall, Stuff stuff = Stuff.Brick, float over = 0.6f)
    {
        float e = w / 2 + over, f = d / 2 + over, low = y - rise * over / (d / 2);
        Vector3 P(float a, float b, float c) => new(x + a, b, z + c);
        s.Faces([P(-e, low, f), P(e, low, f), P(e, y + rise, 0), P(-e, low, f), P(e, y + rise, 0), P(-e, y + rise, 0),
            P(e, low, -f), P(-e, low, -f), P(-e, y + rise, 0), P(e, low, -f), P(-e, y + rise, 0), P(e, y + rise, 0)], color, stuff, 0.14f);
        s.Faces([P(w / 2, y, d / 2), P(w / 2, y, -d / 2), P(w / 2, y + rise, 0), P(-w / 2, y, -d / 2), P(-w / 2, y, d / 2), P(-w / 2, y + rise, 0)], wall, Stuff.Plaster, 0.1f, 0.5f);
    }

    private void DrawHouse(int kind)
    {
        string wall = kind switch { 3 => p.Paints[0], 4 => p.Brick, _ => p.Walls[kind] }, tiles = p.Tiles[kind % p.Tiles.Length];
        var (w, h, d) = (HouseSize.X, HouseSize.Y, HouseSize.Z);
        Walls(0, 0, w, h, d, wall, kind == 4 ? Stuff.Brick : Stuff.Plaster);
        Around(0, 0, 0, w, h, d, false);
        Roof(0, h, 0, w, d, 3 + kind % 3 * 0.5f, tiles, wall);
        s.Box(w * (kind % 2 == 0 ? 0.28f : -0.25f), h + 3, -1, 0.9f, 3.4f, 0.9f, p.Brick, Stuff.Brick, 0.1f);
        // Some have a bay above the door.
        if (kind is not (1 or 3)) return;
        s.Box(-1.6f, h * 0.66f, d / 2 + 0.6f, 3, 3, 1.3f, p.Paints[kind], Stuff.Wood, 0.1f);
        Pane(Side(-1.6f, h * 0.68f, d / 2 + 1.32f, 0), 1.8f, 1.5f, Models.Glow, Stuff.Glow);
    }

    private void DrawTenement(int kind)
    {
        string wall = kind == 2 ? p.Walls[3] : p.Brick, roof = p.Copper[kind];
        var (w, h, d) = (TenementSize.X, TenementSize.Y, TenementSize.Z);
        Walls(0, 0, w, h, d, wall, kind == 2 ? Stuff.Plaster : Stuff.Brick);
        Around(0, 0, 0, w, h, d, false, 2.7f);
        s.Box(0, Storey + 0.4f, 0, w + 0.3f, 0.35f, d + 0.3f, p.Footing, Stuff.Plaster, 0.08f, 0.4f);
        Roof(0, h, 0, w, d, 3.4f, roof, wall, Stuff.Metal, 0.5f);
        foreach (float x in new[] { -w * 0.3f, w * 0.3f }) s.Box(x, h + 3, 0, 1.2f, 2.8f, 1.2f, p.Brick, Stuff.Brick, 0.1f);
        // A gable in the middle of the front.
        if (kind == 1) return;
        s.Box(0, h + 1, d / 2 - 0.9f, 3.6f, 2.4f, 2, wall, Stuff.Plaster, 0.1f);
        Pane(Side(0, h + 1.1f, d / 2 + 0.12f, 0), 1.6f, 1.4f, Models.Dark, Stuff.Glass);
    }

    private void DrawVilla(int kind)
    {
        string wall = p.Walls[kind], tiles = p.Tiles[(kind + 1) % p.Tiles.Length];
        var (w, h, d) = (VillaSize.X, VillaSize.Y, VillaSize.Z);
        Walls(0, 0, w, h, d, wall);
        Around(0, 0, 0, w, h, d, true, 3.2f, 0.16);
        Roof(0, h, 0, w, d, 3.4f, tiles, wall, Stuff.Brick, 0.9f);
        s.Box(2, h + 2.8f, -1.2f, 0.9f, 2.8f, 0.9f, p.Brick, Stuff.Brick, 0.1f);
        // A porch or a low wing.
        if (kind == 0) s.Box(-1.5f, 2.7f, d / 2 + 0.9f, 3.4f, 0.25f, 2, p.Planks[0], Stuff.Wood, 0.1f);
        else if (kind == 1) { s.Box(w / 2 + 1.4f, 1.4f, 0.6f, 3, 2.8f, 5, wall, Stuff.Plaster, 0.1f); s.Box(w / 2 + 1.4f, 2.95f, 0.6f, 3.4f, 0.3f, 5.4f, tiles, Stuff.Brick, 0.1f); }
    }

    private void DrawSlab(float h, string color)
    {
        const float w = 42, d = 10;
        Walls(0, 0, w, h, d, color);
        Around(0, 0, 0, w, h, d, false, 3.5f, 0.1);
        // Balconies in long rows, a flat roof with small houses for lifts.
        for (float y = Storey; y < h - 1; y += Storey) s.Box(0, y + 0.25f, d / 2 + 0.5f, w * 0.84f, 0.7f, 1, p.Walls[3], Stuff.Plaster, 0.06f, 0.3f);
        s.Box(0, h + 0.25f, 0, w + 0.6f, 0.6f, d + 0.6f, p.Tin[1], Stuff.Plaster, 0.12f);
        foreach (float x in new[] { -13f, 1, 14 }) s.Box(x, h + 1.5f, -1, 4, 2.2f, 4, p.Tin[0], Stuff.Metal, 0.1f);
    }

    private void DrawHall(int kind)
    {
        var (w, h, d) = (HallSize.X, HallSize.Y, HallSize.Z);
        string wall = kind == 1 ? p.Walls[2] : p.Brick;
        Walls(0, 0, w, h, d, wall, kind == 1 ? Stuff.Plaster : Stuff.Brick);
        Windows(Side(0, 0, d / 2, 0), w, h, 5, 0.2, 2.5f);
        Windows(Side(0, 0, -d / 2, Mathf.Pi), w, h, 5, 0.2, 2.5f);
        s.Box(-w * 0.28f, 2.4f, d / 2 + 0.1f, 5, 4.8f, 0.3f, Models.Dark, Stuff.Wood, 0.1f);
        if (kind == 0)
        {
            // Roofs like the teeth of a saw. Their steep sides are glass.
            const int teeth = 6;
            float wide = w / teeth, rise = 4;
            for (int i = 0; i < teeth; i++)
            {
                float a = -w / 2 + i * wide, b = a + wide, e = d / 2 + 0.3f;
                s.Faces([new(a, h, e), new(b, h + rise, e), new(b, h + rise, -e), new(a, h, e), new(b, h + rise, -e), new(a, h, -e)], p.Tin[i % p.Tin.Length], Stuff.Rust, 0.12f);
                s.Faces([new(b, h, e), new(b, h, -e), new(b, h + rise, -e), new(b, h, e), new(b, h + rise, -e), new(b, h + rise, e)], p.Copper[0], Stuff.Glass, 0.1f);
                s.Faces([new(a, h, e), new(b, h, e), new(b, h + rise, e), new(b, h, -e), new(a, h, -e), new(b, h + rise, -e)], wall, Stuff.Brick, 0.1f);
            }
        }
        else if (kind == 1)
        {
            Roof(0, h, 0, w, d, 6, p.Tin[1], wall, Stuff.Rust, 0.8f);
            s.Box(0, h + 6.4f, 0, w * 0.7f, 1.6f, 3, p.Tin[2], Stuff.Rust, 0.1f);
        }
        else
        {
            s.Box(0, h + 0.3f, 0, w + 0.6f, 0.7f, d + 0.6f, p.Tin[0], Stuff.Plaster, 0.12f);
            foreach (var (x, z, a) in new[] { (-13f, 5f, 6f), (-4, -6, 4), (6, 4, 8), (14, -5, 5) }) s.Box(x, h + 2, z, a, 2.8f, 5, p.Tin[1], Stuff.Metal, 0.1f);
        }
    }

    private void DrawStack()
    {
        float h = StackSize.Y;
        s.Box(0, 0.4f, 0, 4.4f, 4.8f, 4.4f, p.Brick, Stuff.Brick, 0.12f);
        s.Tube(Sketch.At(0, h / 2, 0), 1.9f, 1.25f, h, p.Brick, Stuff.Brick, 10, 0.12f);
        s.Tube(Sketch.At(0, h - 3, 0), 1.6f, 1.6f, 1.2f, p.Footing, Stuff.Plaster, 10, 0.1f);
        s.Tube(Sketch.At(0, h + 0.1f, 0), 0.9f, 0.9f, 0.4f, Models.Dark, Stuff.Plain, 10, 0.05f);
    }

    private void DrawTank()
    {
        float h = TankSize.Y, r = TankSize.X / 2;
        s.Tube(Sketch.At(0, -1, 0), r, r, 4, p.Footing, Stuff.Plaster, 18, 0.1f);
        s.Tube(Sketch.At(0, h / 2, 0), r - 0.6f, r - 0.6f, h, p.Copper[1], Stuff.Rust, 18, 0.14f);
        s.Tube(Sketch.At(0, h + 0.8f, 0), r - 0.6f, 1, 1.6f, p.Copper[2], Stuff.Rust, 18, 0.12f);
        // The frame that guides it.
        for (int i = 0; i < 8; i++)
        {
            float a = Mathf.Tau * i / 8, b = Mathf.Tau * (i + 1) / 8;
            Vector3 At(float turn) => new(MathF.Cos(turn) * r, h + 1.5f, MathF.Sin(turn) * r);
            s.Limb(At(a) with { Y = 0 }, At(a), 0.3f, 0.3f, p.Tin[0], Stuff.Metal, 4, 0.06f);
            s.Limb(At(a), At(b), 0.2f, 0.2f, p.Tin[0], Stuff.Metal, 4, 0.05f);
        }
    }

    private void DrawChurch()
    {
        // 28 m long with its tower at one end.
        string wall = p.Walls[1], roof = p.Copper[2];
        Walls(4.5f, 0, 19, 10, 9, wall);
        Roof(4.5f, 10, 0, 19, 9, 7, roof, wall, Stuff.Metal);
        foreach (int e in new[] { -1, 1 })
            for (int i = 0; i < 4; i++) Pane(Side(-2 + i * 4.4f, 5.6f, e * 4.6f, e > 0 ? 0 : Mathf.Pi), 1.4f, 5, i == 1 ? Models.Glow : Models.Dark, i == 1 ? Stuff.Glow : Stuff.Glass);
        Walls(-9, 0, 8, 25, 8, wall);
        foreach (int e in new[] { 0, 1, 2, 3 })
            Pane(Side(-9, 21, 0, e * Mathf.Pi / 2) * new Transform3D(Basis.Identity, new(0, 0, 4.1f)), 2, 4, Models.Dark, Stuff.Glass);
        s.Box(-9, 25.2f, 0, 8.8f, 0.6f, 8.8f, p.Footing, Stuff.Plaster, 0.12f);
        s.Tube(Sketch.At(-9, 34.7f, 0, Mathf.Pi / 4), 5.6f, 0.15f, 18.5f, roof, Stuff.Metal, 4, 0.14f);
    }

    private void DrawDome()
    {
        string wall = p.Walls[3], roof = p.Copper[0];
        Walls(0, 0, 36, 11, 15, wall);
        Around(0, 0, 0, 36, 11, 15, true, 3.4f, 0.14);
        s.Box(0, 11.3f, 0, 36.8f, 0.8f, 15.8f, p.Footing, Stuff.Plaster, 0.12f);
        Walls(0, 0, 15, 14, 22, wall);
        Roof(0, 14, 0, 15, 22, 3, roof, wall, Stuff.Metal);
        for (int i = 0; i < 5; i++) s.Tube(Sketch.At(-5.6f + i * 2.8f, 6, 11.8f), 0.55f, 0.5f, 11, p.Footing, Stuff.Plaster, 8, 0.06f);
        s.Tube(Sketch.At(0, 17.5f, 0), 6.4f, 6.4f, 6, wall, Stuff.Plaster, 16, 0.12f);
        for (int i = 0; i < 4; i++)
        {
            float a = i * Mathf.Pi / 8, b = (i + 1) * Mathf.Pi / 8;
            s.Tube(Sketch.At(0, 20.5f + 7 * (MathF.Sin(a) + MathF.Sin(b)) / 2, 0), 6.8f * MathF.Cos(a), Math.Max(0.3f, 6.8f * MathF.Cos(b)), 7 * (MathF.Sin(b) - MathF.Sin(a)), roof, Stuff.Metal, 16, 0.1f);
        }
        s.Tube(Sketch.At(0, 28.7f, 0), 0.8f, 0.2f, 2.8f, p.Trim, Stuff.Metal, 8, 0.08f);
    }

    // A few floors of a tower with a bay, balconies or a small roof on one side.
    private void DrawFloors(int kind)
    {
        var (w, h, d) = (FloorSize.X, FloorSize.Y, FloorSize.Z);
        string wall = kind switch { 0 => p.Walls[0], 1 => p.Brick, _ => p.Paints[(kind - 2) % p.Paints.Length] };
        s.Box(0, h / 2, 0, w, h, d, wall, kind == 1 ? Stuff.Brick : Stuff.Plaster, 0.14f);
        Around(0, 0, 0, w, h, d, true, 3, 0.17);
        s.Box(0, h - 0.2f, 0, w + 0.7f, 0.5f, d + 0.7f, p.Tin[kind % p.Tin.Length], Stuff.Metal, 0.1f);
        float x = kind % 2 == 0 ? 3 : -3.4f;
        if (kind % 3 == 0)
        {
            s.Box(x, 6.4f, d / 2 + 0.9f, 4.6f, 6.4f, 2, p.Paints[(kind + 3) % p.Paints.Length], Stuff.Wood, 0.12f);
            foreach (float y in new[] { 5f, 8 }) Pane(Side(x, y, d / 2 + 1.95f, 0), 3, 1.6f, y > 6 ? Models.Glow : Models.Dark, y > 6 ? Stuff.Glow : Stuff.Glass);
            s.Box(Sketch.At(x, 10, d / 2 + 1.1f, tilt: 0.4f), new(5.4f, 0.25f, 2.8f), p.Tiles[0], Stuff.Brick, 0.1f);
        }
        else
            foreach (float y in new[] { 3.4f, 6.5f, 9.6f })
            {
                s.Box(x, y, d / 2 + 0.8f, 6, 0.25f, 1.7f, p.Planks[1], Stuff.Wood, 0.08f);
                s.Box(x, y + 0.9f, d / 2 + 1.6f, 6, 0.2f, 0.15f, p.Planks[0], Stuff.Wood, 0.05f);
            }
        if (kind % 3 == 1) s.Box(w / 2 + 0.7f, 7, 0, 1.5f, 5, 4, p.Paints[(kind + 1) % p.Paints.Length], Stuff.Wood, 0.1f);
    }

    // What ends a tower, as wide and deep as its floors.
    private void DrawCrown(int kind)
    {
        var (w, d) = (FloorSize.X, FloorSize.Z);
        if (kind == 0)
        {
            Roof(0, 0, 0, w, d, 7, p.Copper[0], p.Walls[1], Stuff.Metal);
            s.Box(3.6f, 5.4f, 1.4f, 1.3f, 6, 1.3f, p.Brick, Stuff.Brick, 0.1f);
        }
        else if (kind == 1)
        {
            // Two houses side by side on the roof, one higher.
            s.Box(-w / 4, 2.4f, 0, w / 2, 4.8f, d, p.Paints[1], Stuff.Wood, 0.12f);
            Windows(Side(-w / 4, 0.6f, d / 2, 0), w / 2, 4, 3, 0.5);
            Windows(Side(-w / 4, 0.6f, -d / 2, Mathf.Pi), w / 2, 4, 3, 0.3);
            Roof(-w / 4, 4.8f, 0, w / 2, d, 6, p.Tiles[1], p.Planks[0]);
            Roof(w / 4, 0, 0, w / 2, d, 5, p.Copper[1], p.Planks[1], Stuff.Metal);
        }
        else
        {
            s.Tube(Sketch.At(0, 5, 0, Mathf.Pi / 4), d * 0.72f, 0.2f, 10, p.Copper[2], Stuff.Metal, 4, 0.14f);
            s.Box(0, 0.2f, 0, w + 0.4f, 0.5f, d + 0.4f, p.Tin[0], Stuff.Metal, 0.1f);
            s.Limb(new(0, 9.4f, 0), new(0, 15, 0), 0.18f, 0.1f, p.Tin[1], Stuff.Metal, 4, 0.06f);
        }
    }

    // Two metres wide before it is stretched, with a beach around it. It lies a little above level land.
    private void DrawPond()
    {
        s.Wobble = 0;
        s.Tube(Sketch.At(0, -0.15f, 0), 1.12f, 1.1f, 0.5f, p.Sand[1], Stuff.Plain, 22, 0.05f, 0);
        s.Tube(Sketch.At(0, -0.1f, 0), 1, 0.98f, 0.54f, p.Water[1], Stuff.Plain, 22, 0.05f, 0);
    }
}
