using System.Collections.Immutable;
using Transport.World;

namespace Transport.Presentation;

// What can stand on a plot. Walls and stairs come last. They lie between two rows and take no plot of their own.
public enum Building : byte
{
    House, Flats, Cottage, Row, Huts, Stall, Garden, Hall, Pipes, CoalHeap, OreHeap, Timber, Carts, Wheat, Greens, Orchard, Cars, Scrap, Sheets, Plates, Tents, Wall, Stairs
}

// Turn is in radians, and the front looks down the hill.
public readonly record struct Plot(double X, double Y, double Turn, Building Building, byte Tint)
{
    public bool Between => Building >= Building.Wall;
}
// The level ground below the middle of a place.
public readonly record struct Base(int X, int Y, double Height);
// A place as this project knows it. Kind is its name and Size how often it has grown.
public readonly record struct Place(string Kind, int Id, int X, int Y, int Size, PlaceGround Ground);

// The buildings around the middle of each place. They are only a look, like forests: track, yards, depots and signals may
// stand anywhere on them, and the buildings in the way are gone for as long as the track is there.
//
// A place is divided into plots and takes those that are easiest to reach from its middle, where one metre up or down counts
// as much as 20 m on the level. So it is long and narrow on a slope and bends with a hill. Some ground is easier to cross than
// other ground, which gives a place arms and bays. Chance makes each plot seem farther away than it is, and more so the farther it
// is, so buildings stand close together near the middle and get rare farther out. It is a formula of the seed and the land, and
// nothing is saved.
public static class Outskirts
{
    // Side of a plot, and how many metres on the level one metre of height counts for.
    private const double Side = 16, Climb = 20;
    // How much farther away chance makes a plot at most, as a share of the way to it. Plots closer than the last one divided by
    // one more than this are all taken, and from there on they get rarer.
    private const double Scatter = 1.2;
    // How hard easy and difficult ground is to cross, and the size of such patches in plots.
    private const double Easy = 0.5, Hard = 1.8;
    private const int Patch = 5;
    // The middle of a place ends before the first plot. Height of one step between two rows.
    private const double Middle = 52;
    public const double Step = 3;
    // Buildings whose middle is closer than this to the middle of track are gone, and none are built that close to an old road that can be seen.
    public const double Clearance = 13;
    // How far a building reaches from the middle of its plot, with its move away from a wall.
    private const double Corner = 15;
    // Half the least distance between a building and a wall, and slopes with less than this have no walls.
    private const double Free = 6.5, Gentle = 0.025;
    private const int MostGrown = 10;

    // Radius that a round place without gaps would have on level ground, how much each step of growth adds, and what is built with which weight.
    private sealed record Style(int Radius, int Growth, params (Building Building, int Weight)[] Mix);
    private static readonly Dictionary<string, Style> Styles = new()
    {
        ["City"] = new(80, 4, (Building.House, 42), (Building.Flats, 14), (Building.Cottage, 10), (Building.Huts, 12), (Building.Stall, 10), (Building.Garden, 12)),
        ["CoalMine"] = new(90, 0, (Building.Row, 36), (Building.CoalHeap, 16), (Building.Timber, 16), (Building.Huts, 16), (Building.Garden, 8), (Building.Carts, 8)),
        ["IronMine"] = new(90, 0, (Building.OreHeap, 26), (Building.Carts, 18), (Building.Hall, 14), (Building.Huts, 26), (Building.Cottage, 16)),
        ["Steelworks"] = new(100, 0, (Building.Hall, 26), (Building.Pipes, 12), (Building.Scrap, 20), (Building.Row, 30), (Building.Huts, 12)),
        ["Farm"] = new(120, 0, (Building.Wheat, 48), (Building.Greens, 30), (Building.Orchard, 10), (Building.Garden, 6), (Building.Cottage, 6)),
        ["OwnFarm"] = new(60, 0, (Building.Wheat, 35), (Building.Greens, 30), (Building.Orchard, 20), (Building.Huts, 15)),
        ["ScrapPile"] = new(70, 0, (Building.Cars, 40), (Building.Scrap, 30), (Building.Sheets, 15), (Building.Huts, 15)),
        ["Wreck"] = new(60, 0, (Building.Plates, 40), (Building.Tents, 35), (Building.Huts, 25)),
        ["Stockpile"] = new(60, 0, (Building.Hall, 25), (Building.Timber, 25), (Building.Huts, 25), (Building.Carts, 15), (Building.Garden, 10))
    };

    // About how far a place reaches on level ground. Single buildings stand farther out.
    public static int Radius(string kind, int size) => Styles.TryGetValue(kind, out var style) ? style.Radius + style.Growth * Math.Min(size, MostGrown) : 0;

    // Steps to a neighbour in sixteen directions, so that a place on a plain comes out round.
    private static readonly (int I, int J)[] Ways =
        [.. from i in Enumerable.Range(-2, 5) from j in Enumerable.Range(-2, 5) where (i, j) != (0, 0) && (Math.Max(Math.Abs(i), Math.Abs(j)) == 1 || Math.Abs(i * j) == 2) select (i, j)];

    // The plots in use. Buildings stand only on the ground of the place, so every yard among them serves it.
    public static IEnumerable<Plot> Of(uint seed, Relief land, Place place, ImmutableArray<RoadPiece> roads)
    {
        if (!Styles.TryGetValue(place.Kind, out var style)) yield break;
        double radius = Radius(place.Kind, place.Size);
        int wanted = (int)Math.Round(Math.PI * (radius * radius - Middle * Middle) / (Side * Side)), half = (int)(PlaceGround.Farthest / Side) + 1;
        double angle = Scars.Turn(place.Id);
        var (sin, cos) = Math.SinCos(angle);
        // Slag, soot and roads of the place itself stay open.
        var marks = Scars.Of(place.Kind).Concat(Scars.Roads(place.Kind)).ToArray();

        // The cheapest way to every plot. Nobody walks over rock or water.
        var queue = new PriorityQueue<(int I, int J), double>();
        var costs = new Dictionary<(int, int), double> { [(0, 0)] = 0 };
        var heights = new Dictionary<(int, int), double?>();
        var done = new HashSet<(int, int)>();
        queue.Enqueue((0, 0), 0);
        var ready = new List<(int I, int J, double Cost)>();
        while (queue.TryDequeue(out var at, out double cost))
        {
            if (!done.Add(at)) continue;
            ready.Add((at.I, at.J, cost * (1 + Scatter * Own(at.I, at.J).NextDouble())));
            foreach (var (i, j) in Ways)
            {
                var next = (I: at.I + i, J: at.J + j);
                if (Math.Abs(next.I) > half || Math.Abs(next.J) > half || done.Contains(next) || Height(next) is not { } there) continue;
                var (a, b) = (Local(at.I, at.J), Local(next.I, next.J));
                double sum = cost + double.Hypot(b.X - a.X, b.Y - a.Y) * Ground(b.X, b.Y) + Climb * Math.Abs(there - (Height(at) ?? there));
                if (costs.TryGetValue(next, out double known) && known <= sum) continue;
                costs[next] = sum;
                queue.Enqueue(next, sum);
            }
        }

        int taken = 0;
        foreach (var (i, j, _) in ready.OrderBy(r => r.Cost).ThenBy(r => r.I).ThenBy(r => r.J))
        {
            if (taken == wanted) yield break;
            var (px, py) = Local(i, j);
            if (double.Hypot(px, py) < Middle || marks.Any(line => Covers(line, px, py))) continue;
            var (x, y) = World(i, j);
            if (place.Ground.At(x, y) < Corner / PlaceGround.Usual || !Open(x, y) || OldRoads.Cover(roads, x, y, Clearance)) continue;
            taken++;
            var random = Own(i, j);
            random.NextDouble();
            var building = Pick(style, random);
            byte tint = (byte)random.Next(256);
            double height = land.At(x, y).Height, gx = (land.At(x + 8, y).Height - land.At(x - 8, y).Height) / 16, gy = (land.At(x, y + 8).Height - land.At(x, y - 8).Height) / 16, slope = double.Hypot(gx, gy);
            if (slope < Gentle)
            {
                yield return new(x + 5 * random.NextDouble() - 2.5, y + 5 * random.NextDouble() - 2.5, angle + random.Next(4) * Math.PI / 2 + 0.7 * random.NextDouble() - 0.35, building, tint);
                continue;
            }
            // Rows follow the hill. A building that would stand on the wall between two rows moves into the closer one.
            double turn = Math.Atan2(-gx, -gy), edge = Step * (Math.Round(height / Step - 0.5) + 0.5) - Terraces.Rise * Step / 2, up = (edge - height) / slope;
            if (Math.Abs(up) < Side / 2) yield return new(x + gx / slope * up, y + gy / slope * up, turn, i * 7 + j * 3 is var n && (n % 4 + 4) % 4 == 0 ? Building.Stairs : Building.Wall, tint);
            double gap = Math.Min(Free, Step / slope / 2), move = Math.Abs(up) >= gap ? 0 : up >= 0 ? up - gap : up + gap;
            yield return new(x + gx / slope * move, y + gy / slope * move, turn, building, tint);
        }

        Random Own(int i, int j) => new(unchecked((int)((seed ^ (uint)place.Id * 0x9e3779b1u) * 0x2c1b3c6du ^ (uint)i * 0x85ebca77u ^ (uint)j * 0xc2b2ae3du)));
        // Metres from the middle before the place is turned. Each row is shifted by its own amount, so that no streets run straight through.
        (double X, double Y) Local(int i, int j) => ((i + (j == 0 ? 0 : Own(1000, j).NextDouble() - 0.5)) * Side, j * Side);
        (double X, double Y) World(int i, int j)
        {
            var (px, py) = Local(i, j);
            return (place.X + px * cos + py * sin, place.Y + py * cos - px * sin);
        }
        // Changes smoothly from patch to patch.
        double Ground(double px, double py)
        {
            double u = px / (Patch * Side), v = py / (Patch * Side);
            int a = (int)Math.Floor(u), b = (int)Math.Floor(v);
            (u, v) = (u - a, v - b);
            (u, v) = (u * u * (3 - 2 * u), v * v * (3 - 2 * v));
            double At(int i, int j) => Own(2000 + i, j).NextDouble();
            return Easy + (Hard - Easy) * ((At(a, b) * (1 - u) + At(a + 1, b) * u) * (1 - v) + (At(a, b + 1) * (1 - u) + At(a + 1, b + 1) * u) * v);
        }
        double? Height((int I, int J) at)
        {
            if (heights.TryGetValue(at, out var known)) return known;
            var (x, y) = World(at.I, at.J);
            return heights[at] = land.At(x, y) is { Usable: true } here ? here.Height : null;
        }
        // Neither rock nor water below any part of a building.
        bool Open(double x, double y)
        {
            for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++) if (!land.At(x + a * 9, y + b * 9).Usable) return false;
            return true;
        }
    }

    private static Building Pick(Style style, Random random)
    {
        int left = random.Next(style.Mix.Sum(m => m.Weight));
        foreach (var (building, weight) in style.Mix) if ((left -= weight) < 0) return building;
        return style.Mix[0].Building;
    }

    private static bool Covers(Scars.Spot[] line, double x, double y)
    {
        for (int i = 0; i + 1 < line.Length; i++)
        {
            var (a, b) = (line[i], line[i + 1]);
            double dx = b.X - a.X, dy = b.Y - a.Y, t = Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / (dx * dx + dy * dy), 0, 1);
            if (double.Hypot(a.X + dx * t - x, a.Y + dy * t - y) < a.R + (b.R - a.R) * t + 6) return true;
        }
        return false;
    }
}

// Everything that places put on the land, and the old roads between them. It never changes, so workers can share it.
public sealed record Surroundings(ImmutableArray<Site> Sites, ImmutableArray<Plot> Plots, ImmutableArray<Base> Bases, ImmutableArray<PlaceGround> Grounds, ImmutableArray<RoadPiece> Roads)
{
    public static readonly Surroundings None = new([], [], [], [], []);

    // Of the trees and plants on the ground of a place only so many in a hundred are left. Own is a random number of each.
    private const int Left = 25;
    public bool Cleared(double x, double y, uint own) => own % 100 >= Left && Grounds.Any(g => g.Holds(x, y));

    // Whether an old road that can still be seen is this close.
    public bool OnRoad(double x, double y, double radius) => OldRoads.Cover(Roads, x, y, radius);

    // Footprint is the radius of the middle of a place, where nobody else can build. Buildings keep the plots that the natural land
    // gives them, and those that shaped land would reach are gone for as long as it is shaped. Finding plots takes long, so a
    // client whose player shapes the land passes the ones it knows of this world and its roads.
    public static Surroundings Of(uint seed, Relief land, IEnumerable<Place> places, int footprint, ImmutableArray<RoadPiece> roads, Dictionary<Place, Plot[]>? known = null)
    {
        var sites = ImmutableArray.CreateBuilder<Site>();
        var plots = ImmutableArray.CreateBuilder<Plot>();
        var bases = ImmutableArray.CreateBuilder<Base>();
        var grounds = ImmutableArray.CreateBuilder<PlaceGround>();
        foreach (var place in places)
        {
            sites.AddRange(Scars.Around(place.Kind, place.Id, place.X, place.Y, footprint));
            grounds.Add(place.Ground);
            bases.Add(new(place.X, place.Y, land.At(place.X, place.Y).Height));
            if (known == null || !known.TryGetValue(place, out var all))
            {
                // On a slope a building moves into its row, which can bring it closer to a road.
                all = [.. Outskirts.Of(seed, land.Natural, place, roads).Where(p => !OldRoads.Cover(roads, p.X, p.Y, Outskirts.Clearance))];
                known?.Add(place, all);
            }
            foreach (var plot in all)
            {
                if (land.MovedNear(plot.X, plot.Y, Terraces.Reach)) continue;
                plots.Add(plot);
                sites.Add(new((int)Math.Round(plot.X), (int)Math.Round(plot.Y), 10));
            }
        }
        return new(sites.ToImmutable(), plots.ToImmutable(), bases.ToImmutable(), grounds.ToImmutable(), roads);
    }

    // What matters inside a window.
    public Surroundings Near(Window w)
    {
        bool In(double x, double y, double r) => x + r >= w.Left && x - r <= w.Right && y + r >= w.Bottom && y - r <= w.Top;
        return new([.. Sites.Where(s => In(s.X, s.Y, s.Radius))], [.. Plots.Where(p => In(p.X, p.Y, Terraces.Reach + 2 * Relief.Cell))], [.. Bases.Where(b => In(b.X, b.Y, Terraces.Reach + 60))], [.. Grounds.Where(g => In(g.X, g.Y, PlaceGround.Farthest))],
            [.. Roads.Where(r => In((r.X1 + r.X2) / 2, (r.Y1 + r.Y2) / 2, OldRoads.Reach + Road.Section))]);
    }

    public bool Same(Surroundings other) => ReferenceEquals(this, other) || Sites.SequenceEqual(other.Sites) && Plots.SequenceEqual(other.Plots) && Bases.SequenceEqual(other.Bases) && Grounds.SequenceEqual(other.Grounds) && Roads.SequenceEqual(other.Roads);

    // The buildings that no track has taken the place of.
    public IEnumerable<Plot> Standing(ImmutableArray<BuiltTrack> built) => Plots.Where(p => !built.Any(t => t.Path.Within(p.X, p.Y, Outskirts.Clearance)));
}

// The land below places as it looks: level below the middle and in steps below the buildings around it. The rules of the game
// never read it. They use the natural land.
public sealed class Terraces(Surroundings places)
{
    // Steps are whole this close to a plot and run out until Reach.
    private const double Whole = 13;
    public const double Reach = 20;
    // The share of a step in which the land rises to the next one.
    public const double Rise = 0.04;
    // Radius of the level ground below the middle and how steep its edge is.
    private const double Level = 43, Edge = 2;

    public bool Near(double x, double y, double radius)
    {
        foreach (var b in places.Bases) if (Close(b.X - x, b.Y - y, Level + 4 + radius)) return true;
        foreach (var p in places.Plots) if (Close(p.X - x, p.Y - y, Reach + radius)) return true;
        return false;
    }
    private static bool Close(double dx, double dy, double r) => dx * dx + dy * dy < r * r;

    // Wall tells whether the land is steep here because of a step.
    public (double Height, bool Wall, bool Changed) At(double x, double y, LandPoint land)
    {
        double height = land.Height, best = Reach * Reach;
        bool wall = false;
        foreach (var p in places.Plots) best = Math.Min(best, (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y));
        double much = Math.Clamp((Reach - Math.Sqrt(best)) / (Reach - Whole), 0, 1) * Math.Clamp((1 - land.Bare) / 0.15, 0, 1);
        if (much > 0)
        {
            double q = land.Height / Outskirts.Step + 0.5, k = Math.Floor(q), rise = (q - k - (1 - Rise)) / Rise;
            wall = rise > 0 && much > 0.5;
            height += (Outskirts.Step * (k + Math.Max(0, rise)) - height) * much;
        }
        foreach (var b in places.Bases)
        {
            double far = double.Hypot(b.X - x, b.Y - y), room = Math.Max(0, far - Level) * Edge;
            if (Math.Abs(height - b.Height) <= room) continue;
            height = Math.Clamp(height, b.Height - room, b.Height + room);
            wall = far > Level;
        }
        return (height, wall, height != land.Height);
    }
}
