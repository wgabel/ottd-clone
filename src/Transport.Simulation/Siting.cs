using Transport.World;

namespace Transport.Simulation;

// What can be good about a piece of land for a place, each from 0 to 1.
public enum Trait : byte { Coal, Iron, Oil, Fertile, Slope, Level, Shore, Ruin, Battle, Dry }

// Says how well land suits each kind of place, and why. All kinds follow the same formula and differ only in a table. It reads
// the seed and the natural land, so it gives the same answer at any time and nothing is saved.
public static class Siting
{
    // What each kind looks for, with weights in percent. The most important one comes first. Other kinds take any land.
    private static readonly Dictionary<ActorKind, (Trait Trait, int Percent)[]> Wants = new()
    {
        [ActorKind.CoalMine] = [(Trait.Coal, 80), (Trait.Slope, 20)],
        [ActorKind.IronMine] = [(Trait.Iron, 65), (Trait.Slope, 35)],
        [ActorKind.OilWell] = [(Trait.Oil, 75), (Trait.Dry, 25)],
        [ActorKind.Farm] = [(Trait.Fertile, 80), (Trait.Level, 20)],
        [ActorKind.City] = [(Trait.Shore, 50), (Trait.Ruin, 50)],
        [ActorKind.Steelworks] = [(Trait.Ruin, 60), (Trait.Level, 40)],
        [ActorKind.EngineWorks] = [(Trait.Ruin, 60), (Trait.Level, 40)],
        [ActorKind.ScrapPile] = [(Trait.Battle, 75), (Trait.Ruin, 25)],
        [ActorKind.Wreck] = [(Trait.Battle, 75), (Trait.Ruin, 25)]
    };

    // Kinds that live from what is in the ground, and all others that care about their land.
    private static readonly ActorKind[] Rooted = [ActorKind.CoalMine, ActorKind.IronMine, ActorKind.OilWell, ActorKind.Farm];
    private static readonly ActorKind[] Free = [ActorKind.City, ActorKind.Steelworks, ActorKind.ScrapPile];

    // Traits below this are too weak to be a reason.
    private const double Clear = Riches.Least;

    // The answers for all traits at a place, by their number.
    public static double[] Traits(uint seed, Relief land, double x, double y)
    {
        double here = Height(x, y), top = here, high = here, low = here;
        for (int i = 0; i < 8; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.PI / 4);
            double near = Height(x + 120 * cos, y + 120 * sin);
            (low, high) = (Math.Min(low, near), Math.Max(high, near));
            top = Math.Max(top, Math.Max(Height(x + 170 * cos, y + 170 * sin), Height(x + 260 * cos, y + 260 * sin)));
        }
        double Map(WorldMap map, double none, double full) => Math.Clamp((map.At(seed, x, y) - none) / (full - none), 0, 1);
        var all = new double[Enum.GetValues<Trait>().Length];
        all[(int)Trait.Coal] = Riches.Coal(seed, x, y);
        all[(int)Trait.Iron] = Riches.Iron(seed, x, y);
        all[(int)Trait.Oil] = Riches.Oil(seed, x, y);
        all[(int)Trait.Fertile] = Riches.Fertile(seed, land, here, x, y);
        // A hill that rises at least 3 m within 260 m. From 15 m on it is high enough.
        all[(int)Trait.Slope] = Math.Clamp((top - here - 3) / 12, 0, 1);
        all[(int)Trait.Level] = Math.Clamp(1 - (high - low - 1) / 8, 0, 1);
        // A shore within 350 m. From 100 m on it is close enough.
        all[(int)Trait.Shore] = land.Water.IsDry ? 0 : Math.Clamp((land.Water.Inside(x, y) + 350) / 250, 0, 1);
        all[(int)Trait.Ruin] = Map(WorldMaps.Ruin, 0.4, 0.8);
        // Without craters nobody can see where the fighting was.
        all[(int)Trait.Battle] = land.DentKey == 0 ? 0 : Map(WorldMaps.Impacts, 0.4, 0.8);
        all[(int)Trait.Dry] = Math.Clamp((0.5 - land.Growth.Wet(x, y)) / 0.25, 0, 1);
        return all;

        double Height(double px, double py) => land.Alone((long)Math.Round(px / Relief.Cell), (long)Math.Round(py / Relief.Cell));
    }

    // How well land with these traits suits a kind of place, from 0 to 1.
    public static double Score(double[] traits, ActorKind kind) => Wants.TryGetValue(kind, out var wants) ? wants.Sum(w => traits[(int)w.Trait] * w.Percent) / 100 : 0;

    // How good the spot is that land with these traits gives a cell, whatever will stand there. What is in the ground comes
    // first, because it is only in some places. Ruins and shores are common.
    internal static double Calling(double[] traits)
    {
        double rooted = Rooted.Where(k => traits[(int)Wants[k][0].Trait] >= Riches.Least).Select(k => Score(traits, k)).DefaultIfEmpty().Max();
        return rooted > 0 ? 1 + rooted : Free.Max(k => Score(traits, k));
    }

    // Why a place stands where it does, or null for kinds that take any land.
    public static string? Reason(uint seed, Relief land, ActorKind kind, double x, double y)
    {
        if (!Wants.TryGetValue(kind, out var wants)) return null;
        var traits = Traits(seed, land, x, y);
        Trait[] clear = [.. wants.Where(w => traits[(int)w.Trait] >= Clear).Select(w => w.Trait)];
        return clear.Length == 0 ? "No better land was free" : string.Join(' ', clear.Select((t, i) => i == 0 ? Name(t) : Where(t)));
    }

    // What the ground holds, for somebody who wants to build there.
    public static string Ground(uint seed, Relief land, double x, double y)
    {
        var traits = Traits(seed, land, x, y);
        Trait[] held = [.. new[] { Trait.Coal, Trait.Iron, Trait.Oil, Trait.Fertile }.Where(t => traits[(int)t] >= Clear)];
        if (held.Length == 0) return "Nothing special in the ground";
        string all = string.Join(" and ", held.Select((t, i) => i == 0 ? Name(t) : Name(t).ToLowerInvariant()));
        return traits[(int)Trait.Slope] >= Clear ? $"{all} {Where(Trait.Slope)}" : all;
    }

    // Why nobody can dig for something here, or null. Only mines and wells need something in the ground.
    internal static string? Lacks(uint seed, ActorKind kind, double x, double y) => kind switch
    {
        ActorKind.CoalMine when Riches.Coal(seed, x, y) < Riches.Least => "There is no coal in the ground here.",
        ActorKind.IronMine when Riches.Iron(seed, x, y) < Riches.Least => "There is no iron in the ground here.",
        ActorKind.OilWell when Riches.Oil(seed, x, y) < Riches.Least => "There is no oil in the ground here.",
        _ => null
    };

    private static string Name(Trait trait) => trait switch
    {
        Trait.Coal => "Coal seam", Trait.Iron => "Iron vein", Trait.Oil => "Oil field", Trait.Fertile => "Fertile land", Trait.Slope => "Foot of a hill",
        Trait.Level => "Level land", Trait.Shore => "Lake shore", Trait.Ruin => "Old ruins", Trait.Battle => "Old battlefield", _ => "Dry land"
    };
    private static string Where(Trait trait) => trait switch
    {
        Trait.Slope => "at the foot of a hill", Trait.Level => "on level land", Trait.Shore => "by a lake", Trait.Ruin => "among old ruins", Trait.Battle => "on an old battlefield", _ => "in dry land"
    };
}
