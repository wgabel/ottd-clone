using System.Collections.Concurrent;
using System.Collections.Immutable;
using Transport.World;

namespace Transport.Presentation;

// A place that never runs out, with the name of its kind, because this project does not know the simulation.
public readonly record struct Lasting(int Id, string Kind, int X, int Y);

public enum Relic : byte { House, Hall, Chimney, Car }
// Something that stands on the ground. Turn is the direction of its x axis in radians and Radius the room it needs in metres.
public readonly record struct Ruin(Relic Kind, double X, double Y, double Turn, double Radius, int Look);
// Lean is how far a pylon leans, in radians, and Side to which side of its line. A fallen one carries no wires.
public readonly record struct Pylon(double X, double Y, double Turn, double Lean, double Side, bool Fallen);
// Two neighbours that still carry wires. Look decides what is left of each wire.
public readonly record struct Span(Pylon From, Pylon To, uint Look);

// An old road as places every few metres. Whole says how much of it is left there, from 0 to 1.
public sealed class Road
{
    public const double Step = 8, HalfWidth = 3;
    public readonly record struct Spot(double X, double Y, double Angle, double Whole);
    public Spot[] Spots { get; }
    private readonly double left, right, bottom, top;

    public Road(Spot[] spots)
    {
        Spots = spots;
        (left, right, bottom, top) = (spots.Min(s => s.X), spots.Max(s => s.X), spots.Min(s => s.Y), spots.Max(s => s.Y));
    }

    public bool Near(double x, double y, double radius) => x > left - radius && x < right + radius && y > bottom - radius && y < top + radius;

    // The nearest place and how far away it is.
    public (int At, double Away) Closest(double x, double y)
    {
        int best = 0;
        double least = double.MaxValue;
        for (int i = 0; i < Spots.Length; i++)
            if ((Spots[i].X - x) * (Spots[i].X - x) + (Spots[i].Y - y) * (Spots[i].Y - y) is var d && d < least) (best, least) = (i, d);
        return (best, Math.Sqrt(least));
    }
}

// What is left of the old world: roads, pylons and dead villages. Only a look, like forests. It gives nothing and blocks nothing.
// It is a formula of the seed, the land and the places, so nothing is saved. Any thread may ask. Remains make room for whatever
// is built and come back when it is gone.
public sealed class Remains
{
    // A village has a square of its own, stays this far from its edge, and gets a side road if another road is this close.
    private const int Square = 600, Margin = 75, SideRoad = 400;
    // Villages this close to a road stand along it.
    private const double Beside = 120;
    // Metres that remains keep from track. A platform is 7 m wide.
    private const double Setback = 6;
    // No remains need more room than this.
    public const int Reach = 32;
    private const double PylonEvery = 120;

    private sealed record Village(Road? Street, ImmutableArray<Ruin> Ruins);
    private readonly uint seed;
    private readonly Relief land;
    private readonly Lazy<(Road[] Roads, Pylon?[][] Lines)> country;
    private readonly ConcurrentDictionary<(long, long), Village?> villages = new();
    public ImmutableArray<Lasting> Places { get; }

    public Remains(uint seed, Relief land, ImmutableArray<Lasting> places)
    {
        (this.seed, this.land, Places) = (seed, land, places);
        country = new(() => { var roads = Join(); return (roads, Lines(roads)); });
    }

    private static uint Mix(uint v)
    {
        unchecked
        {
            v = (v ^ v >> 16) * 0x7feb352d;
            v = (v ^ v >> 15) * 0x846ca68b;
            return v ^ v >> 16;
        }
    }

    private uint Key(uint kind, long a, long b) => Mix(unchecked(Mix(Mix(seed ^ kind) + (uint)a) ^ (uint)b));
    private static double Unit(uint key, uint channel) => Mix(unchecked(key + channel * 0x9e3779b1u)) / 4294967296.0;

    // No rock, no water and no large crater.
    private bool Open(double x, double y) =>
        land.At(x, y) is { Usable: true, Height: > -1 } && land.Cover(x, y) is { Burnt: < 0.25, Grown: < 0.5 };

    private bool Level(double x, double y, double radius)
    {
        double here = land.At(x, y).Height;
        if (!Open(x, y)) return false;
        for (int i = 0; i < 8; i++)
        {
            var (sin, cos) = Math.SinCos(i * Math.PI / 4);
            if (!Open(x + cos * radius, y + sin * radius) || Math.Abs(land.At(x + cos * radius, y + sin * radius).Height - here) > 1.2) return false;
        }
        return true;
    }

    // Roads -----------------------------------------------------------------------------------------------------------

    // The shortest set of roads that joins all places. It always adds the nearest place that no road has reached yet.
    private Road[] Join()
    {
        var roads = new List<Road>();
        var joined = new HashSet<int> { 0 };
        while (joined.Count < Places.Length)
        {
            var (from, to) = (from a in joined from b in Enumerable.Range(0, Places.Length) where !joined.Contains(b) select (A: a, B: b))
                .MinBy(e => (Square2(Places[e.A], Places[e.B]), e.A, e.B));
            joined.Add(to);
            roads.Add(Between(Places[from], Places[to]));
        }
        return [.. roads];

        static long Square2(Lasting a, Lasting b) => (long)(a.X - b.X) * (a.X - b.X) + (long)(a.Y - b.Y) * (a.Y - b.Y);
    }

    // Leaves both places where the tracks on their ground end, in the direction that those have there.
    private Road Between(Lasting a, Lasting b)
    {
        var (from, to) = (from p in Exits(a) from q in Exits(b) select (P: p, Q: q)).MinBy(e => double.Hypot(e.P.X - e.Q.X, e.P.Y - e.Q.Y));
        uint key = Key(0x3d0f1a57, a.Id, b.Id);
        double length = double.Hypot(to.X - from.X, to.Y - from.Y), pull = length * 0.3, sway = Math.Min(45, length * 0.045);
        var (p1, p2) = (Unit(key, 1) * Math.Tau, Unit(key, 2) * Math.Tau);
        double nx = -(to.Y - from.Y) / length, ny = (to.X - from.X) / length;
        return Lay(t =>
        {
            var (x, y) = Curve(from.X, from.Y, from.X + from.DX * pull, from.Y + from.DY * pull, to.X + to.DX * pull, to.Y + to.DY * pull, to.X, to.Y, t);
            double off = sway * Math.Sin(Math.PI * t) * (Math.Sin(t * 7 + p1) * 0.7 + Math.Sin(t * 13 + p2) * 0.3);
            return (x + nx * off, y + ny * off);
        }, false, false);
    }

    private static IEnumerable<(double X, double Y, double DX, double DY)> Exits(Lasting place)
    {
        var (sin, cos) = Math.SinCos(Scars.Turn(place.Id));
        foreach (var (px, py) in Scars.Exits(place.Kind))
        {
            double x = px * cos + py * sin, y = py * cos - px * sin, far = double.Hypot(x, y);
            yield return (place.X + x, place.Y + y, x / far, y / far);
        }
    }

    private static (double X, double Y) Curve(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy, double t)
    {
        double s = 1 - t, a = s * s * s, b = 3 * s * s * t, c = 3 * s * t * t, d = t * t * t;
        return (a * ax + b * bx + c * cx + d * dx, a * ay + b * by + c * cy + d * dy);
    }

    // Walks along a curve in even steps and asks at each one what is left. Loose ends fade into the grass.
    private Road Lay(Func<double, (double X, double Y)> curve, bool looseStart, bool looseEnd)
    {
        const int fine = 400;
        var by = Enumerable.Range(0, fine + 1).Select(i => curve((double)i / fine)).ToArray();
        var along = new double[fine + 1];
        for (int i = 1; i <= fine; i++) along[i] = along[i - 1] + double.Hypot(by[i].X - by[i - 1].X, by[i].Y - by[i - 1].Y);
        int count = Math.Max(1, (int)Math.Round(along[^1] / Road.Step)), k = 1;
        var places = new (double X, double Y)[count + 1];
        for (int i = 0; i <= count; i++)
        {
            double at = along[^1] * i / count;
            while (k < fine && along[k] < at) k++;
            double t = along[k] == along[k - 1] ? 0 : Math.Clamp((at - along[k - 1]) / (along[k] - along[k - 1]), 0, 1);
            places[i] = (by[k - 1].X + (by[k].X - by[k - 1].X) * t, by[k - 1].Y + (by[k].Y - by[k - 1].Y) * t);
        }
        return new([.. places.Select((p, i) =>
        {
            var (before, after) = (places[Math.Max(0, i - 1)], places[Math.Min(count, i + 1)]);
            double whole = Open(p.X, p.Y) ? Planting.RoadLeft(seed, p.X, p.Y) : 0;
            if (looseStart) whole *= Math.Min(1, i * Road.Step / 24);
            if (looseEnd) whole *= Math.Min(1, (count - i) * Road.Step / 24);
            return new Road.Spot(p.X, p.Y, Math.Atan2(after.Y - before.Y, after.X - before.X), whole);
        })]);
    }

    // Pylons ----------------------------------------------------------------------------------------------------------

    // One line from each steelworks to its nearest coal mine. Null is a pylon that is gone.
    private Pylon?[][] Lines(Road[] roads)
    {
        const double end = 70;
        var lines = new List<Pylon?[]>();
        foreach (var works in Places.Where(p => p.Kind == "Steelworks"))
        {
            var mines = Places.Where(p => p.Kind == "CoalMine").ToArray();
            if (mines.Length == 0) break;
            var mine = mines.MinBy(m => (double.Hypot(m.X - works.X, m.Y - works.Y), m.Id));
            double length = double.Hypot(mine.X - works.X, mine.Y - works.Y), dx = (mine.X - works.X) / length, dy = (mine.Y - works.Y) / length;
            int count = Math.Max(1, (int)Math.Round((length - 2 * end) / PylonEvery));
            lines.Add([.. Enumerable.Range(0, count + 1).Select(i =>
            {
                double at = end + (length - 2 * end) * i / count, x = works.X + dx * at, y = works.Y + dy * at;
                uint key = Key(0x68c1b2e5, works.Id, i);
                if (!Open(x, y) || Places.Any(p => double.Hypot(p.X - x, p.Y - y) < end - 5) || roads.Any(r => r.Near(x, y, 9) && r.Closest(x, y).Away < 9)) return (Pylon?)null;
                double fate = Unit(key, 1);
                return new Pylon(x, y, Math.Atan2(dy, dx), (fate < 0.45 ? 0.05 : 0.2) * Unit(key, 2), Unit(key, 3) < 0.5 ? -1 : 1, fate > 0.82);
            })]);
        }
        return [.. lines];
    }

    // Villages --------------------------------------------------------------------------------------------------------

    private Village? VillageIn(long i, long j) => villages.GetOrAdd((i, j), square => Settle(square.Item1, square.Item2));

    private Village? Settle(long i, long j)
    {
        uint key = Key(0x1f7a90c3, i, j);
        double chance = Unit(key, 0);
        const int room = Square - 2 * Margin;
        for (uint attempt = 0; attempt < 4; attempt++)
        {
            double x = i * Square + Margin + room * Unit(key, 10 + attempt * 2), y = j * Square + Margin + room * Unit(key, 11 + attempt * 2);
            if (chance >= Planting.Villages.At(seed, x, y)) continue;
            if (Place(key, i, j, x, y) is { } village) return village;
        }
        return null;
    }

    private Village? Place(uint key, long i, long j, double x, double y)
    {
        const double half = 84;
        var (roads, lines) = country.Value;
        var (road, at, away) = roads.Select(r => r.Closest(x, y) is var c ? (Road: r, c.At, c.Away) : default).DefaultIfEmpty((Road: null!, 0, double.MaxValue)).MinBy(r => r.Item3);
        Road? own = null;
        Road street;
        int middle;
        if (away < Beside && Inside(road.Spots[at].X, i) && Inside(road.Spots[at].Y, j))
        {
            (street, middle) = (road, at);
            (x, y) = (road.Spots[at].X, road.Spots[at].Y);
        }
        else
        {
            double turn = Unit(key, 1) * Math.PI, bend = (Unit(key, 2) - 0.5) * 24, dx = Math.Cos(turn), dy = Math.Sin(turn);
            (double X, double Y) Along(double s) => (x + dx * s - dy * bend * (1 - s * s / (half * half)), y + dy * s + dx * bend * (1 - s * s / (half * half)));
            own = street = Lay(t => Along((2 * t - 1) * half), true, true);
            middle = street.Spots.Length / 2;
            if (away < SideRoad)
            {
                // Comes from the nearest road and becomes the street of the village.
                var from = road.Spots[at];
                if (double.Hypot(Along(half).X - from.X, Along(half).Y - from.Y) < double.Hypot(Along(-half).X - from.X, Along(-half).Y - from.Y)) (dx, dy, bend) = (-dx, -dy, -bend);
                var near = Along(-half);
                var next = Along(-half + 1);
                double far = double.Hypot(near.X - from.X, near.Y - from.Y), pull = far * 0.4, tx = next.X - near.X, ty = next.Y - near.Y, share = far / (far + 2 * half);
                double side = Math.Sin(from.Angle) * (from.X - x) - Math.Cos(from.Angle) * (from.Y - y) > 0 ? 1 : -1;
                own = Lay(t => t < share
                    ? Curve(from.X, from.Y, from.X - Math.Sin(from.Angle) * side * pull, from.Y + Math.Cos(from.Angle) * side * pull, near.X - tx * pull, near.Y - ty * pull, near.X, near.Y, t / share)
                    : Along(-half + 2 * half * (t - share) / (1 - share)), false, true);
            }
        }
        if (Places.Any(p => double.Hypot(p.X - x, p.Y - y) < 280)) return null;

        var ruins = new List<Ruin>();
        if (Planting.IsWorks(seed, x, y))
        {
            // One hall beside the street and its chimney on the other side.
            int side = Unit(key, 3) < 0.5 ? -1 : 1;
            if (!Put(Relic.Hall, 0, side * 24, 21, 4) || !Put(Relic.Chimney, 14, -side * 20, 14, 5)) return null;
        }
        else
        {
            int wanted = 5 + (int)(8 * Unit(key, 4));
            // Eight plots on each side, taken in a random order.
            foreach (uint plot in Enumerable.Range(0, 16).Select(n => (uint)n).OrderBy(n => Unit(key, 100 + n)))
            {
                if (ruins.Count == wanted) break;
                Put(Relic.House, (plot / 2 - 3.5) * 21 + 3 * Unit(key, 200 + plot), (plot % 2 == 0 ? 1 : -1) * (13 + 5 * Unit(key, 300 + plot)), 9, 400 + plot);
            }
            if (ruins.Count < 5) return null;
        }
        return new(own, [.. ruins]);

        static bool Inside(double v, long cell) => v > cell * Square + Margin && v < (cell + 1) * Square - Margin;

        // So many metres along the street and beside it. Its front looks to the street.
        bool Put(Relic kind, double along, double beside, double radius, uint channel)
        {
            var s = street.Spots[Math.Clamp(middle + (int)Math.Round(along / Road.Step), 0, street.Spots.Length - 1)];
            var (sin, cos) = Math.SinCos(s.Angle);
            double rest = along - Math.Round(along / Road.Step) * Road.Step, px = s.X + cos * rest - sin * beside, py = s.Y + sin * rest + cos * beside;
            if (!Level(px, py, radius * 0.8) || ruins.Exists(r => double.Hypot(r.X - px, r.Y - py) < r.Radius + radius)) return false;
            double free = Road.HalfWidth + (kind == Relic.House ? 6.5 : kind == Relic.Hall ? 11 : 6);
            if (roads.Append(own!).Any(r => r != null && r.Near(px, py, free) && r.Closest(px, py).Away < free)) return false;
            if (lines.Any(l => l.Any(p => p is { } q && double.Hypot(q.X - px, q.Y - py) < radius + 5))) return false;
            uint look = Mix(unchecked(key + channel));
            ruins.Add(new(kind, px, py, s.Angle + (beside > 0 ? Math.PI : 0) + (Unit(look, 1) - 0.5) * 0.24, radius, (int)(look & 0xffff)));
            return true;
        }
    }

    // What a piece of land holds -----------------------------------------------------------------------------------------

    // All roads that may reach into a window.
    public IEnumerable<Road> RoadsIn(double left, double bottom, double right, double top)
    {
        double x = (left + right) / 2, y = (bottom + top) / 2, half = Math.Max(right - left, top - bottom) / 2;
        return country.Value.Roads.Concat(VillagesIn(left, bottom, right, top, SideRoad + Square).Select(v => v.Street).OfType<Road>()).Where(r => r.Near(x, y, half + Road.Step));
    }

    private IEnumerable<Village> VillagesIn(double left, double bottom, double right, double top, double reach)
    {
        for (long j = (long)Math.Floor((bottom - reach) / Square); j * Square <= top + reach; j++)
            for (long i = (long)Math.Floor((left - reach) / Square); i * Square <= right + reach; i++)
                if (VillageIn(i, j) is { } village) yield return village;
    }

    // Whether a line of pylons passes a window. A wire falls when track takes one of its two pylons, which may stand farther away.
    public bool HasLine(double x, double y, double radius) => country.Value.Lines.Any(l => l.Any(p => p is { } q && Math.Abs(q.X - x) < radius && Math.Abs(q.Y - y) < radius));
    public const double LineReach = PylonEvery * 1.6;

    // Remains in a window that nobody built over. Each belongs to the window that holds its middle.
    public Standing In(Window w, ImmutableArray<BuiltTrack> built, ImmutableArray<Site> sites)
    {
        var (roads, lines) = (RoadsIn(w.Left - Reach, w.Bottom - Reach, w.Right + Reach, w.Top + Reach).ToArray(), country.Value.Lines);
        bool Holds(double x, double y, double more = 0) => x >= w.Left - more && x < w.Right + more && y >= w.Bottom - more && y < w.Top + more;
        bool Free(double x, double y, double radius) => !built.Any(t => t.Path.Within(x, y, radius + Setback)) && !sites.Any(s => double.Hypot(s.X - x, s.Y - y) < s.Radius + radius);

        var ruins = VillagesIn(w.Left, w.Bottom, w.Right, w.Top, Reach + Beside).SelectMany(v => v.Ruins).Where(r => Holds(r.X, r.Y, Reach) && Free(r.X, r.Y, r.Radius)).ToList();
        foreach (var road in roads)
            for (int i = 2; i < road.Spots.Length - 2; i += 4)
            {
                var s = road.Spots[i];
                if (!Holds(s.X, s.Y, Reach)) continue;
                uint key = Key(0x4be17d29, (long)Math.Round(s.X), (long)Math.Round(s.Y));
                if (Unit(key, 1) >= 0.09 * s.Whole) continue;
                double beside = (Unit(key, 2) - 0.5) * 6, x = s.X - Math.Sin(s.Angle) * beside, y = s.Y + Math.Cos(s.Angle) * beside;
                if (Free(x, y, 3)) ruins.Add(new(Relic.Car, x, y, s.Angle + (Unit(key, 3) - 0.5) * 1.3 + (Unit(key, 4) < 0.5 ? Math.PI : 0), 3, (int)(key & 0xffff)));
            }

        var pylons = new List<Pylon>();
        var spans = new List<Span>();
        foreach (var (line, number) in lines.Select((l, n) => (l, n)))
            for (int i = 0; i < line.Length; i++)
            {
                if (line[i] is not { } here || !Holds(here.X, here.Y, Reach) || !Free(here.X, here.Y, 4)) continue;
                pylons.Add(here);
                if (!here.Fallen && Holds(here.X, here.Y) && i + 1 < line.Length && line[i + 1] is { Fallen: false } next && Free(next.X, next.Y, 4)) spans.Add(new(here, next, Key(0x52d9f06b, number, i)));
            }
        return new(roads, [.. ruins], [.. pylons], [.. spans], w);
    }

    // How close the nearest road is and how much of it is left, two bytes for each point of a square picture. One is the middle
    // of a road and zero is Range metres away. Clients paint roads from it.
    public byte[] Picture(double left, double bottom, double size, int side, double range, ImmutableArray<BuiltTrack> built)
    {
        var data = new byte[side * side * 2];
        double pitch = size / side;
        foreach (var road in RoadsIn(left - range, bottom - range, left + size + range, bottom + size + range))
            for (int n = 0; n + 1 < road.Spots.Length; n++)
            {
                var (a, b) = (road.Spots[n], road.Spots[n + 1]);
                if (a.Whole == 0 && b.Whole == 0) continue;
                double dx = b.X - a.X, dy = b.Y - a.Y, long2 = Math.Max(1e-9, dx * dx + dy * dy);
                int i0 = Math.Max(0, (int)Math.Floor((Math.Min(a.X, b.X) - range - left) / pitch)), i1 = Math.Min(side - 1, (int)((Math.Max(a.X, b.X) + range - left) / pitch));
                int j0 = Math.Max(0, (int)Math.Floor((Math.Min(a.Y, b.Y) - range - bottom) / pitch)), j1 = Math.Min(side - 1, (int)((Math.Max(a.Y, b.Y) + range - bottom) / pitch));
                if (i0 > i1 || j0 > j1) continue;
                // Track lies on top in wide views, where a gap beside it would be too small to see.
                var near = pitch > 4 ? [] : built.Where(t => t.Path.Within((a.X + b.X) / 2, (a.Y + b.Y) / 2, range + Road.Step + Setback)).ToArray();
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        double x = left + (i + 0.5) * pitch, y = bottom + (j + 0.5) * pitch, t = Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / long2, 0, 1);
                        double close = 1 - double.Hypot(x - a.X - dx * t, y - a.Y - dy * t) / range;
                        int at = (j * side + i) * 2;
                        if (close <= 0 || (byte)(close * 255) <= data[at]) continue;
                        data[at] = (byte)(close * 255);
                        data[at + 1] = near.Any(track => track.Path.Within(x, y, 5)) ? (byte)0 : (byte)((a.Whole + (b.Whole - a.Whole) * t) * 255);
                    }
            }
        return data;
    }
}

// The remains around one window. Plants ask it for room.
public sealed class Standing(Road[] roads, ImmutableArray<Ruin> around, ImmutableArray<Pylon> near, ImmutableArray<Span> spans, Window w)
{
    private readonly Road.Spot[] spots = [.. roads.SelectMany(r => r.Spots).Where(s => s.Whole > 0.4 && s.X > w.Left - 20 && s.X < w.Right + 20 && s.Y > w.Bottom - 20 && s.Y < w.Top + 20)];
    private bool Holds(double x, double y) => x >= w.Left && x < w.Right && y >= w.Bottom && y < w.Top;
    public IEnumerable<Ruin> Ruins => around.Where(r => Holds(r.X, r.Y));
    public IEnumerable<Pylon> Pylons => near.Where(p => Holds(p.X, p.Y));
    public ImmutableArray<Span> Spans => spans;

    // Whether a place lies on a road that is still there. Grass grows where it is gone.
    public bool OnRoad(double x, double y, double more = 0)
    {
        foreach (var s in spots)
        {
            double dx = x - s.X, dy = y - s.Y;
            if (dx * dx + dy * dy > 40 + 12 * more) continue;
            var (sin, cos) = Math.SinCos(s.Angle);
            if (Math.Abs(dx * cos + dy * sin) <= Road.Step * 0.55 && Math.Abs(dy * cos - dx * sin) < Road.HalfWidth + more) return true;
        }
        return false;
    }

    // Trees also keep clear of walls and pylons.
    public bool Blocks(double x, double y) => OnRoad(x, y, 1.8) ||
        around.Any(r => double.Hypot(r.X - x, r.Y - y) < r.Radius + 1) || near.Any(p => double.Hypot(p.X - x, p.Y - y) < 4);
}
