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
    // Side of the square that holds all actors, and the least distance between two of them.
    private const int Region = 6000, Spacing = 800;
    // The first five form the first trade in their order. Each stands within reach of a short line from the one before it.
    private static readonly (ActorKind Kind, int Within)[] Kinds =
    [
        (ActorKind.OwnFarm, 0), (ActorKind.CoalMine, 1200), (ActorKind.Steelworks, 1300), (ActorKind.Farm, 1600), (ActorKind.City, 1800),
        (ActorKind.IronMine, 0), (ActorKind.Steelworks, 0), (ActorKind.CoalMine, 0), (ActorKind.IronMine, 0), (ActorKind.Farm, 0), (ActorKind.ScrapPile, 0), (ActorKind.ScrapPile, 0), (ActorKind.Wreck, 0)
    ];

    // Tries one layout after another until one has flat dry ground everywhere and a first chain in reach.
    // The square moves away from the origin if mountains, lakes or craters cover the land there.
    public static List<ActorState> Find(RailScenario rules, uint seed, Relief land)
    {
        for (int attempt = 0; attempt < 4000; attempt++)
        {
            var random = new Dice(seed, 0xAC70, attempt);
            int away = attempt / 40 * 250, half = Region / 2;
            int cx = away == 0 ? 0 : random.Below(2 * away) - away, cy = away == 0 ? 0 : random.Below(2 * away) - away;
            var places = new List<(int X, int Y)>();
            for (int tries = 0; tries < 3000 && places.Count < Kinds.Length; tries++)
            {
                int within = Kinds[places.Count].Within, side = within > 0 ? 2 * within : Region;
                var (mx, my) = within > 0 ? places[^1] : (cx, cy);
                var (x, y) = (mx + random.Below(side / 10) * 10 - side / 2, my + random.Below(side / 10) * 10 - side / 2);
                bool inside = Math.Abs(x - cx) <= half && Math.Abs(y - cy) <= half &&
                    (rules.Width is not { } w || Math.Abs(x) + Industry.Reach <= w / 2) && (rules.Height is not { } h || Math.Abs(y) + Industry.Reach <= h / 2);
                if (inside && places.All(p => double.Hypot(p.X - x, p.Y - y) >= Spacing) && Flat(land, x, y) && (within == 0 || Open(land, places[^1], (x, y), within))) places.Add((x, y));
            }
            if (places.Count < Kinds.Length) continue;
            return [.. places.Select((p, i) => New(i + 1, Kinds[i].Kind, p.X, p.Y))];
        }
        throw new ArgumentException("There is no room for the actors on this map. Choose another seed or a larger map.");
    }

    private static ActorState New(int id, ActorKind kind, int x, int y)
    {
        var recipe = Industry.RecipeOf(kind);
        return new(id, kind, x, y, [.. Industry.Resources.Select(r => recipe.Gives == r ? recipe.Start * Industry.Tonne : 0)], 0, 0, 0, [.. Industry.Resources.Select(_ => 0L)]);
    }

    // Whether a place can stand here. Its own ground is nearly level, and stations and track can be built around it.
    private static bool Flat(Relief land, int x, int y)
    {
        if (land.IsEmpty) return true;
        // Most places fail here. Single corners of the land are quick to ask, and the exact answer follows below.
        for (int i = -1; i < 8; i++)
        {
            double angle = i * Math.PI / 4, far = i < 0 ? 0 : Industry.Footprint;
            if (Math.Abs(land.Alone((long)Math.Round((x + Math.Cos(angle) * far) / Relief.Cell), (long)Math.Round((y + Math.Sin(angle) * far) / Relief.Cell))) > 3) return false;
        }
        for (int i = 0; i < 8; i++)
            if (land.At(x + Math.Cos(i * Math.PI / 4) * Industry.Reach, y + Math.Sin(i * Math.PI / 4) * Industry.Reach) is { Usable: false } or { Height: < -6 }) return false;
        // Lakes and craters can be smaller than the gaps between the places above.
        for (int dy = -Industry.Footprint; dy <= Industry.Footprint; dy += 15)
            for (int dx = -Industry.Footprint; dx <= Industry.Footprint; dx += 15)
                if (!Level(land.At(x + dx, y + dy))) return false;
        return true;

        static bool Level(LandPoint at) => at is { Usable: true, Height: <= 2 and >= -2 };
    }

    // Close enough, and no mountain, deep crater or lake lies between them. Hills may.
    private static bool Open(Relief land, (int X, int Y) p, (int X, int Y) q, int limit)
    {
        double length = double.Hypot(p.X - q.X, p.Y - q.Y);
        if (length > limit) return false;
        for (double at = 0; !land.IsEmpty && at < length; at += 25)
            if (land.At(p.X + (q.X - p.X) * at / length, p.Y + (q.Y - p.Y) * at / length) is { Usable: false } or { Height: < -6 }) return false;
        return true;
    }
}
