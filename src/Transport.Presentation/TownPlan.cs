using System.Collections.Immutable;
using Transport.World;

namespace Transport.Presentation;

// Decides what stands in every field of a city. It is only a look: a formula of the seed, the natural land, the fields, the roads and
// the number of people, and nothing is saved.
//
// Every field has small streets of its own that follow the closest main road, with blocks of buildings between them. The kind of its
// district says what most blocks look like, and some come from other kinds or are small green squares. A field fills up from the main roads
// on. The youngest fields keep gaps, so a city gets sparse towards its edge. The closer to the middle, the higher the
// buildings, and all of them rise with the city.
//
// Planning a field takes a while, so clients ask on a worker. Keeps the last look of each field, so only one thread at a time may ask.
public sealed class TownPlan
{
    // The look changes after so many more people.
    private const int Step = 50;
    // From so many people on the middle of the village makes room for towers. Clients draw the village until then.
    public const int Grown = 800;
    // Radius of the middle of a village in metres.
    private const double Village = 46;
    // Fields share the radius of a round city with parks: this many metres times the root of their number.
    private const double Radius = 88.7;
    // The highest towers, as a share of the radius of the city, and at most in metres. Towers stand within this share of the radius.
    private const double Peak = 0.27, Within = 0.5;
    private const int Highest = 250;
    // Lower buildings do not become towers.
    private const double Tower = 15;
    // Half the width of a street, and half of that of a main road.
    private const double Lane = 1.9, Main = Road.Width / 2d;
    // Villages farther out, the least distance between two of them and from the middle.
    private const int Hamlets = 6, HamletsApart = 380, HamletsFrom = 520, HamletsTo = 1150;

    // Order says when the building comes while its field fills, from 0 to 1. Luck is how much of the height at this place it gets.
    private readonly record struct Lot(TownBuilding Building, double Order, double Luck, double Middle, double Road);
    private sealed record Layout(ImmutableArray<Lot> Lots, ImmutableArray<RoadPiece> Streets);
    private readonly record struct Look(double Fill, int Size, bool Grown);

    private readonly uint seed;
    private readonly Relief land;
    private readonly CityFields fields;
    private readonly ImmutableArray<RoadPiece> roads, inner;
    private readonly Layout?[] homes, parks;
    private readonly (Look Look, TownField Field)?[] shown;
    private readonly TownField?[] shownParks;
    private readonly Dictionary<int, TownField> hamlets;
    private (long People, Town Town)? last;

    // Id is the number of the city among the places, and roads are all roads of the world without small streets.
    public TownPlan(uint seed, Relief natural, CityFields fields, int id, ImmutableArray<RoadPiece> roads)
    {
        (this.seed, land, this.fields, this.roads) = (seed, natural, fields, roads);
        (homes, parks) = (new Layout?[fields.Homes.Length], new Layout?[fields.Parks.Length]);
        (shown, shownParks) = (new (Look, TownField)?[fields.Homes.Length], new TownField?[fields.Parks.Length]);
        // The dirt tracks of the village stay as streets.
        var middle = fields.Homes[0];
        var (sin, cos) = Math.SinCos(DirtTracks.Turn(id));
        (double X, double Y) Place((double X, double Y) p) => (middle.X + p.X * cos + p.Y * sin, middle.Y + p.Y * cos - p.X * sin);
        inner = [.. DirtTracks.Of("City").SelectMany(line => line.Zip(line.Skip(1), (a, b) => (A: Place(a), B: Place(b)))).Select(s => new RoadPiece(s.A.X, s.A.Y, s.B.X, s.B.Y, 1, 1, 0, 0))];

        // Fields that the city reaches late and that lie at a main road.
        hamlets = [];
        foreach (int i in Enumerable.Range(0, fields.Homes.Length).OrderBy(i => Noise(fields.Homes[i].Cell, 5)))
        {
            var f = fields.Homes[i];
            double away = double.Hypot(f.X - middle.X, f.Y - middle.Y);
            if (hamlets.Count == Hamlets) break;
            if (away < HamletsFrom || away > HamletsTo || fields.Roads.Away(f.X, f.Y) > 50 || hamlets.Values.Any(h => double.Hypot(h.X - f.X, h.Y - f.Y) < HamletsApart)) continue;
            var all = Home(i).Lots.Where(l => l.Road < 40 && l.Building.Kind is TownKind.House or TownKind.Villa or TownKind.Tree).OrderBy(l => l.Order).Take(26).Select(l => l.Building);
            hamlets.Add(i, new(f.X, f.Y, false, [.. all], []));
        }
    }

    // The city with so many people. The same number gives the same object.
    public Town At(long people)
    {
        people = people / Step * Step;
        if (last is { } known && known.People == people) return known.Town;
        const int full = 200;
        int own = (int)Math.Min(homes.Length, (people + full - 1) / full), size = own < CityFields.InDistrict ? own : own / CityFields.InDistrict * CityFields.InDistrict;
        double share = own * full <= people ? 1 : (people - (own - 1) * full) / (double)full;
        var all = ImmutableArray.CreateBuilder<TownField>();
        for (int i = 0; i < homes.Length; i++)
        {
            var f = fields.Homes[i];
            if (i >= own)
            {
                if (hamlets.TryGetValue(i, out var hamlet)) all.Add(hamlet);
                continue;
            }
            double fill = i == own - 1 ? 0.6 * share : Math.Min(1, 0.6 + 0.15 * ((own - 1 - i) / 3));
            // Only fields close to the middle change when towers rise.
            bool high = double.Hypot(f.X - fields.Homes[0].X, f.Y - fields.Homes[0].Y) < Radius * Math.Sqrt(size) * Within + TownField.Reach;
            var look = new Look(fill, high ? size : 0, people >= Grown);
            if (shown[i] is not { } before || before.Look != look) shown[i] = before = (look, Show(f, Home(i), look));
            all.Add(before.Field);
        }
        int district = own == 0 ? -1 : fields.Homes[own - 1].District;
        for (int i = 0; i < parks.Length; i++)
            if (fields.Parks[i] is var park && park.District <= district)
                all.Add(shownParks[i] ??= new(park.X, park.Y, false, [.. (parks[i] ??= Park(park)).Lots.Select(l => l.Building)], []));
        var town = new Town(all.ToImmutable(), [.. roads, .. all.SelectMany(f => f.Streets)]);
        last = (people, town);
        return town;
    }

    private TownField Show(CityField field, Layout layout, Look look)
    {
        double radius = Radius * Math.Sqrt(look.Size), peak = Math.Min(Highest, Peak * radius);
        var standing = ImmutableArray.CreateBuilder<TownBuilding>();
        foreach (var lot in layout.Lots)
        {
            if (lot.Order > look.Fill || !look.Grown && lot.Middle < Village) continue;
            var b = lot.Building;
            if (b.Kind is TownKind.House or TownKind.Tenement && look.Size > 0)
            {
                // A tent: steep near the middle and flat farther out.
                double high = Math.Min(Highest, peak * Math.Pow(Math.Max(0, 1 - lot.Middle / (radius * Within)), 2.6) * lot.Luck);
                if (high > Tower && b.Width >= 12) b = b with { Kind = TownKind.Tower, Height = (float)high };
                else if (high > b.Height) b = b with { Height = (float)Math.Min(high, 13) };
            }
            standing.Add(b);
        }
        return new(field.X, field.Y, CityFields.KindOf(field.District) == DistrictKind.Industry, standing.ToImmutable(), layout.Streets);
    }

    private double Noise(int cell, int purpose) => new Random(unchecked((int)(seed * 31 + (uint)cell * 7919 + (uint)purpose * 104729))).NextDouble();
    private Layout Home(int i) => homes[i] ??= Build(i);

    // What other kinds of blocks a district has, in percent. Green is a small square with trees.
    private enum Block { Centre, Old, Brick, Garden, Works, Flats, Green }
    private static readonly Dictionary<Block, (Block Kind, int Percent)[]> Mixed = new()
    {
        [Block.Centre] = [],
        [Block.Old] = [(Block.Brick, 13), (Block.Flats, 5), (Block.Works, 5), (Block.Green, 6)],
        [Block.Brick] = [(Block.Old, 15), (Block.Flats, 6), (Block.Works, 7), (Block.Green, 5)],
        [Block.Flats] = [(Block.Old, 14), (Block.Brick, 9), (Block.Green, 9)],
        [Block.Works] = [(Block.Brick, 13), (Block.Old, 10), (Block.Flats, 4)],
        [Block.Garden] = [(Block.Old, 15), (Block.Flats, 3), (Block.Green, 9)]
    };
    private static Block BlockOf(DistrictKind kind) => kind switch
    {
        DistrictKind.Centre => Block.Centre, DistrictKind.OldTown => Block.Old, DistrictKind.BrickQuarter => Block.Brick, DistrictKind.GardenSuburb => Block.Garden,
        DistrictKind.Industry => Block.Works, _ => Block.Flats
    };

    // A field with the land it can use and a frame that is turned like the closest main road.
    private sealed class Ground
    {
        private readonly CityFields fields;
        private readonly (double X, double Y)[] outline;
        private readonly RoadPiece[] near;
        public readonly double X, Y, Angle, Sin, Cos;

        public Ground(CityFields fields, CityField field, IEnumerable<RoadPiece> roads, double unturned)
        {
            (this.fields, X, Y) = (fields, field.X, field.Y);
            outline = [.. fields.Cells.Outline(field.Cell)];
            near = [.. roads.Where(r => double.Hypot((r.X1 + r.X2) / 2 - field.X, (r.Y1 + r.Y2) / 2 - field.Y) < TownField.Reach + 40)];
            Angle = near.Length == 0 ? unturned : near.MinBy(r => r.At(field.X, field.Y).Distance) is var r ? Math.Atan2(r.Y2 - r.Y1, r.X2 - r.X1) : 0;
            (Sin, Cos) = Math.SinCos(Angle);
        }

        public IEnumerable<RoadPiece> Roads => near;
        // U runs along the main road and v to its left.
        public (double X, double Y) Place(double u, double v) => (X + u * Cos - v * Sin, Y + u * Sin + v * Cos);
        // Metres to the middle of the closest main road.
        public double Road(double x, double y)
        {
            double best = 999;
            foreach (var r in near) best = Math.Min(best, r.At(x, y).Distance);
            return best;
        }

        // Metres to the closest side of the field, below 0 outside of it.
        public double Inside(double x, double y)
        {
            double least = double.PositiveInfinity;
            for (int i = 0; i < outline.Length; i++)
            {
                var (a, b) = (outline[i], outline[(i + 1) % outline.Length]);
                double dx = b.X - a.X, dy = b.Y - a.Y, length = double.Hypot(dx, dy);
                if (length < 0.01) continue;
                double side = (dx * (y - a.Y) - dy * (x - a.X)) / length, own = dx * (Y - a.Y) - dy * (X - a.X);
                least = Math.Min(least, own < 0 ? -side : side);
            }
            return least;
        }

        public bool Free(double x, double y, double room) => Inside(x, y) > room && Road(x, y) > Main + 0.8 + room && fields.Open(x, y);

        // Whether a building fits, with its width along u.
        public bool Fits(double u, double v, double w, double d)
        {
            double room = Math.Min(w, d) / 2, beyond = Math.Abs(w - d) / 2;
            foreach (int e in new[] { 0, -1, 1 })
            {
                var (x, y) = w > d ? Place(u + e * beyond, v) : Place(u, v + e * beyond);
                if (!Free(x, y, room)) return false;
            }
            return true;
        }
    }

    private Layout Build(int index)
    {
        var field = fields.Homes[index];
        var middle = fields.Homes[0];
        var own = BlockOf(CityFields.KindOf(field.District));
        var g = new Ground(fields, field, roads.Concat(inner), Noise(field.Cell, 1) * Math.PI);
        var random = new Random((int)(Noise(field.Cell, 2) * int.MaxValue));
        double Next(double a, double b) => a + (b - a) * random.NextDouble();
        var lots = ImmutableArray.CreateBuilder<Lot>();
        var streets = ImmutableArray.CreateBuilder<RoadPiece>();
        // Width and depth of a block, and the street between two of them.
        double shift = random.NextDouble() < 0.4 ? 0.4 : 0;
        var (bw, bh, st) = own switch
        {
            Block.Centre => (Next(54, 68), 42, 9), Block.Old => (Next(62, 92), 32, 7), Block.Brick => (Next(56, 76), 44, 7.5), Block.Flats => (66, 46, 8),
            Block.Works => (Next(66, 88), 56, 8), _ => (Next(76, 100), 46, 7)
        };
        // One field in five has a church or a hall with a dome.
        bool landmark = index % CityFields.InDistrict == 2 && own != Block.Works;
        int n = (int)Math.Ceiling(150 / (bw + st)) + 1, m = (int)Math.Ceiling(150 / (bh + st));
        foreach (var (i, j) in (from i in Enumerable.Range(-n, 2 * n + 1) from j in Enumerable.Range(-m, 2 * m + 1) orderby Math.Abs(i) + Math.Abs(j), i, j select (i, j)).ToArray())
        {
            double u = i * (bw + st) + (j & 1) * shift * bw, v = j * (bh + st);
            // Streets on two sides. The next blocks have those on the others.
            Street(u - (bw + st) / 2, v - (bh + st) / 2, u + (bw + st) / 2, v - (bh + st) / 2);
            Street(u - (bw + st) / 2, v - (bh + st) / 2, u - (bw + st) / 2, v + (bh + st) / 2);
            if (landmark && Landmark(u, v)) { landmark = false; continue; }
            var kind = own;
            int chance = random.Next(100);
            foreach (var (other, percent) in Mixed[own])
                if ((chance -= percent) < 0) { kind = other; break; }
            // Large halls stand where the whole block is free.
            if (kind == Block.Works && own != Block.Works && !g.Fits(u, v, bw * 0.8, bh * 0.7)) kind = own;
            Fill(kind, u, v);
        }
        foreach (var r in g.Roads)
        {
            // Trees along main roads.
            double x = (r.X1 + r.X2) / 2, y = (r.Y1 + r.Y2) / 2, length = double.Hypot(r.X2 - r.X1, r.Y2 - r.Y1);
            if (length == 0 || Math.Abs(r.Start % 20 - 10) > length / 2) continue;
            foreach (int e in new[] { -1, 1 })
                if (random.Next(3) > 0 && (X: x - (r.Y2 - r.Y1) / length * e * 5.6, Y: y + (r.X2 - r.X1) / length * e * 5.6) is var p && g.Inside(p.X, p.Y) > 0 && g.Road(p.X, p.Y) > 5 && fields.Open(p.X, p.Y))
                    Put(new(TownKind.Tree, p.X, p.Y, 0, 4, 4, (float)Next(3.6, 5), (byte)random.Next(256)));
        }
        return new(lots.ToImmutable(), streets.ToImmutable());

        void Street(double u1, double v1, double u2, double v2)
        {
            double length = double.Hypot(u2 - u1, v2 - v1);
            int parts = Math.Max(1, (int)Math.Round(length / 8));
            (double X, double Y)? from = null;
            int since = 0;
            for (int i = 0; i <= parts; i++)
            {
                double t = Math.Min(1, (i + 0.5) / parts), s = (double)i / parts;
                var (x, y) = g.Place(u1 + (u2 - u1) * t, v1 + (v2 - v1) * t);
                var here = g.Place(u1 + (u2 - u1) * s, v1 + (v2 - v1) * s);
                bool open = i < parts && g.Inside(x, y) > -2 && fields.Open(x, y);
                // Pieces stay short, so that windows find them by their middle.
                if (from is { } start && (!open || i - since == 4))
                {
                    streets.Add(new(start.X, start.Y, here.X, here.Y, 0.9, 0.9, 0, 0, Lane));
                    from = null;
                }
                if (open && from == null) (from, since) = (here, i);
            }
        }

        void Put(TownBuilding b)
        {
            double road = g.Road(b.X, b.Y);
            lots.Add(new(b, 0.55 * random.NextDouble() + 0.45 * Math.Min(1, road / 70), random.Next(6) == 0 ? Next(1, 1.25) : Next(0.42, 0.75), double.Hypot(b.X - middle.X, b.Y - middle.Y), road));
        }

        // Turned is a quarter turn to the left as often as it says. Width is along the front of the building.
        bool Add(TownKind kind, double u, double v, double w, double d, double h, int turned = 0, double lean = 0)
        {
            if (!((turned & 1) == 0 ? g.Fits(u, v, w, d) : g.Fits(u, v, d, w))) return false;
            var (x, y) = g.Place(u, v);
            Put(new(kind, x, y, turned * Math.PI / 2 - g.Angle + lean, (float)w, (float)d, (float)h, (byte)random.Next(256)));
            return true;
        }

        void Tree(double u, double v)
        {
            var (x, y) = g.Place(u, v);
            if (g.Free(x, y, 2)) Put(new(TownKind.Tree, x, y, 0, 4, 4, (float)Next(3.2, 5.6), (byte)random.Next(256)));
        }

        bool Landmark(double u, double v) => field.District % 2 == 1 ? Add(TownKind.Church, u, v, 28, 12, 44) : Add(TownKind.Dome, u, v, 36, 22, 30);

        void Fill(Block kind, double u, double v)
        {
            switch (kind)
            {
                case Block.Green:
                    for (int i = 0; i < 12; i++) Tree(u + Next(-bw / 2, bw / 2), v + Next(-bh / 2, bh / 2));
                    return;
                case Block.Works:
                    if (random.Next(8) == 0)
                    {
                        double wide = Next(17, 21);
                        for (int i = 0; i < 2; i++) Add(TownKind.Tank, u + (i - 0.5) * bw * 0.45, v, wide, wide, Next(11, 15));
                        return;
                    }
                    bool one = random.Next(5) < 2;
                    foreach (int e in one ? new[] { 0 } : [-1, 1])
                    {
                        double w = one ? bw * 0.86 : bw * 0.42, d = Math.Min(bh * 0.72, one ? 36 : 30), at = u + e * bw * 0.25, h = Next(7, 11);
                        // A long hall that does not fit makes room for a short one.
                        if (!Add(TownKind.Hall, at, v + 2, w, d, h) && !Add(TownKind.Hall, at, v + 2, w * 0.6, d * 0.6, h)) continue;
                        // A chimney and goods in the yard behind it.
                        int side = random.Next(2) * 2 - 1;
                        if (random.Next(100) < 40) Add(TownKind.Stack, at + side * w * 0.35, v - d / 2 - 2, 4.4, 4.4, Next(30, 48));
                        Add(TownKind.Yard, at - side * w * 0.2, v - bh / 2 + 4.5, 12.8, 7.2, 4);
                    }
                    return;
                case Block.Flats:
                    double tall = new[] { 12, 15, 18, 21, 30 }[random.Next(5)];
                    if (bh > 40) { foreach (int e in new[] { -1, 1 }) Add(TownKind.Slab, u, v + e * 13, Math.Min(42, bw * 0.8), 10, tall); }
                    else Add(TownKind.Slab, u, v, Math.Min(42, bw * 0.8), 10, tall);
                    for (int i = 0; i < 7; i++) Tree(u + Next(-bw / 2, bw / 2), v + Next(-5, 5));
                    return;
            }
            // Houses stand along all sides of a block with a yard in the middle. Fronts look to the street.
            bool villas = kind == Block.Garden;
            double deep = kind switch { Block.Centre => 13, Block.Brick => 10, Block.Garden => 8, _ => 8.5 };
            var type = kind switch { Block.Garden => TownKind.Villa, Block.Old => TownKind.House, _ => TownKind.Tenement };
            foreach (int e in new[] { 1, -1 })
                for (double s = -bw / 2 + (villas ? 4 : 0.5); s < bw / 2 - 5;)
                {
                    double w = Math.Min(kind switch { Block.Centre => Next(13, 18), Block.Brick => Next(14, 21), _ => Next(7.5, 11) }, bw / 2 - s);
                    Add(type, u + s + w / 2, v + e * (bh / 2 - deep / 2 - (villas ? 4 : 0.4)), w, deep, Tall(), e > 0 ? 0 : 2, villas ? Next(-0.1, 0.1) : 0);
                    s += w + (villas ? Next(7, 14) : random.Next(14) == 0 ? 5 : 0);
                }
            if (kind == Block.Brick || kind == Block.Centre || !villas && random.Next(3) == 0)
                foreach (int e in new[] { 1, -1 })
                    for (double s = -bh / 2 + deep + 1; s < bh / 2 - deep - 5;)
                    {
                        double w = Math.Min(kind == Block.Centre ? 16 : Next(8, 13), bh / 2 - deep - s);
                        if (w > 5) Add(w < 12 ? TownKind.House : type, u + e * (bw / 2 - deep / 2 - 0.4), v + s + w / 2, w, deep, Tall(), e > 0 ? 1 : 3);
                        s += w;
                    }
            for (int i = 0; i < (villas ? 9 : kind == Block.Centre ? 0 : 4); i++) Tree(u + Next(-bw * 0.45, bw * 0.45), v + Next(-1, 1) * (villas ? 9 : bh / 2 - deep - 3));

            double Tall() => kind switch { Block.Centre => Next(9.5, 14), Block.Brick => Next(9, 13), Block.Garden => Next(4.2, 6), _ => Next(6, 8.8) };
        }
    }

    // Groups of trees with lawns between them, and a pond where the land is level.
    private Layout Park(CityField field)
    {
        var g = new Ground(fields, field, roads, 0);
        var random = new Random((int)(Noise(field.Cell, 3) * int.MaxValue));
        var all = ImmutableArray.CreateBuilder<Lot>();
        (double X, double Y, double R)? pond = null;
        for (int i = 0; i < 12 && pond == null; i++)
        {
            double x = field.X + random.Next(-45, 46), y = field.Y + random.Next(-45, 46), wide = random.Next(26, 41);
            if (!g.Free(x, y, wide / 2 + 6)) continue;
            double low = double.PositiveInfinity, high = double.NegativeInfinity;
            for (int n = 0; n < 9; n++)
            {
                double at = land.At(x + (n % 3 - 1) * wide / 2, y + (n / 3 - 1) * wide / 2).Height;
                (low, high) = (Math.Min(low, at), Math.Max(high, at));
            }
            if (high - low > 0.35) continue;
            pond = (x, y, wide / 2);
            all.Add(new(new(TownKind.Pond, x, y, random.NextDouble() * Math.PI, (float)wide, (float)(wide * 0.75), 1, 0), 0, 0, 0, 0));
        }
        const int apart = 9;
        for (int j = -14; j <= 14; j++)
            for (int i = -14; i <= 14; i++)
            {
                double x = field.X + i * apart + random.Next(-4, 5), y = field.Y + j * apart + random.Next(-4, 5), chance = random.NextDouble();
                if (!g.Free(x, y, 3) || pond is { } p && double.Hypot(x - p.X, y - p.Y) < p.R + 5) continue;
                // Small patches of the map that says how hard land is to cross.
                if (chance > (WorldMaps.Footing.At(seed, x * 3.5, y * 3.5) > 0.55 ? 0.75 : 0.06)) continue;
                all.Add(new(new(TownKind.Tree, x, y, 0, 4, 4, 3.6f + 2.8f * random.NextSingle(), (byte)random.Next(256)), 0, 0, 0, 0));
            }
        return new(all.ToImmutable(), []);
    }
}
