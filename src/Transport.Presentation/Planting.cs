using Transport.World;

namespace Transport.Presentation;

public enum Thing : byte { Conifer, Leafy, DeadTree, Grass, Fern, Stone, Patch, Concrete, Flowers, Rubble, Reeds, Irises, Lilies }

// What rules ask about a place. Much is how much grows there and Wet how wet it is, see Growth.cs. The borders of Much are uneven.
public readonly record struct Spot(uint Seed, double X, double Y, double Much, double Wet);

// None is the value of a map where a thing never appears and Full the value from which the map no longer holds it back.
// Between them the chance changes evenly, so regions blend into each other. None can be the higher one.
public readonly record struct Need(Func<Spot, double> Of, double None, double Full)
{
    public Need(WorldMap map, double none, double full) : this(s => map.At(s.Seed, s.X, s.Y), none, full) { }
    public double Fit(in Spot spot) => Math.Clamp((Of(spot) - None) / (Full - None), 0, 1);
}

public sealed record Rule(Thing Thing, double Chance, params Need[] Needs)
{
    public double At(in Spot spot)
    {
        double chance = Chance;
        foreach (var need in Needs)
        {
            if (chance == 0) break;
            chance *= need.Fit(spot);
        }
        return chance;
    }
}

// Says what grows and lies where. Everything decorative reads the same maps through these rules.
public static class Planting
{
    // Bare soil has a Much of up to 0.4, dry grass up to 0.75, meadow up to 0.9 and forest above.
    private static readonly Func<Spot, double> Much = s => s.Much, Wet = s => s.Wet;
    private static readonly WorldMap Ruin = WorldMaps.Ruin;

    // Noise of two sizes makes every border uneven, so that trees at the edge of a forest stand in groups. It is too weak to decide what grows.
    public static Spot Look(uint seed, Relief land, double x, double y)
    {
        double much = land.Growth.At(x, y);
        if (much is > 0.02 and < 0.98) much += 0.07 * (WorldMaps.Groups.At(seed, x, y) - 0.5) + 0.05 * (WorldMaps.Clearings.At(seed, x, y) - 0.5);
        return new(seed, x, y, Math.Clamp(much, 0, 1), land.Growth.Wet(x, y));
    }

    // Fertile land was cleared for fields long ago, so forests end there. Riches.cs reads the same map.
    private static readonly Need Uncleared = new(WorldMaps.Fertile, 0.8, 0.68);

    // Forests thin out over a wide edge, first to groups and then to single trees.
    private static readonly Need Edge = new(Much, 0.80, 0.93), Heart = new(Much, 0.84, 0.96);

    // One tree at most in every square of 6 m.
    public static readonly Rule[] Trees =
    [
        new(Thing.Conifer, 0.62, Edge, Heart, new(WorldMaps.TreeType, 0.38, 0.6), new(WorldMaps.Clearings, 0.08, 0.2), new(Ruin, 0.85, 0.65), Uncleared),
        new(Thing.Leafy, 0.5, Edge, Heart, new(WorldMaps.TreeType, 0.62, 0.4), new(WorldMaps.Clearings, 0.08, 0.2), new(Ruin, 0.9, 0.7), Uncleared),
        // Lone trees between the forest and the dry land.
        new(Thing.Leafy, 0.016, new Need(Much, 0.6, 0.82)),
        new(Thing.DeadTree, 0.012, new Need(Much, 0.6, 0.25)),
        new(Thing.DeadTree, 0.02, new Need(Much, 0.8, 0.93))
    ];

    // One plant or stone at most in every square of 5 m.
    public static readonly Rule[] Undergrowth =
    [
        new(Thing.Stone, 0.007),
        new(Thing.Stone, 0.02, new Need(Much, 0.4, 0.05)),
        new(Thing.Fern, 0.14, new Need(Much, 0.8, 0.95)),
        new(Thing.Grass, 0.85, new(Much, 0.3, 0.8), new(WorldMaps.Meadow, 0.3, 0.6)),
        new(Thing.Grass, 0.02)
    ];

    // Plants that stand in lakes, each between two distances from the shore in metres. One at most in every square of 3 m. They
    // leave most of a shore free, so that water still looks like water.
    public sealed record Belt(Rule Rule, double From, double To);
    public static readonly Belt[] InWater =
    [
        new(new(Thing.Irises, 0.3, new(Wet, 0.6, 0.8), new(WorldMaps.Reedbeds, 0.52, 0.7)), 0.6, 3),
        new(new(Thing.Reeds, 0.95, new(Wet, 0.6, 0.8), new(WorldMaps.Reedbeds, 0.58, 0.72)), 0.8, 8),
        new(new(Thing.Lilies, 0.4, new(Wet, 0.6, 0.8), new(WorldMaps.Reedbeds, 0.6, 0.85)), 6, 17)
    ];

    // Swamps and sand have trees and plants of their own. Of everything else they keep only a share.
    // Wood is how much of a forest their own trees are, from 0 to 1.
    public sealed record Habitat(double Kept, Rule[] Trees, Rule[] Plants, double Wood = 0);
    public static readonly Habitat Marsh = new(0.15, [new(Thing.DeadTree, 0.09)], [new(Thing.Reeds, 0.42), new(Thing.Fern, 0.14)]);
    public static readonly Habitat Dunes = new(0, [new(Thing.DeadTree, 0.006)], [new(Thing.Grass, 0.06), new(Thing.Stone, 0.012)]);

    // Fresh craters. Hardly anything is left.
    public static readonly Habitat Burnt = new(0, [new(Thing.DeadTree, 0.008)], [new(Thing.Stone, 0.03)]);

    // Craters where plants came back, mostly low ones so that the shape stays visible, and small ones that are too narrow for trees.
    public static readonly Habitat Hollow = new(0.08, [new(Thing.Leafy, 0.02)], [new(Thing.Grass, 0.5), new(Thing.Fern, 0.28)]);
    public static readonly Habitat Dent = new(0, [], [new(Thing.Grass, 0.2), new(Thing.Fern, 0.06)]);

    // Mountains below the tree line. Conifers stand between everything that grows there anyway.
    public static readonly Habitat Slopes = new(1, [new(Thing.Conifer, 0.3)], [], 0.7);

    // Ravines. Trees and ferns fill them from side to side.
    public static readonly Habitat Gorge = new(0.1, [new(Thing.Leafy, 0.6), new(Thing.Conifer, 0.18), new(Thing.DeadTree, 0.02)], [new(Thing.Fern, 0.5), new(Thing.Grass, 0.25)], 1);

    // Ravines come first. Burnt land is nothing else, and neither is a small crater. Hollows come after swamps, which are wetter. A place is never a swamp and sand. Swamps need wet land and sand needs dry land.
    public static (Habitat Kind, double Share) At(Relief land, in Spot spot) => At(land, spot, Dryness(land, spot));
    public static (Habitat Kind, double Share) At(Relief land, in Spot spot, double dryness)
    {
        double x = spot.X, y = spot.Y;
        return land.Wild(x, y) is > 0 and var wild ? (Gorge, wild) :
        land.Cover(x, y) is var (burnt, grown) && burnt > 0.1 ? (Burnt, burnt) :
        land.Dent(x, y) > 0 ? (Dent, 1) :
        Swamp(land, spot) is > 0 and var swamp ? (Marsh, swamp) :
        // Plants come back to an old crater only where the land around it is green. The others stay bare.
        grown * Math.Clamp((spot.Much - 0.72) / 0.1, 0, 1) is > 0 and var green ? (Hollow, green) :
        Wooded(land, x, y) is > 0 and var wooded ? (Slopes, wooded) : (Dunes, Sand(land, x, y, dryness));
    }

    // How much of a mountain forest there is, from 0 to 1. It begins above the foot and gets thin towards the tree line. Trees stand in
    // hollows and on the shaded side.
    private static double Wooded(Relief land, double x, double y)
    {
        double line = land.TreeLine(x, y);
        if (line <= 0) return 0;
        double height = Height(land, x, y);
        double share = Math.Clamp((height - 10) / 40, 0, 1) * Math.Clamp(2 * (1 - height / line), 0, 1);
        return share == 0 ? 0 : share * Math.Clamp((land.Growth.Shelter(x, y) - 0.05) / 0.45, 0, 1);
    }

    // Whether a tree finds hold on a mountain, and how large it gets there compared with others. The barer the land, the fewer
    // trees, and the higher the smaller. Chance is its own number from 0 to 1.
    public static bool Holds(Relief land, double x, double y, LandPoint at, double chance, out double size)
    {
        size = 1;
        double line = land.TreeLine(x, y);
        if (line <= 0) return true;
        size = 1 - 0.65 * Math.Clamp(at.Height / line, 0, 1);
        // The sides of a ravine are steep and overgrown all the same.
        return chance < 1.6 * (1 - at.Bare) || chance < land.Wild(x, y);
    }

    // How swampy a place is, from 0 to 1. Swamps lie on low land where it is very wet, and more often beside lakes.
    public static double Swamp(Relief land, in Spot spot)
    {
        double x = spot.X, y = spot.Y;
        if (spot.Wet < 0.78) return 0;
        // 1 on the shore. A lake is noticed up to a few hundred metres away.
        double shore = land.Water.IsDry ? 0 : Math.Clamp(1 + land.Water.At(x, y) / 0.24, 0, 1);
        double share = Math.Clamp((spot.Wet + 0.06 * shore - 0.84) / 0.08, 0, 1);
        if (share > 0) share *= Math.Clamp((WorldMaps.Swamp.At(spot.Seed, x, y) + 0.2 * shore - 0.5) / 0.16, 0, 1);
        if (share == 0 || land.IsFlat) return share;
        return share * Math.Clamp(1 - Height(land, x, y) / 2, 0, 1);
    }

    private static double Height(Relief land, double x, double y) => land.Alone((long)Math.Round(x / Relief.Cell), (long)Math.Round(y / Relief.Cell));

    // A beach is at most so many metres wide. Its shore makes up for land that is not dry enough for dunes.
    private const double Beach = 26, Shore = 2.45;

    // How sandy a place is, from 0 to 1. Dunes and beaches are the same sand: it lies where it is dry, and a shore needs less
    // dryness. The shader adds the shore in the same way, see ground.gdshader.
    public static double Sand(Relief land, in Spot spot) => Sand(land, spot.X, spot.Y, Dryness(land, spot));
    private static double Sand(Relief land, double x, double y, double dryness)
    {
        double shore = land.Water.IsDry ? 0 : Math.Clamp(1 + land.Water.Inside(x, y) / Beach, 0, 1);
        return Math.Clamp(dryness + Shore * shore, 0, 1);
    }

    // From -3 to 1. Sand begins above 0 without any help from a shore.
    public static double Dryness(Relief land, in Spot spot)
    {
        double x = spot.X, y = spot.Y;
        // Land at a lake is always wet, and a beach is left where the map of sand has some.
        double dry = Math.Max((0.42 - spot.Wet) / 0.13, -1.7);
        dry = Math.Min(Math.Min(dry, (WorldMaps.Sand.At(spot.Seed, x, y) - 0.5) / 0.14), 1);
        // Hills and hollows have none.
        if (dry > -3 && !land.IsFlat) dry -= 2 * Math.Abs(Height(land, x, y));
        return Math.Max(dry, -3);
    }

    // The chance that a splat of bare ground lies somewhere, and that it is concrete.
    public static readonly Rule[] Patches =
        [new(Thing.Patch, 0.3), new(Thing.Patch, 0.55, new Need(Much, 0.5, 0.1)), new(Thing.Patch, 0.6, new Need(Ruin, 0.6, 0.85))];
    public static readonly Rule Concrete = new(Thing.Concrete, 1, new(Ruin, 0.55, 0.75), new(WorldMaps.Concrete, 0.2, 0.45));
    public static readonly Rule Flowers = new(Thing.Flowers, 1, new(Much, 0.6, 0.8), new(WorldMaps.Flowers, 0.62, 0.85));
    public static readonly Rule Rubble = new(Thing.Rubble, 0.3, new Need(WorldMaps.Rubble, 0.4, 0.75));

    // Chance decides between all rules of a list at once, so things mix where several fit.
    public static Thing? Pick(Rule[] rules, Rule[] own, double kept, double share, in Spot spot, double chance)
    {
        foreach (var rule in own)
        {
            chance -= rule.Chance * share;
            if (chance < 0) return rule.Thing;
        }
        double alive = 1 - (1 - kept) * share;
        foreach (var rule in rules)
        {
            chance -= rule.At(spot) * alive;
            if (chance < 0) return rule.Thing;
        }
        return null;
    }

    // Nominal height of a tree in metres, from how deep in a forest it stands and its own chance, both from 0 to 1. Old parts of
    // a forest have tall trees and young parts low ones, and trees differ from their neighbors everywhere. At an edge
    // most are saplings with a few tall ones between them. The same is true for lone trees.
    public static double TreeHeight(uint seed, double x, double y, double deep, double chance)
    {
        const double least = 4, young = 9, old = 18;
        double usual = young + (old - young) * WorldMaps.TreeAge.At(seed, x, y) - least;
        double edge = 1.6 * chance * chance * chance, inside = 0.5 + chance;
        // Half as dense as the thickest forest already counts as inside.
        double share = Math.Clamp(2 * deep, 0, 1);
        return least + usual * (edge + (inside - edge) * share);
    }

    // How closely trees stand, from 0 to 1. Forests have their own floor.
    public static double Forest(in Spot spot, Habitat kind, double share) => Math.Max(kind.Wood * share, (1 - (1 - kind.Kept) * share) *
        Math.Min(1, Trees[0].At(spot) / Trees[0].Chance + Trees[1].At(spot) / Trees[1].Chance));
}
