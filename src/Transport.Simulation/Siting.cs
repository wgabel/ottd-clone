using Transport.World;

namespace Transport.Simulation;

// What can be good about a piece of land for a place, each from 0 to 1.
public enum Trait : byte { Coal, Iron, Oil, Fertile, Slope, Level, Ruin, Wood, Damp }

// Says how well land suits each kind of place, and why. All kinds follow the same formula and differ only in a table. It reads
// the seed and the natural land, so it gives the same answer at any time and nothing is saved.
public static class Siting
{
    // What each kind looks for, with weights in percent. The most important one comes first. Other kinds take any land.
    private static readonly Dictionary<ActorKind, (Trait Trait, int Percent)[]> Wants = new()
    {
        [ActorKind.CoalMine] = [(Trait.Coal, 80), (Trait.Slope, 20)],
        [ActorKind.IronMine] = [(Trait.Iron, 65), (Trait.Slope, 35)],
        [ActorKind.Quarry] = [(Trait.Slope, 60), (Trait.Damp, 40)],
        [ActorKind.Sawmill] = [(Trait.Wood, 100)],
        [ActorKind.Farm] = [(Trait.Fertile, 80), (Trait.Level, 20)],
        [ActorKind.Steelworks] = [(Trait.Ruin, 60), (Trait.Level, 40)],
        [ActorKind.BrickKiln] = [(Trait.Ruin, 60), (Trait.Level, 40)]
    };

    // Kinds that live from what is in the ground, and all others that care about their land.
    private static readonly ActorKind[] Rooted = [ActorKind.CoalMine, ActorKind.IronMine, ActorKind.Farm];
    private static readonly ActorKind[] Free = [ActorKind.Steelworks, ActorKind.Sawmill, ActorKind.Quarry];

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
        all[(int)Trait.Ruin] = Map(WorldMaps.Ruin, 0.4, 0.8);
        all[(int)Trait.Wood] = land.Growth.At(x, y);
        all[(int)Trait.Damp] = Math.Clamp((land.Growth.Wet(x, y) - 0.4) / 0.3, 0, 1);
        return all;

        double Height(double px, double py) => land.IsFlat ? 0 : land.Above(px, py);
    }

    // How well land with these traits suits a kind of place, from 0 to 1.
    public static double Score(double[] traits, ActorKind kind) => Wants.TryGetValue(kind, out var wants) ? wants.Sum(w => traits[(int)w.Trait] * w.Percent) / 100 : 0;

    // How good the spot is that land with these traits gives a cell, whatever will stand there. What is in the ground comes
    // first, because it is only in some places. The rest is common.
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

    // What the ground holds.
    public static string Ground(uint seed, Relief land, double x, double y)
    {
        var traits = Traits(seed, land, x, y);
        Trait[] held = [.. new[] { Trait.Coal, Trait.Iron, Trait.Oil, Trait.Fertile }.Where(t => traits[(int)t] >= Clear)];
        if (held.Length == 0) return "Nothing special in the ground";
        string all = string.Join(" and ", held.Select((t, i) => i == 0 ? Name(t) : Name(t).ToLowerInvariant()));
        return traits[(int)Trait.Slope] >= Clear ? $"{all} {Where(Trait.Slope)}" : all;
    }

    private static string Name(Trait trait) => trait switch
    {
        Trait.Coal => "Coal seam", Trait.Iron => "Iron vein", Trait.Oil => "Oil field", Trait.Fertile => "Fertile land", Trait.Slope => "Foot of a hill",
        Trait.Level => "Level land", Trait.Ruin => "Old ruins", Trait.Wood => "Thick forest", _ => "Damp clay"
    };
    private static string Where(Trait trait) => trait switch
    {
        Trait.Slope => "at the foot of a hill", Trait.Level => "on level land", Trait.Ruin => "among old ruins", Trait.Wood => "in a thick forest", _ => "in damp clay"
    };
}
