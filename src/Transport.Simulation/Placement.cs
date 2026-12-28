using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Reproducible random numbers. Every purpose has its own stream, so that one never shifts another.
internal struct Dice(uint seed, int purpose, int number)
{
    private ulong state = ((ulong)seed << 32) ^ ((ulong)(uint)purpose * 0x9E3779B1) ^ ((ulong)(uint)number * 0xD6E8FEB86659FD93);

    public int Below(int limit)
    {
        state += 0x9E3779B97F4A7C15;
        ulong z = state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
        return (int)((z ^ (z >> 31)) % (ulong)limit);
    }
}

// Decides where actors stand when a world is created.
internal static class Placement
{
    // Side of the square that holds all actors, in metres.
    public const int Region = 8000;
    // How much the land below the middle of a place may differ in height, and how much less it may below a station. Then how deep it may
    // lie, and how far around it the land is asked, in metres. The ground below places is made level when the world is created.
    private const int Uneven = 9, StationUneven = 4, Deepest = -6, Around = 120;
    // Higher land is a mountain, also where it is green. Only ground works bring places there, and none lies between the first ones.
    private const int Highest = 40;
    private static bool Low(LandPoint at) => at is { Usable: true, Height: >= Deepest and <= Highest };
    // The first trade in its order. Each place stands within reach of a short line from the one before it.
    public static readonly (ActorKind Kind, int Within)[] First =
        [(ActorKind.Homestead, 0), (ActorKind.CoalMine, 1200), (ActorKind.Steelworks, 1300), (ActorKind.Farm, 1600), (ActorKind.City, 1800)];
    public static readonly ActorKind[] Others = [ActorKind.IronMine, ActorKind.Steelworks, ActorKind.CoalMine, ActorKind.IronMine, ActorKind.Farm, ActorKind.ScrapPile, ActorKind.ScrapPile, ActorKind.Wreck];
    // Only worlds with Rifts have a use for these.
    public static readonly ActorKind[] Strange = [ActorKind.OilWell, ActorKind.EngineWorks];

    public static ActorState New(int id, ActorKind kind, int x, int y)
    {
        var recipe = Industry.RecipeOf(kind);
        return new(id, kind, x, y, [.. Industry.Resources.Select(r => recipe.Gives == r ? recipe.Start * Industry.Tonne : 0)], 0, 0, 0, [.. Industry.Resources.Select(_ => 0L)]);
    }

    // Whether the ground below a place is as good as level.
    public static bool Level(Relief land, int x, int y)
    {
        var (low, high) = (double.MaxValue, double.MinValue);
        for (int dy = -30; dy <= 30; dy += 15)
            for (int dx = -30; dx <= 30; dx += 15)
                if (land.At(x + dx, y + dy) is var at) (low, high) = (Math.Min(low, at.Usable ? at.Height : -1000), Math.Max(high, at.Height));
        return high - low <= 1.5;
    }

    // Whether a place can stand here, on the plain or on a hill. Its own ground climbs gently, and yards and track can be built around it.
    public static bool Fits(Relief land, int x, int y) => Fits(land, x, y, Uneven);
    // The same for nearly level ground.
    public static bool Flat(Relief land, int x, int y) => Fits(land, x, y, StationUneven);
    private static bool Fits(Relief land, int x, int y, int uneven)
    {
        if (land.IsEmpty) return true;
        // Most places fail here. Single corners of the land are quick to ask, and the exact answer follows below.
        double low = double.MaxValue, high = double.MinValue;
        for (int i = -1; i < 8; i++)
        {
            double angle = i * Math.PI / 4, far = i < 0 ? 0 : Industry.Footprint;
            double height = land.Alone((long)Math.Round((x + Math.Cos(angle) * far) / Relief.Cell), (long)Math.Round((y + Math.Sin(angle) * far) / Relief.Cell));
            // These corners lie a little beside the places asked below.
            if (!Near(height, 1)) return false;
        }
        for (int i = 0; i < 8; i++)
            if (!Low(land.At(x + Math.Cos(i * Math.PI / 4) * Around, y + Math.Sin(i * Math.PI / 4) * Around))) return false;
        (low, high) = (double.MaxValue, double.MinValue);
        // Lakes and craters can be smaller than the gaps between the places above.
        for (int dy = -Industry.Footprint; dy <= Industry.Footprint; dy += 15)
            for (int dx = -Industry.Footprint; dx <= Industry.Footprint; dx += 15)
                if (land.At(x + dx, y + dy) is var at && (!Low(at) || !Near(at.Height, 0))) return false;
        return true;

        bool Near(double height, double more)
        {
            (low, high) = (Math.Min(low, height), Math.Max(high, height));
            return low >= Deepest - more && high - low <= uneven + more;
        }
    }

    // Close enough, and no mountain, deep crater or lake lies between them. Hills may.
    public static bool Open(Relief land, (int X, int Y) p, (int X, int Y) q, int limit)
    {
        double length = double.Hypot(p.X - q.X, p.Y - q.Y);
        if (length > limit) return false;
        for (double at = 0; !land.IsEmpty && at < length; at += 25)
            if (!Low(land.At(p.X + (q.X - p.X) * at / length, p.Y + (q.Y - p.Y) * at / length))) return false;
        return true;
    }
}
