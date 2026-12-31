using System.Collections.Immutable;

namespace Transport.World;

// What a district mostly looks like. The centre comes first and exists once.
public enum DistrictKind { Centre, OldTown, BrickQuarter, GardenSuburb, Industry, Flats }

// Cell is its number among the cells of the fields. District counts from 0. Nobody ever lives in a park.
public readonly record struct CityField(int Cell, int X, int Y, int District, bool Park);

// The land around a city is divided into small cells, which are its fields. The city takes them in a fixed order that follows from
// its main roads, the seed and the natural land, so nothing about them is saved and anybody can see beforehand where the city will grow.
//
// It starts in the field around its middle and always takes land beside its own, first along its main roads. A district is a group of fields next to each
// other. Every one after the centre leaves a park beside it. Rock, water and the ground of other places stay free, and the city bends around them.
// Track changes nothing. A city that finds no more land keeps the fields it has.
public sealed class CityFields
{
    // Metres between the middles of two fields next to each other, and between two rows of them.
    public const int Wide = 155;
    private const int Row = 134;
    // How far chance moves a middle at most, and the rows and columns on each side of the middle of the city.
    private const int Moved = 34, Rows = 16, Columns = 14;
    // Two fields are neighbours if they share a side of this many metres.
    private const double Side = 12;
    public const int InDistrict = 5;
    // Land that is hard to cross seems farther away by this share, which gives a city arms and bays.
    private const double Rough = 0.9;
    // Land at a main road seems closer by up to this share. Half of that is left at so many metres from the road.
    private const double Drawn = 0.45, Beside = 90;

    // The kinds after the centre, over and over again. Industry is the first district that begins at 5,000 people.
    private static readonly DistrictKind[] Mix = [DistrictKind.OldTown, DistrictKind.BrickQuarter, DistrictKind.GardenSuburb, DistrictKind.OldTown, DistrictKind.Industry,
        DistrictKind.Flats, DistrictKind.BrickQuarter, DistrictKind.GardenSuburb, DistrictKind.Flats];
    public static DistrictKind KindOf(int district) => district == 0 ? DistrictKind.Centre : Mix[(district - 1) % Mix.Length];

    private readonly Relief land;
    private readonly ImmutableArray<PlaceGround> others;
    private readonly bool?[] free;

    public CityRoads Roads { get; }
    // All cells around the city, also those that it never takes.
    public Cells Cells { get; }
    // Fields for houses in the order in which the city takes them.
    public ImmutableArray<CityField> Homes { get; }
    // In the order of their districts.
    public ImmutableArray<CityField> Parks { get; }

    // Others are the grounds of all other places.
    public CityFields(uint seed, Relief natural, CityRoads roads, int x, int y, ImmutableArray<PlaceGround> others, int most)
    {
        (land, this.others, Roads) = (natural, others, roads);
        const int across = 2 * Columns + 1, middle = Rows * across + Columns;
        var all = ImmutableArray.CreateBuilder<Cell>();
        for (int j = -Rows; j <= Rows; j++)
            for (int i = -Columns; i <= Columns; i++)
            {
                uint own = Noise.Mix(Noise.Mix(seed ^ 0xF1E1D5u) ^ (uint)(all.Count * 2 + 1));
                bool first = (i, j) == (0, 0);
                int cx = x + i * Wide + (j & 1) * (Wide / 2) + (first ? 0 : (int)(own % (2 * Moved + 1)) - Moved), cy = y + j * Row + (first ? 0 : (int)((own >> 12) % (2 * Moved + 1)) - Moved);
                all.Add(new(cx, cy, CellUse.Empty, cx, cy));
            }
        Cells = new(all.ToImmutable());
        free = new bool?[all.Count];
        free[middle] = true;

        var neighbours = new int[]?[all.Count];
        var scores = new double[all.Count];
        for (int i = 0; i < all.Count; i++)
        {
            double far = roads.Away(all[i].X, all[i].Y) / Beside, near = 1 / (1 + far * far * far * far);
            scores[i] = Away(i, middle) * (1 - Drawn * near) * (1 + Rough * WorldMaps.Footing.At(seed, all[i].X, all[i].Y));
        }
        var homes = ImmutableArray.CreateBuilder<CityField>();
        var parks = ImmutableArray.CreateBuilder<CityField>();
        // Free fields beside the city. Sorted, so that the lowest number counts among equals.
        var taken = new HashSet<int>();
        var edge = new SortedSet<int> { middle };
        for (int district = 0; homes.Count < most && edge.Count > 0; district++)
        {
            int start = edge.MinBy(c => scores[c]);
            var beside = new SortedSet<int> { start };
            for (int n = 0; n < InDistrict && homes.Count < most && edge.Count > 0; n++)
            {
                // Closed in by rock or its neighbours, a district goes on at the closest other place.
                int next = (beside.Count > 0 ? beside : edge).MinBy(c => Away(c, start) / 2 + scores[c]);
                Take(next);
                homes.Add(Field(next, district, false));
                foreach (int c in Neighbours(next)) if (edge.Contains(c)) beside.Add(c);
                beside.Remove(next);
            }
            // The park lies in the deepest bay, so that the city grows around it.
            if (district == 0 || beside.Count == 0) continue;
            int park = beside.OrderByDescending(c => Neighbours(c).Count(taken.Contains)).ThenBy(c => scores[c]).ThenBy(c => c).First();
            Take(park);
            parks.Add(Field(park, district, true));
        }
        (Homes, Parks) = (homes.ToImmutable(), parks.ToImmutable());

        CityField Field(int cell, int district, bool park) => new(cell, Cells.All[cell].X, Cells.All[cell].Y, district, park);

        void Take(int cell)
        {
            edge.Remove(cell);
            taken.Add(cell);
            foreach (int c in Neighbours(cell)) if (!taken.Contains(c)) edge.Add(c);
        }

        // Fields at the rim have sides without an end, and no city needs them.
        int[] Neighbours(int cell) => neighbours[cell] ??= [.. NeighboursOf(cell).Where(c => c % across is > 0 and < across - 1 && c / across is > 0 and < 2 * Rows && Free(c))];
        double Away(int a, int b) => double.Hypot(all[a].X - all[b].X, all[a].Y - all[b].Y);
    }

    // All cells that share a side with this one, also those that cannot be taken.
    public IEnumerable<int> NeighboursOf(int cell)
    {
        var own = Cells.Outline(cell);
        var at = Cells.All[cell];
        for (int other = 0; other < Cells.All.Length; other++)
        {
            var there = Cells.All[other];
            if (other == cell || Math.Abs(there.X - at.X) > 3 * Wide || Math.Abs(there.Y - at.Y) > 3 * Wide) continue;
            // Corners on the line half way between both middles.
            var shared = own.Where(c => Math.Abs(double.Hypot(c.X - at.X, c.Y - at.Y) - double.Hypot(c.X - there.X, c.Y - there.Y)) < 0.01).ToArray();
            if (shared.Any(a => shared.Any(b => double.Hypot(a.X - b.X, a.Y - b.Y) >= Side))) yield return other;
        }
    }

    // Asked at the middle and close to all corners and sides.
    private bool Free(int cell)
    {
        if (free[cell] is { } known) return known;
        var (x, y) = (Cells.All[cell].X, Cells.All[cell].Y);
        var outline = Cells.Outline(cell);
        bool open = Open(x, y);
        for (int i = 0; i < outline.Length && open; i++)
        {
            var (a, b) = (outline[i], outline[(i + 1) % outline.Length]);
            open = Open(x + (a.X - x) * 0.8, y + (a.Y - y) * 0.8) && Open(x + ((a.X + b.X) / 2 - x) * 0.8, y + ((a.Y + b.Y) / 2 - y) * 0.8) && Open(x + (a.X - x) * 0.4, y + (a.Y - y) * 0.4);
        }
        free[cell] = open;
        return open;
    }
    // Whether the city can build at a place.
    public bool Open(double x, double y) => land.At(x, y).Usable && !others.Any(g => g.Holds(x, y));
}
