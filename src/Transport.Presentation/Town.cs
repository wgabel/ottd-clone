using System.Collections.Immutable;
using Transport.World;

namespace Transport.Presentation;

// What stands in the fields of a city. A yard holds goods of a factory, drawn with the models of Outskirts.cs. Trees and ponds come last, because they are no buildings.
public enum TownKind : byte { House, Tenement, Villa, Slab, Hall, Stack, Tank, Church, Dome, Tower, Yard, Tree, Pond }

// Turn is in radians as for a plot, and the front looks along it. Width runs along the street and depth away from it, all in metres. The size of a tree is its height.
public readonly record struct TownBuilding(TownKind Kind, double X, double Y, double Turn, float Width, float Depth, float Height, byte Tint)
{
    public bool Building => Kind < TownKind.Tree;
    private static readonly Building[] goods = [Presentation.Building.CoalHeap, Presentation.Building.Timber, Presentation.Building.Carts, Presentation.Building.Scrap, Presentation.Building.Pipes];
    // What lies in a yard. Its models are 16 m wide.
    public Building Goods => goods[Tint % goods.Length];
    public const double GoodsWidth = 16;

    // Buildings make room for track and for land that the player moved, and return when it is gone.
    public bool Stands(ImmutableArray<BuiltTrack> built, Relief land)
    {
        if (land.MovedNear(X, Y, 8)) return false;
        double free = Kind == TownKind.Tree ? 5 : Depth / 2 + 4.5, beyond = Building ? Math.Max(0, (Width - Depth) / 2) : 0;
        var (x, y, dx, dy) = (X, Y, Math.Cos(Turn) * beyond, -Math.Sin(Turn) * beyond);
        return !built.Any(t => t.Path.Within(x, y, free) || beyond > 0 && (t.Path.Within(x + dx, y + dy, free) || t.Path.Within(x - dx, y - dy, free)));
    }
}

// One field as it looks now. It never changes. Growth makes another one.
public sealed class TownField(double x, double y, bool works, ImmutableArray<TownBuilding> buildings, ImmutableArray<RoadPiece> streets)
{
    // Everything in a field is closer to its middle than this.
    public const double Reach = 190;
    private const int Side = 49;
    private const double Pitch = 8;
    public double X => x;
    public double Y => y;
    // The ground of factories is dirtier.
    public bool Works => works;
    public ImmutableArray<TownBuilding> Buildings => buildings;
    public ImmutableArray<RoadPiece> Streets => streets;
    // Its tallest building in metres.
    public float Highest { get; } = buildings.Select(b => b.Height).DefaultIfEmpty().Max();
    private readonly float[] worn = Wear(x, y, buildings);

    // How much of the ground people have trodden down, from 0 to 1.
    public double Worn(double px, double py)
    {
        double u = (px - x) / Pitch + Side / 2, v = (py - y) / Pitch + Side / 2;
        if (u < 0 || v < 0 || u >= Side - 1 || v >= Side - 1) return 0;
        int i = (int)u, j = (int)v;
        (u, v) = (u - i, v - j);
        return (worn[j * Side + i] * (1 - u) + worn[j * Side + i + 1] * u) * (1 - v) + (worn[(j + 1) * Side + i] * (1 - u) + worn[(j + 1) * Side + i + 1] * u) * v;
    }

    private static float[] Wear(double x, double y, ImmutableArray<TownBuilding> buildings)
    {
        var all = new float[Side * Side];
        foreach (var b in buildings)
        {
            if (!b.Building) continue;
            // Houses in gardens and flats have grass around them.
            double much = b.Kind switch { TownKind.Villa => 0.4, TownKind.Slab => 0.6, _ => 1 }, far = 11, reach = double.Hypot(b.Width, b.Depth) / 2 + far;
            var (sin, cos) = Math.SinCos(b.Turn);
            int Point(double metres) => Math.Clamp((int)Math.Round(metres / Pitch) + Side / 2, 0, Side - 1);
            for (int j = Point(b.Y - y - reach); j <= Point(b.Y - y + reach); j++)
                for (int i = Point(b.X - x - reach); i <= Point(b.X - x + reach); i++)
                {
                    double dx = x + (i - Side / 2) * Pitch - b.X, dy = y + (j - Side / 2) * Pitch - b.Y;
                    double u = Math.Max(0, Math.Abs(dx * cos - dy * sin) - b.Width / 2), v = Math.Max(0, Math.Abs(dx * sin + dy * cos) - b.Depth / 2);
                    all[j * Side + i] = Math.Max(all[j * Side + i], (float)(much * Math.Clamp(1.3 - double.Hypot(u, v) / far, 0, 1)));
                }
        }
        return all;
    }
}

// The whole city as it looks now, or the part of it in a window. Roads are its main roads and streets together with all other roads of the
// world, and only the whole city has them.
public sealed class Town(ImmutableArray<TownField> fields, ImmutableArray<RoadPiece> roads)
{
    public static readonly Town None = new([], []);
    public ImmutableArray<TownField> Fields => fields;
    public ImmutableArray<RoadPiece> Roads => roads;
    public IEnumerable<TownBuilding> Buildings => fields.SelectMany(f => f.Buildings);

    public Town Near(Window w)
    {
        const double r = TownField.Reach;
        return fields.IsEmpty ? None : new([.. fields.Where(f => f.X + r >= w.Left && f.X - r <= w.Right && f.Y + r >= w.Bottom && f.Y - r <= w.Top)], []);
    }

    public bool Same(Town other) => ReferenceEquals(this, other) || fields.SequenceEqual(other.Fields);

    // Whether people keep the ground free of wild plants here.
    public bool Cleared(double x, double y) => fields.Any(f => f.Worn(x, y) > 0.25);

    // A square picture for the shader of the ground with two bytes for each point: how much the ground is trodden down, and how
    // much of that is the dirt of factories.
    public byte[] Picture(double left, double bottom, int side, double pitch)
    {
        var data = new byte[side * side * 2];
        foreach (var f in fields)
        {
            int Point(double metres, double corner) => (int)Math.Clamp(Math.Floor((metres - corner) / pitch), -1, side);
            for (int j = Math.Max(0, Point(f.Y - TownField.Reach, bottom)); j <= Math.Min(side - 1, Point(f.Y + TownField.Reach, bottom)); j++)
                for (int i = Math.Max(0, Point(f.X - TownField.Reach, left)); i <= Math.Min(side - 1, Point(f.X + TownField.Reach, left)); i++)
                {
                    byte much = (byte)(f.Worn(left + (i + 0.5) * pitch, bottom + (j + 0.5) * pitch) * 255);
                    int at = (j * side + i) * 2;
                    if (much > data[at]) data[at] = much;
                    if (f.Works && much > data[at + 1]) data[at + 1] = much;
                }
        }
        return data;
    }
}
