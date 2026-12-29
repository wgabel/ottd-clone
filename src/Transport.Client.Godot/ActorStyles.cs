using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

// Short words for making layers in metres.
internal static class Part
{
    public static ImmutableArray<Layer> ToImmutable(this IEnumerable<Layer> layers) => [.. layers];

    public static Layer Box(string name, double w, double h, double d)
    {
        double unit = Math.Max(w, Math.Max(h, d));
        double Share(double side) => Math.Clamp(Math.Round(side / unit * 100, 2), 0.1, 300);
        return new() { Name = name, Unit = Math.Clamp(Math.Round(unit, 3), 0.001, 1000), SizeX = Share(w), SizeY = Share(h), SizeZ = Share(d) };
    }

    public static Layer Drum(string name, double w, double h, double d, double taper = 0) => Box(name, w, h, d) with { Roundness = 100, Upright = true, Facets = 4, Taper = taper };
    public static Layer Ball(string name, double w, double h, double d) => Box(name, w, h, d) with { Roundness = 100, Facets = 3 };
    // The ridge goes from left to right.
    public static Layer Gable(string name, double w, double h, double d, double taper = 0) => Box(name, w, h, d) with { Form = Form.Roof, Taper = taper };
    public static Layer Gate(string name, double w, double h, double d, double open, double pointed) => Box(name, w, h, d) with { Form = Form.Arch, Facets = 3, Opening = open, Pointed = pointed };
    public static Layer Flow(string name, double w, double h, double d, string outline, double facets = 3) =>
        Box(name, w, h, d) with { Form = Form.Flowing, Facets = facets, Outline = global::Flow.Starts.First(s => s.Name == outline).Outline };
    // Pointed from every side.
    public static Layer Spire(string name, double w, double h) => Box(name, w, h, w) with { Taper = 97 };

    public static Layer Holding(this Layer layer, params Layer?[] children) => layer with { Children = layer.Children.AddRange(children.OfType<Layer>()) };
    public static Layer Top(this Layer l, double x = 0, double z = 0) => l with { OffsetX = Math.Round(x, 1), OffsetY = 100, OffsetZ = Math.Round(z, 1) };
    // On the wall that faces a way: 0 is the front, and then counterclockwise from above.
    public static Layer Wall(this Layer l, int side, double along, double up)
    {
        var (x, z, turn) = (side & 3) switch { 0 => (along, 100.0, 0), 1 => (100.0, -along, 90), 2 => (-along, -100.0, 180), _ => (-100.0, along, -90) };
        return l with { OffsetX = Math.Round(x, 1), OffsetY = Math.Round(up, 1), OffsetZ = Math.Round(z, 1), TurnY = turn };
    }
    // Several in a row on one wall.
    public static Layer Row(this Layer l, int side, int count, double span, double up)
    {
        if (count < 2) return l.Wall(side, 0, up);
        double gap = Math.Round(2 * span / (count - 1), 1);
        return l.Wall(side, 0, up) with { Pattern = Pattern.Line, Count = count, SpacingX = side % 2 == 0 ? gap : 0, SpacingZ = side % 2 == 1 ? gap : 0 };
    }
    // The front of each copy looks away from the middle.
    public static Layer Around(this Layer l, int count, double radius, double up) => l with { Pattern = Pattern.Circle, Count = count, Radius = Math.Round(radius, 1), OffsetX = 0, OffsetZ = 0, OffsetY = Math.Round(up, 1), TurnY = l.TurnY == 0 ? 90 : l.TurnY };
    public static Layer Stacked(this Layer l, int count, double from, double to) => l with { Pattern = Pattern.Line, Count = count, OffsetY = Math.Round(from, 1), SpacingY = Math.Round((to - from) / (count - 1), 1) };
    public static Layer Corners(this Layer l, double at, double up) => l with { Pattern = Pattern.Mirror, Along = Godot.Vector3.Axis.Y, OffsetX = Math.Round(at, 1), OffsetZ = Math.Round(at, 1), OffsetY = Math.Round(up, 1) };
    public static Layer Pair(this Layer l, double x, double up, double z = 0) => l with { Pattern = Pattern.Mirror, Along = Godot.Vector3.Axis.X, OffsetX = Math.Round(x, 1), OffsetY = Math.Round(up, 1), OffsetZ = Math.Round(z, 1) };

    public static Layer Scaled(Layer l, double by) => l with { Unit = Math.Clamp(Math.Round(l.Unit * by, 3), 0.001, 1000), Children = l.Children.Select(c => Scaled(c, by)).ToImmutable() };
    // A motif is made 10 m high from the ground to the top of its first shape.
    public static Layer Tall(this Layer motif, double metres) => Scaled(motif, metres / 10);
}

// The shapes of each style for random places. Sizes are in metres. The first shape of everything here stands on the ground.
internal static class ActorStyles
{
    // What can fall off.
    public static readonly HashSet<string> Tops = ["roof", "spire", "dome", "cap", "hat", "crown", "chimney", "lantern", "head"];

    public static Layer Core(Style style, Dice d) => style switch
    {
        Style.Industrial => IndustrialCore(d), Style.Organic => OrganicCore(d), Style.Gothic => GothicCore(d), Style.Byzantine => ByzantineCore(d), Style.ArtDeco => DecoCore(d), _ => BrutalCore(d)
    };

    // Industrial: drums, bands, pipes and chimneys, bolted together.
    private static Layer IndustrialCore(Dice d)
    {
        switch (d.Whole(0, 2))
        {
            // A furnace with its pipes.
            case 0:
            {
                double w = d.Real(13, 18), h = d.Real(20, 28);
                return Part.Drum("furnace", w, h, w, d.Real(20, 45)).Holding(
                    Part.Drum("band", w * 1.06, 0.9, w * 1.06).Stacked(d.Whole(3, 5), -80, 70),
                    (Part.Drum("great pipe", 2.2, h * 0.95, 2.2) with { TurnX = 0 }).Around(d.Whole(3, 5), 118, Down(h, h * 0.95)),
                    Part.Drum("gallery", w * 0.95, 0.6, w * 0.95).Holding(Part.Box("post", 0.3, 1.4, 0.3).Around(10, 90, 100)).Top(),
                    Part.Drum("cap", w * 0.45, h * 0.18, w * 0.45, 35).Top().Holding(
                        (Part.Flow("bent pipe", 3, h * 0.35, 3, "Dome") with { Outline = Tube, Bend = 75, Facets = 2 }).Top()));
            }
            // A works hall with a saw-tooth roof and chimneys.
            case 1:
            {
                double w = d.Real(24, 32), h = d.Real(8, 11), deep = d.Real(13, 18);
                int teeth = d.Whole(4, 6), stacks = d.Whole(2, 4);
                return Part.Box("works", w, h, deep).Holding(
                    Part.Gable("saw roof", deep, h * 0.45, w / teeth).Top() with { TurnY = 90, Pattern = Pattern.Line, Count = teeth, SpacingX = Math.Round(200.0 * w / teeth / (w + deep), 1) },
                    Part.Box("window", 1.7, h * 0.45, 0.4).Row(0, teeth + 2, 82, 0), Part.Box("window", 1.7, h * 0.45, 0.4).Row(2, teeth + 2, 82, 0),
                    Part.Gate("gate", 4, h * 0.6, 0.8, 70, 0).Wall(1, 0, -100 + 100 * 0.6 / 1.6),
                    Chimney(2.6, d.Real(24, 34)) with { OffsetX = -70, OffsetZ = -100, OffsetY = 60, Pattern = Pattern.Line, Count = stacks, SpacingX = 32, StraySize = 14 });
            }
            // A pithead with its wheel.
            default:
            {
                double h = d.Real(22, 30), w = d.Real(11, 14);
                return Part.Box("engine house", w * 1.5, h * 0.32, w * 1.2).Holding(
                    Part.Box("window", 1.3, h * 0.16, 0.4).Row(0, 4, 75, 0),
                    (Part.Box("leg", 1.1, h * 0.72, 1.1) with { TurnZ = 9 }).Corners(48, 100),
                    Part.Box("deck", w * 0.95, 1, w * 0.95) with { OffsetY = 215 },
                    Part.Box("deck", w * 0.75, 1, w * 0.75) with { OffsetY = 395 },
                    Part.Box("winding room", w * 0.8, h * 0.18, w * 0.7).Holding(
                        Part.Gable("roof", w * 0.95, h * 0.1, w * 0.85).Top(),
                        (Part.Drum("wheel", h * 0.24, 0.8, h * 0.24) with { TurnX = 90, OffsetZ = 110, OffsetY = 30 }).Holding(Part.Ball("hub", 1.6, 1.8, 1.6))) with { OffsetY = 260 },
                    (Part.Box("brace", 1.2, h * 0.95, 1.2) with { TurnX = -28 }).Pair(45, 140, 145),
                    Chimney(2, h * 0.9) with { OffsetX = -80, OffsetZ = -80, OffsetY = 100 });
            }
        }
    }

    private static readonly ImmutableArray<Spot> Tube = [new(0, 100), new(70, 99), new(75, 50), new(75, 0), new(75, -50), new(75, -100)];
    private static readonly ImmutableArray<Spot> Stem = [new(0, 100), new(62, 98), new(48, 40), new(45, -20), new(60, -70), new(100, -100)];
    private static double Down(double parent, double child) => -100 * (parent - child) / (parent + child);

    private static Layer Chimney(double w, double h) => Part.Drum("chimney", w, h, w, 30).Holding(Part.Drum("ring", w * 0.95, 0.7, w * 0.95).Stacked(3, 20, 85), Part.Drum("lip", w * 0.95, 1, w * 0.95).Top());

    // Organic: shells, stems and hats that seem to have grown.
    private static Layer OrganicCore(Dice d)
    {
        double lobes = d.Whole(5, 9);
        switch (d.Whole(0, 2))
        {
            // One great mushroom with smaller ones on it.
            case 0:
            {
                double w = d.Real(24, 30), h = d.Real(17, 24);
                return (Part.Flow("stem", w * 0.55, h, w * 0.55, "Bell", 4) with { Outline = Stem, Lobes = lobes, LobeDepth = 14, Twist = d.Real(-50, 50) }).Holding(
                    (Part.Flow("hat", w, h * 0.5, w * 0.92, "Mushroom", 4) with { Lobes = lobes, LobeDepth = 12, Droop = 30, Uneven = 18, OffsetY = 88 }).Holding(
                        (Part.Flow("hat", w * 0.42, h * 0.28, w * 0.42, "Mushroom") with { Uneven = 25 }).Top(25, 10), Part.Ball("blister", 2.4, 1.5, 2.4).Around(d.Whole(5, 8), 60, 60) with { StraySize = 45, StrayPosition = 25 }),
                    Part.Ball("round window", 2, 2.6, 0.8).Around(d.Whole(5, 7), 100, -15), Part.Gate("door", 3, 4.5, 1.4, 60, 25).Wall(0, 0, -80));
            }
            // Shells that lie over each other.
            case 1:
            {
                double w = d.Real(24, 32), h = d.Real(13, 18);
                return (Part.Flow("shell", w, h, w * 0.8, "Dome", 5) with { Lobes = lobes, LobeDepth = 25, Twist = d.Real(20, 60), Uneven = 20 }).Holding(
                    (Part.Flow("shell", w * 0.6, h * 0.95, w * 0.5, "Dome", 4) with { Lobes = lobes, LobeDepth = 25, Bend = 25 }).Holding(
                        (Part.Flow("lantern", w * 0.2, h * 0.7, w * 0.2, "Onion") with { Bend = 20 }).Top()) with { OffsetX = 15, OffsetY = 62 },
                    (Part.Flow("shell", w * 0.5, h * 0.6, w * 0.45, "Dome", 4) with { Uneven = 25 }).Pair(85, Down(h, h * 0.6), 20),
                    (Part.Flow("mouth", w * 0.3, h * 0.5, w * 0.35, "Dome") with { OffsetZ = 95, OffsetY = Math.Round(Down(h, h * 0.5)) }).Holding(Part.Gate("door", 2.6, 4, 2, 60, 10).Wall(0, 0, -60)));
            }
            // A stalk with floors like leaves.
            default:
            {
                double w = d.Real(18, 24), h = d.Real(26, 34);
                var trunk = Part.Flow("trunk", w * 0.6, h, w * 0.6, "Bell", 4) with { Outline = Stem, Bend = d.Real(8, 22) * d.Sign, Lobes = lobes, LobeDepth = 18, Twist = 70 };
                for (int i = 0; i < 3; i++)
                    trunk = trunk.Holding((Part.Flow("leaf floor", w * (1 - i * 0.2), h * 0.13, w * (0.95 - i * 0.2), "Mushroom") with { Lobes = lobes, LobeDepth = 22, Droop = 35, Uneven = 15, OffsetY = -42 + i * 48, TurnY = i * 25 })
                        .Holding(Part.Flow("pod", w * 0.2, h * 0.11, w * 0.2, "Onion").Around(4 - i, 62, 100)));
                return trunk.Holding((Part.Flow("hat", w * 0.55, h * 0.24, w * 0.55, "Onion") with { Lobes = lobes, LobeDepth = 15, Twist = 60 }).Top());
            }
        }
    }

    // Gothic: everything points up. Ribs and buttresses repeat between pointed windows.
    private static Layer GothicCore(Dice d)
    {
        double point = d.Real(60, 100);
        if (d.Chance(0.6))
        {
            // A nave with a tower or two in front.
            double w = d.Real(10, 13), h = d.Real(11, 15), deep = d.Real(24, 30), tower = w * d.Real(0.42, 0.55), rise = h * d.Real(1.7, 2.2);
            int bays = d.Whole(4, 6);
            bool twin = d.Chance(0.5);
            var front = Steeple(tower, rise, d.Real(0.6, 0.9), point);
            var nave = Part.Box("nave", w, h, deep).Holding(
                Part.Gable("roof", deep, h * 0.8, w * 1.12).Top() with { TurnY = 90 },
                twin ? front.Pair(100, Down(h, rise), 100) : front with { OffsetZ = 100, OffsetY = Math.Round(Down(h, rise)) },
                Part.Gate("rose gate", w * 0.45, h * 0.75, 1.6, 65, point) with { OffsetZ = twin ? 100 : 160, OffsetY = Math.Round(Down(h, h * 0.75)) });
            foreach (int side in new[] { 1, 3 })
                nave = nave.Holding(Part.Gate("window", deep / bays * 0.42, h * 0.62, 0.5, 45, point).Row(side, bays, 74, 0),
                    Part.Box("buttress", 0.9, h * 1.05, 2.6).Holding(Part.Spire("pinnacle", 1.1, h * 0.3).Top(0, 40)).Row(side, bays + 1, 92, Down(h, h * 1.05)));
            // The arms of the cross.
            return nave.Holding((Part.Box("transept", w * 0.8, h * 0.95, w * 0.8).Holding(Part.Gable("roof", w * 0.8, h * 0.7, w * 0.9).Top(), Part.Gate("window", w * 0.4, h * 0.65, 0.5, 45, point).Wall(1, 0, 0))).Pair(100, Down(h, h * 0.95), -35),
                Part.Drum("flèche base", 2.4, h * 0.5, 2.4).Holding(Part.Spire("spire", 2.6, h * 0.9).Top()) with { OffsetY = 210, OffsetZ = -35 });
        }
        // One great tower, held by a ring of buttresses.
        double wide = d.Real(12, 15), high = d.Real(20, 27);
        return (Part.Drum("keep", wide, high, wide, 12) with { Facets = 2 }).Holding(
            (Part.Spire("spire", wide * 0.95, high * d.Real(0.7, 1)) with { Roundness = 100, Upright = true, Facets = 2 }).Top(),
            Part.Gate("window", 2.2, high * 0.45, 0.8, 45, point).Around(8, 100, 15),
            Part.Spire("pinnacle", 1.5, high * 0.3).Around(8, 85, 100),
            Part.Box("buttress", 1.2, high * 0.62, 5).Holding(Part.Spire("pinnacle", 1.3, high * 0.24).Top(0, 60), Part.Box("flying rib", 0.8, 0.9, 5) with { OffsetZ = -90, OffsetY = 80, TurnX = 32 }).Around(8, 128, Down(high, high * 0.62)),
            Part.Gate("gate", 5, high * 0.4, 9, 60, point) with { OffsetZ = 110, OffsetY = Math.Round(Down(high, high * 0.4)) });
    }

    private static Layer Steeple(double w, double h, double top, double point) => Part.Box("tower", w, h, w).Holding(
        (Part.Spire("spire", w * 0.95, h * top) with { Roundness = 60, Upright = true, Facets = 1 }).Top(), Part.Spire("pinnacle", w * 0.2, h * 0.22).Corners(82, 100),
        Part.Gate("lancet", w * 0.36, h * 0.3, 0.5, 45, point).Around(4, 100, 55), Part.Box("ledge", w * 1.12, 0.5, w * 1.12).Stacked(3, -30, 95));

    // Byzantine: domes on drums on heavy blocks, large ones carried by smaller ones.
    private static Layer ByzantineCore(Dice d)
    {
        double w = d.Real(17, 22), h = w * d.Real(0.45, 0.6);
        bool onion = d.Chance(0.35);
        var great = Dome(w * 0.72, w * (onion ? 0.7 : 0.42), w * d.Real(0.14, 0.3), onion, 12);
        var hall = Part.Box("hall", w, h, w).Holding(great.Top(),
            Part.Gate("niche", 2.4, h * 0.6, 0.6, 55, 0).Row(0, 5, 78, -15), Part.Gate("niche", 2.4, h * 0.6, 0.6, 55, 0).Row(1, 5, 78, -15), Part.Gate("niche", 2.4, h * 0.6, 0.6, 55, 0).Row(3, 5, 78, -15),
            Part.Box("cornice", w * 1.05, 0.7, w * 1.05) with { OffsetY = 88 });
        hall = d.Chance(0.5)
            // Half domes lean on all four sides.
            ? hall.Holding(Part.Drum("apse", w * 0.55, h * 0.85, w * 0.55).Holding(Part.Flow("dome", w * 0.57, w * 0.27, w * 0.57, "Dome", 3).Top(), Part.Gate("window", 1.4, h * 0.35, 0.5, 50, 0).Around(9, 100, 20)).Around(4, 88, Down(h, h * 0.85)))
            // Small domes stand on the corners.
            : hall.Holding(Dome(w * 0.27, w * (onion ? 0.32 : 0.17), w * 0.2, onion, 6).Corners(74, 100));
        double tower = h * d.Real(2, 2.7);
        return hall.Holding((Part.Drum("minaret", w * 0.13, tower, w * 0.13, 15).Holding(Part.Drum("balcony", w * 0.2, 0.7, w * 0.2) with { OffsetY = 70 }, Part.Flow("cap", w * 0.14, w * 0.24, w * 0.14, "Onion").Top()))
            .Pair(118, Down(h, tower), d.Pick(-90, 90)));
    }

    // A dome on a drum with windows and a small ball on top.
    private static Layer Dome(double w, double h, double drum, bool onion, int windows) => Part.Drum("drum", w * 0.94, drum, w * 0.94).Holding(
        Part.Gate("window", w * 0.11, drum * 0.75, w * 0.04, 45, 0).Around(windows, 100, 0),
        (Part.Flow("dome", w * (onion ? 1.1 : 1), h, w * (onion ? 1.1 : 1), onion ? "Onion" : "Dome", 4) with { Lobes = onion ? 12 : 0, LobeDepth = 6 }).Top().Holding(Part.Ball("finial", w * 0.09, w * 0.16, w * 0.09).Top()));

    // Art Deco: setbacks, upright fins and a stepped crown.
    private static Layer DecoCore(Dice d)
    {
        // A long low hall with round ends and one tall blade.
        if (d.Chance(0.4))
        {
            double lw = d.Real(28, 34), lh = d.Real(8, 10), ld = d.Real(13, 16), blade = d.Real(28, 38);
            Layer Low(string name, double by, double high) => Part.Box(name, lw * by, high, ld * by) with { Roundness = 90, Upright = true, Facets = 5 };
            return Low("hall", 1, lh).Holding(Low("canopy", 1.06, 0.7) with { OffsetY = -35 }, Low("cornice", 1.03, 0.6) with { OffsetY = 92 },
                Low("setback", 0.72, lh * 0.45).Top().Holding(Low("setback", 0.45, lh * 0.35).Top()), Part.Box("window", 1.4, lh * 0.4, 0.4).Row(0, 7, 60, 25), Part.Box("window", 1.4, lh * 0.4, 0.4).Row(2, 7, 60, 25),
                Part.Box("blade", 4.5, blade, 3.5).Holding(Part.Box("fin", 1.2, blade * 1.12, 5.4) with { OffsetY = 6 }, Part.Box("fin", 7, blade * 0.85, 1.2) with { OffsetY = -10 }, Part.Spire("mast", 1.6, blade * 0.3).Top(),
                    Part.Drum("ring", 7.5, 0.5, 7.5).Stacked(3, 55, 80)) with { OffsetX = Math.Round(d.Pick(-45, 0, 45) * 1.0), OffsetZ = 95, OffsetY = Math.Round(Down(lh, blade)) },
                Part.Gate("portal", 5, lh * 0.65, 3, 60, 0).Wall(0, d.Pick(-20, 20), Down(lh, lh * 0.65)));
        }
        double w = d.Real(15, 19), h = d.Real(11, 16), deep = w * d.Real(0.7, 1), shrink = d.Real(0.68, 0.8);
        int steps = d.Whole(3, 4);
        bool round = d.Chance(0.3);
        Layer Step(int i)
        {
            double size = Math.Pow(shrink, i), high = h * Math.Pow(0.85, i);
            var block = Part.Box(i == 0 ? "base" : "setback", w * size, high, deep * size) with { Roundness = round ? 45 : 0, Upright = true, Facets = 3 };
            int fins = Math.Max(3, 7 - i);
            block = block.Holding(Part.Box("cornice", w * size * 1.04, 0.5, deep * size * 1.04) with { OffsetY = 94, Roundness = block.Roundness, Upright = true });
            foreach (int side in new[] { 0, 2, 1, 3 }) block = block.Holding(Part.Box("fin", 0.55, high * 1.1, 0.8).Row(side, side % 2 == 0 ? fins : Math.Max(3, fins - 2), 70, 8));
            if (i + 1 < steps) return block.Holding(Step(i + 1).Top());
            // The crown: thin steps and a mast.
            double c = Math.Min(w, deep) * size;
            return block.Holding(Part.Box("crown", c * 0.7, c * 0.3, c * 0.7).Holding(Part.Box("crown", c * 0.48, c * 0.3, c * 0.48).Holding(Part.Spire("mast", c * 0.24, c * d.Real(1, 2)).Top()).Top(), Part.Gate("sunburst", c * 0.6, c * 0.75, 0.4, 0, 0).Around(4, 100, 10)).Top());
        }
        var tower = Step(0);
        return tower.Holding((Part.Box("wing", w * 0.6, h * 0.6, deep * 0.8).Holding(Part.Box("setback", w * 0.4, h * 0.22, deep * 0.6).Top(), Part.Box("fin", 0.5, h * 0.62, 0.7).Row(0, 4, 72, 5), Part.Box("fin", 0.5, h * 0.62, 0.7).Row(2, 4, 72, 5))).Pair(100, Down(h, h * 0.6)),
            Part.Gate("portal", w * 0.3, h * 0.7, 1.8, 55, 0).Wall(0, 0, Down(h, h * 0.7)));
    }

    // Brutalist: heavy blocks that hang over narrow ones, with deep grids of windows.
    private static Layer BrutalCore(Dice d)
    {
        double w = d.Real(20, 27), h = d.Real(5, 7), deep = d.Real(12, 16);
        int floors = d.Whole(2, 4);
        bool slab = d.Chance(0.5), ribs = d.Chance(0.6);
        Layer Floor(int i)
        {
            double wide = w * (slab ? d.Real(0.75, 1) : 0.72 + i * 0.16), high = h * d.Real(0.85, 1.2);
            var block = Part.Box("block", wide, high, deep * (slab ? d.Real(0.8, 1) : 0.75 + i * 0.12)).Holding(Part.Box("neck", wide * 0.8, 1.4, deep * 0.6).Top());
            foreach (int side in new[] { 0, 2 })
                block = block.Holding(ribs
                    ? Part.Box("rib", 0.5, high * 0.8, 1.3).Row(side, 9, 90, 0) : Part.Box("window box", wide * 0.09, high * 0.45, 1.2).Row(side, 6, 78, 0));
            if (i + 1 < floors) { var neck = block.Children[0]; block = block with { Children = block.Children.SetItem(0, neck.Holding(Floor(i + 1).Top(slab ? d.Real(-18, 18) : 0, slab ? d.Real(-12, 12) : 0))) }; }
            else block = block.Holding(Part.Box("plant room", wide * 0.3, high * 0.5, deep * 0.4).Top(35, -20), Part.Drum("vent", 1.6, 2.6, 1.6).Top(-30, 15) with { Pattern = Pattern.Line, Count = 3, SpacingX = 16 });
            return block;
        }
        double shaft = h * (floors + d.Real(1.2, 2.4));
        var foot = Part.Box("foot", w * 0.5, h * 0.8, deep * 0.6);
        return foot.Holding(Floor(0).Top(),
            (Part.Box("pillar", 1.5, h * 0.8, deep * 0.35) with { Taper = 30 }).Pair(135, 0),
            Part.Box("stair tower", 4.5, shaft, 5).Holding(Part.Box("slit", 0.7, shaft * 0.8, 0.4).Wall(0, 0, 0), Part.Box("head", 6, 3, 6.5).Top()) with { OffsetX = Math.Round(190.0 * d.Sign), OffsetZ = -100, OffsetY = Math.Round(Down(h * 0.8, shaft)) });
    }

    // One small thing of a style, 10 m high. It comes back all over the place in different sizes.
    public static Layer Motif(Style style, Dice d)
    {
        switch (style)
        {
            case Style.Industrial:
                if (d.Chance(0.5))
                {
                    double w = d.Real(6, 9);
                    return Part.Drum("tank", w, 10, w).Holding(Part.Drum("band", w * 1.07, 0.6, w * 1.07).Stacked(d.Whole(2, 4), -65, 65), Part.Flow("cap", w, 2.6, w, "Dome").Top().Holding(Part.Drum("vent", 1.2, 2.4, 1.2).Top()),
                        Part.Drum("pipe", 0.9, 11, 0.9) with { OffsetX = 112, OffsetY = 5 });
                }
                else
                {
                    double w = d.Real(9, 13);
                    return Part.Box("shed", w, 10, w * 0.8).Holding(Part.Gable("roof", w * 1.12, 4.5, w * 0.92).Top().Holding(Part.Drum("chimney", 1.5, 7, 1.5) with { OffsetX = 45, OffsetY = 85 }), Part.Box("window", 1.8, 3, 0.5).Row(0, 3, 65, 15), Part.Box("lean-to", w * 0.5, 5.5, 4).Wall(1, 0, Down(10, 5.5)));
                }
            case Style.Organic:
                if (d.Chance(0.5))
                {
                    double w = d.Real(9, 13);
                    return (Part.Flow("stem", w * 0.55, 10, w * 0.55, "Bell") with { Outline = Stem, Uneven = 15 }).Holding(Part.Flow("hat", w * 1.1, 6, w * 1.1, "Mushroom") with { Lobes = d.Whole(0, 6), LobeDepth = 14, Droop = 25, Uneven = 20, OffsetY = 85 }, Part.Ball("round window", 1.8, 2.2, 0.8).Around(3, 100, -10));
                }
                else
                {
                    double w = d.Real(7, 10);
                    return (Part.Flow("pod", w, 10, w, "Onion", 4) with { Lobes = d.Whole(5, 8), LobeDepth = 14, Twist = d.Real(-60, 60), Bend = d.Real(-15, 15) }).Holding(Part.Ball("round window", 1.6, 2, 0.8).Around(4, 100, -20), Part.Flow("sprout", w * 0.35, 4, w * 0.35, "Onion") with { OffsetX = 80, OffsetY = 10, TurnZ = -30 });
                }
            case Style.Gothic:
                return d.Chance(0.6) ? Steeple(d.Real(3.6, 5), 10, d.Real(0.7, 1.1), 90)
                    : Part.Box("chapel", 6, 10, 9).Holding(Part.Gable("roof", 9.6, 7, 7).Top() with { TurnY = 90 }, Part.Gate("gate", 3, 6.5, 0.8, 60, 90).Wall(0, 0, Down(10, 6.5)), Part.Box("buttress", 0.8, 9, 1.4).Row(1, 3, 85, -5), Part.Box("buttress", 0.8, 9, 1.4).Row(3, 3, 85, -5), Part.Spire("pinnacle", 1.2, 6).Corners(90, 100));
            case Style.Byzantine:
            {
                bool onion = d.Chance(0.4);
                double w = d.Real(8, 11);
                return Part.Box("chapel", w, 10, w).Holding(Dome(w * 0.8, w * (onion ? 0.85 : 0.45), w * 0.3, onion, 6).Top(), Part.Gate("niche", w * 0.45, 6.5, 0.8, 55, 0).Around(4, 100, -20), Part.Box("cornice", w * 1.08, 0.7, w * 1.08) with { OffsetY = 90 });
            }
            case Style.ArtDeco:
            {
                double w = d.Real(5, 7.5);
                return Part.Box("pylon", w, 10, w).Holding(Part.Box("setback", w * 0.72, 4, w * 0.72).Holding(Part.Box("setback", w * 0.45, 3, w * 0.45).Holding(Part.Spire("mast", 0.9, 4).Top()).Top()).Top(),
                    Part.Box("fin", 0.5, 11.5, 0.8).Row(0, 3, 55, 7), Part.Box("fin", 0.5, 11.5, 0.8).Row(2, 3, 55, 7), Part.Box("fin", 0.5, 11.5, 0.8).Row(1, 3, 55, 7), Part.Box("fin", 0.5, 11.5, 0.8).Row(3, 3, 55, 7));
            }
            default:
            {
                double w = d.Real(4.5, 7);
                return (Part.Box("shaft", w, 10, w * 0.8) with { Taper = d.Pick(0, 15) }).Holding(Part.Box("head", w * 1.7, 4, w * 1.4).Top().Holding(Part.Box("window box", 1.1, 2, 0.9).Row(0, 4, 72, 0), Part.Box("window box", 1.1, 2, 0.9).Row(2, 4, 72, 0), Part.Box("plant room", w * 0.6, 1.6, w * 0.5).Top(-30)), Part.Box("slit", 0.8, 7, 0.5).Wall(0, 0, 0));
            }
        }
    }

    // A room that was added to something else.
    public static Layer Annex(Style style, Dice d, double size)
    {
        double w = size * d.Real(0.8, 1.2), h = size * d.Real(0.6, 1), deep = size * d.Real(0.6, 0.9);
        return style switch
        {
            Style.Industrial => d.Chance(0.4)
                ? (Part.Drum("boiler", deep * 0.8, h * 1.2, deep * 0.8)).Holding(Part.Flow("cap", deep * 0.8, h * 0.25, deep * 0.8, "Dome").Top().Holding(Part.Drum("chimney", size * 0.12, h, size * 0.12).Top()), Part.Drum("band", deep * 0.86, 0.5, deep * 0.86).Stacked(3, -60, 60))
                : Part.Box("shed", w, h, deep).Holding(Part.Gable("roof", w * 1.1, h * 0.4, deep * 1.15).Top(), Part.Box("window", w * 0.16, h * 0.35, 0.4).Row(0, 3, 62, 10), Part.Drum("chimney", size * 0.12, h * 1.1, size * 0.12) with { OffsetX = 60, OffsetY = 110 }),
            Style.Organic => (Part.Flow("bulge", w, h, deep * 1.2, "Dome", 4) with { Uneven = 30, Lobes = d.Whole(0, 5), LobeDepth = 12 }).Holding(Part.Ball("round window", size * 0.2, size * 0.25, size * 0.1).Around(3, 100, 0), (Part.Flow("sprout", size * 0.3, h * 0.8, size * 0.3, "Onion") with { Bend = 30 }).Top()),
            Style.Gothic => Part.Box("chapel", w * 0.8, h, deep).Holding(Part.Gable("roof", deep, h * 0.8, w * 0.9).Top() with { TurnY = 90 }, Part.Gate("window", w * 0.35, h * 0.65, 0.5, 50, 90).Wall(0, 0, 0), Part.Spire("pinnacle", size * 0.12, h * 0.6).Corners(90, 100)),
            Style.Byzantine => Part.Drum("apse", w, h, w).Holding(Part.Flow("dome", w * 1.04, w * 0.5, w * 1.04, "Dome", 3).Top().Holding(Part.Ball("finial", size * 0.1, size * 0.18, size * 0.1).Top()), Part.Gate("window", size * 0.18, h * 0.5, 0.5, 50, 0).Around(8, 100, 0)),
            Style.ArtDeco => Part.Box("wing", w, h, deep).Holding(Part.Box("setback", w * 0.75, h * 0.35, deep * 0.75).Top().Holding(Part.Box("setback", w * 0.45, h * 0.3, deep * 0.45).Top()), Part.Box("fin", size * 0.06, h * 1.1, 0.6).Row(0, 5, 78, 5)),
            _ => Part.Box("neck", w * 0.6, h * 0.5, deep * 0.7).Holding(Part.Box("block", w * 1.2, h * 0.7, deep * 1.15).Top().Holding(Part.Box("rib", size * 0.06, h * 0.6, 0.8).Row(0, 6, 88, 0), Part.Box("plant room", w * 0.3, h * 0.25, deep * 0.4).Top(40)))
        };
    }

    // One small thing on a wall or a roof of this width and height.
    public static Layer Bit(Style style, Dice d, double w, double h)
    {
        int side = d.Whole(0, 3);
        double along = d.Real(-75, 75), up = d.Real(-40, 70), size = Math.Clamp(Math.Min(w, h) * 0.16, 0.5, 2.6);
        switch (style)
        {
            case Style.Industrial:
                return d.Whole(0, 5) switch
                {
                    0 => Part.Drum("pipe", size * 0.4, h * 0.85, size * 0.4).Holding(Part.Drum("joint", size * 0.6, size * 0.3, size * 0.6).Stacked(2, -50, 60)).Wall(side, along, 5),
                    1 => Part.Box("vent", size, size * 1.1, size * 0.8).Holding(Part.Box("hood", size * 1.2, size * 0.2, size).Top()).Wall(side, along, up),
                    2 => (Part.Drum("side tank", size * 1.5, size * 3, size * 1.5) with { Upright = false, Facets = 2 }).Holding(Part.Box("strut", size * 0.3, size * 2, size * 0.3).Pair(0, -90) with { OffsetX = 0, OffsetZ = -60, Pattern = Pattern.None }).Wall(side, along, up),
                    3 => Part.Box("ladder", size * 0.6, h * 0.9, size * 0.2).Wall(side, along, 5),
                    4 => (Part.Flow("elbow", size * 0.9, size * 3, size * 0.9, "Dome", 2) with { Outline = Tube, Bend = 90 }).Top(along * 0.8, d.Real(-70, 70)),
                    _ => Part.Box("hoist", size * 0.6, size * 0.6, size * 3).Holding(Part.Box("rope", 0.15, size * 2.4, 0.15) with { OffsetZ = 85, OffsetY = -100 }).Wall(side, along * 0.5, 75)
                };
            case Style.Organic:
                return d.Whole(0, 2) switch
                {
                    0 => (Part.Flow("shelf", size * 3, size * 1.1, size * 2.4, "Mushroom") with { Uneven = 25 }).Wall(side, along, up),
                    1 => Part.Ball("blister", size * 1.5, size * 1.8, size).Wall(side, along, up),
                    _ => (Part.Flow("sprout", size, size * 3, size, "Onion", 2) with { Bend = 40 }).Top(along * 0.7, d.Real(-60, 60))
                };
            case Style.Gothic:
                return d.Whole(0, 2) switch
                {
                    0 => Part.Box("bay", size * 1.4, size * 2.6, size).Holding(Part.Spire("spire", size * 1.5, size * 2).Top()).Wall(side, along, up),
                    1 => Part.Gate("lancet", size * 0.9, size * 2.6, 0.4, 45, 90).Wall(side, along, up),
                    _ => (Part.Box("gargoyle", size * 0.35, size * 0.4, size * 1.7) with { Taper = 40 }).Wall(side, along, 85)
                };
            case Style.Byzantine:
                return d.Whole(0, 2) switch
                {
                    0 => Part.Drum("turret", size, size * 1.5, size).Holding(Part.Flow("dome", size * 1.1, size * 0.8, size * 1.1, "Dome").Top()).Top(along, d.Pick(-85, 85)),
                    1 => Part.Gate("niche", size * 1.4, size * 2.2, 0.5, 55, 0).Wall(side, along, up * 0.5),
                    _ => Part.Box("balcony", size * 2, size * 0.3, size).Holding(Part.Gate("door", size, size * 1.6, 0.4, 50, 0) with { OffsetY = 100, OffsetZ = -70 }).Wall(side, along, up * 0.5)
                };
            case Style.ArtDeco:
                return d.Whole(0, 2) switch
                {
                    0 => Part.Box("speed line", w * 0.7, size * 0.2, size * 0.4).Stacked(3, 45, 70) with { OffsetZ = side % 2 == 0 ? 100 : -100 },
                    1 => (Part.Box("bay", size * 2, h * 0.5, size) with { Roundness = 60, Upright = true }).Wall(side, along * 0.6, 0),
                    _ => Part.Box("flagpole", size * 0.15, size * 4, size * 0.15).Holding(Part.Ball("ball", size * 0.4, size * 0.4, size * 0.4).Top()).Top(along, d.Pick(-80, 80))
                };
            default:
                return d.Whole(0, 2) switch
                {
                    0 => Part.Box("overhang", size * 3, size * 1.6, size * 2).Holding(Part.Box("slit", size * 2.2, size * 0.4, 0.3).Wall(0, 0, 0)).Wall(side, along * 0.7, up),
                    1 => (Part.Box("fin", size * 0.4, h * 0.9, size * 1.4) with { Taper = 30 }).Wall(side, along, 0),
                    _ => Part.Box("roof light", size * 1.3, size, size * 1.3).Top(along, d.Real(-70, 70)) with { Pattern = Pattern.Line, Count = 3, SpacingX = 25 }
                };
        }
    }
}
