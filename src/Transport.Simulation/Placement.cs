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
    // How much the ground below the middle of a place may differ in height, how deep it may lie, and how far around it the land is asked, in metres.
    private const int Uneven = 4, Deepest = -6, Around = 120;
    // Higher land is a mountain, also where it is green. No place stands there and none lies between the first ones.
    private const int Highest = 40;
    private static bool Low(LandPoint at) => at is { Usable: true, Height: >= Deepest and <= Highest };
    // The first five form the first trade in their order. Each stands within reach of a short line from the one before it.
    private static readonly (ActorKind Kind, int Within)[] Kinds =
    [
        (ActorKind.OwnFarm, 0), (ActorKind.CoalMine, 1200), (ActorKind.Steelworks, 1300), (ActorKind.Farm, 1600), (ActorKind.City, 1800),
        (ActorKind.IronMine, 0), (ActorKind.Steelworks, 0), (ActorKind.CoalMine, 0), (ActorKind.IronMine, 0), (ActorKind.Farm, 0), (ActorKind.ScrapPile, 0), (ActorKind.ScrapPile, 0), (ActorKind.Wreck, 0)
    ];

    // The stockpile stands this far from the player's farm, so that the grounds of the two never meet.
    private static readonly int[] FromFarm = [540, 600];

    // All layouts with flat dry ground everywhere and a first chain in reach. The first one with room for the stockpile and
    // the first line counts.
    // The square moves away from the origin if mountains, lakes or craters cover the land there.
    public static IEnumerable<List<ActorState>> Layouts(RailScenario rules, uint seed, Relief land)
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
                    (rules.Width is not { } w || Math.Abs(x) + PlaceGround.Usual <= w / 2) && (rules.Height is not { } h || Math.Abs(y) + PlaceGround.Usual <= h / 2);
                if (inside && places.All(p => double.Hypot(p.X - x, p.Y - y) >= Spacing) && Flat(land, x, y) && (within == 0 || Open(land, places[^1], (x, y), within))) places.Add((x, y));
            }
            if (places.Count < Kinds.Length) continue;
            yield return [.. places.Select((p, i) => New(i + 1, Kinds[i].Kind, p.X, p.Y))];
        }
        throw new ArgumentException("There is no room for the actors on this map. Choose another seed or a larger map.");
    }

    // Where the stockpile can stand. The player's farm comes first in a layout, and directions close to the next place come first.
    public static IEnumerable<ActorState> Stockpiles(RailScenario rules, Relief land, List<ActorState> places)
    {
        var farm = places[0];
        double towards = Math.Atan2(places[1].Y - farm.Y, places[1].X - farm.X);
        for (int turn = 0; turn < 36; turn++)
            foreach (int far in FromFarm)
            {
                double angle = towards + (turn % 2 == 0 ? turn : -turn - 1) / 2 * Math.PI / 18;
                int x = farm.X + (int)Math.Round(far * Math.Cos(angle)), y = farm.Y + (int)Math.Round(far * Math.Sin(angle));
                bool inside = (rules.Width is not { } w || Math.Abs(x) + PlaceGround.Usual <= w / 2) && (rules.Height is not { } h || Math.Abs(y) + PlaceGround.Usual <= h / 2);
                if (inside && places.Skip(1).All(p => double.Hypot(p.X - x, p.Y - y) >= Spacing) && Flat(land, x, y)) yield return New(places.Count + 1, ActorKind.Stockpile, x, y);
            }
    }

    private static ActorState New(int id, ActorKind kind, int x, int y)
    {
        var recipe = Industry.RecipeOf(kind);
        return new(id, kind, x, y, [.. Industry.Resources.Select(r => recipe.Gives == r ? recipe.Start * Industry.Tonne : 0)], 0, 0, 0, [.. Industry.Resources.Select(_ => 0L)]);
    }

    // Whether a place can stand here, on the plain or on a hill. Its own ground is nearly level, and yards and track can be built around it.
    private static bool Flat(Relief land, int x, int y)
    {
        if (land.IsEmpty) return true;
        // Most places fail here. Single corners of the land are quick to ask, and the exact answer follows below.
        double low = double.MaxValue, high = double.MinValue;
        for (int i = -1; i < 8; i++)
        {
            double angle = i * Math.PI / 4, far = i < 0 ? 0 : Industry.Footprint;
            double height = land.Alone((long)Math.Round((x + Math.Cos(angle) * far) / Relief.Cell), (long)Math.Round((y + Math.Sin(angle) * far) / Relief.Cell));
            // These corners lie a little beside the places asked below.
            if (!Fits(height, 1)) return false;
        }
        for (int i = 0; i < 8; i++)
            if (!Low(land.At(x + Math.Cos(i * Math.PI / 4) * Around, y + Math.Sin(i * Math.PI / 4) * Around))) return false;
        (low, high) = (double.MaxValue, double.MinValue);
        // Lakes and craters can be smaller than the gaps between the places above.
        for (int dy = -Industry.Footprint; dy <= Industry.Footprint; dy += 15)
            for (int dx = -Industry.Footprint; dx <= Industry.Footprint; dx += 15)
                if (land.At(x + dx, y + dy) is var at && (!Low(at) || !Fits(at.Height, 0))) return false;
        return true;

        bool Fits(double height, double more)
        {
            (low, high) = (Math.Min(low, height), Math.Max(high, height));
            return low >= Deepest - more && high - low <= Uneven + more;
        }
    }

    // Close enough, and no mountain, deep crater or lake lies between them. Hills may.
    private static bool Open(Relief land, (int X, int Y) p, (int X, int Y) q, int limit)
    {
        double length = double.Hypot(p.X - q.X, p.Y - q.Y);
        if (length > limit) return false;
        for (double at = 0; !land.IsEmpty && at < length; at += 25)
            if (!Low(land.At(p.X + (q.X - p.X) * at / length, p.Y + (q.Y - p.Y) * at / length))) return false;
        return true;
    }
}
