namespace Transport.World;

// What the land holds, from 0 for nothing to 1 for the richest places. It is a formula of the seed and the place, and nothing is
// saved. The rules read it to put places where they belong. Clients do not paint it on the ground yet.
public static class Riches
{
    // A mine or a well needs this much below it.
    public const double Least = 0.3;

    public static double Coal(uint seed, double x, double y) => Seam(WorldMaps.Coal.At(seed, x, y));
    public static double Iron(uint seed, double x, double y) => Seam(WorldMaps.Iron.At(seed, x, y));
    public static double Oil(uint seed, double x, double y) => Seam(WorldMaps.Oil.At(seed, x, y));
    // About a fifth of the land has some, and a tenth is as rich as can be.
    private static double Seam(double share) => Math.Clamp((share - 0.78) / 0.12, 0, 1);

    // Fertile land is moist and low, and nothing much grows on coal and iron. Height is that of the land there, in metres.
    public static double Fertile(uint seed, Relief land, double height, double x, double y)
    {
        double much = Math.Clamp((WorldMaps.Fertile.At(seed, x, y) - 0.66) / 0.14, 0, 1) * Math.Clamp((40 - height) / 20, 0, 1) * Math.Clamp((height + 6) / 3, 0, 1);
        if (much > 0) much *= Math.Clamp((land.Growth.Wet(x, y) - 0.3) / 0.2, 0, 1);
        return much == 0 ? 0 : much * (1 - Math.Max(Coal(seed, x, y), Iron(seed, x, y)));
    }
}
