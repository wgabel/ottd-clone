using System.Collections.Immutable;

namespace Transport.World;

// The main roads of a city, which it grows along. Old roads that pass it are main roads already. New ones leave in every direction
// that has none, wander, fork and end in the country. Pieces of rings join them.
//
// They follow from the seed, the natural land, the places and the old roads, so nothing about them is saved. They lead around
// rock, water and the ground of other places. Like old roads they are only a look and block nothing.
public sealed class CityRoads
{
    // Metres from the middle of the city where main roads end, and over which they fade before that.
    public const int Far = 1400;
    private const int Fades = 300;
    // Metres between two points, and the sharpest bend from one to the next. It gives a radius of 40 m.
    private const int Step = 10;
    private const double Bend = 0.25;
    // Metres that a road looks ahead for land it can cross.
    private const int Ahead = 80;
    // A road joins another one this close, but only after so many metres. Shorter ones are not built.
    private const int Join = 40, Alone = 250, Least = 150;
    private const int Ways = 8;
    // Where rings lie, and how likely a piece between two roads is.
    private static readonly (int Radius, double Chance)[] Rings = [(190, 1), (400, 0.85), (720, 0.6), (1050, 0.3)];

    public readonly record struct Spot(double X, double Y);

    private readonly Relief land;
    private readonly ImmutableArray<PlaceGround> others;
    private readonly int x, y;
    private readonly List<ImmutableArray<Spot>> all = [];

    // New roads, each as a line of points a few metres apart.
    public ImmutableArray<ImmutableArray<Spot>> Lines { get; }

    // Id is the number of the city among the places, which tells how its dirt tracks lie.
    public CityRoads(uint seed, Relief natural, int id, int x, int y, ImmutableArray<PlaceGround> others, IEnumerable<Road> old)
    {
        (land, this.others, this.x, this.y) = (natural, others, x, y);
        foreach (var road in old) Follow(road.Path);
        int known = all.Count;
        // Where old roads already leave.
        var ways = all.SelectMany(line => Crossings(line, Alone)).Select(p => Way(x, y, p.X, p.Y)).ToList();
        var gates = DirtTracks.Ends("City", id, x, y).ToArray();
        uint state = Noise.Mix(seed ^ 0xC17Fu);

        var begun = new List<(ImmutableArray<Spot> Line, Spot Way)>();
        var way = Turned(new(1, 0), Draw());
        for (int i = 0; i < Ways; i++, way = Turned(way, 1))
        {
            var own = Turned(way, 0.3 * Draw() - 0.15);
            uint key = Noise.Mix(state ^ (uint)(i + 1));
            if (ways.Any(w => Dot(w, own) > 0.86)) continue;
            var gate = gates.MaxBy(g => Dot(Way(x, y, g.X, g.Y), own));
            if (Walk(new(gate.X, gate.Y), new(Math.Cos(gate.Angle), Math.Sin(gate.Angle)), own, key) is { } line) begun.Add((line, own));
        }
        // Forks turn off to either side and go on in their own direction.
        foreach (var (line, own) in begun)
            foreach (var (from, to, chance) in new[] { (220, 440, 0.8), (680, 940, 0.65) })
            {
                double lucky = Draw(), side = Draw() < 0.5 ? 1 : -1, turn = 0.5 + 0.45 * Draw();
                int at = (int)(from + (to - from) * Draw()) / Step;
                if (lucky > chance || at + Least / Step >= line.Length) continue;
                Walk(line[at], Way(line[at].X, line[at].Y, line[at + 1].X, line[at + 1].Y), Turned(own, side * turn), Noise.Mix(state ^ (uint)at));
            }
        foreach (var (radius, chance) in Rings) Ring(radius, chance);
        Lines = [.. all.Skip(known)];

        double Draw()
        {
            state = Noise.Mix(state + 0x9E3779B9u);
            return state / 4294967296.0;
        }

        void Ring(int radius, double chance)
        {
            // In the order of their directions around the city.
            var spots = all.SelectMany(line => Crossings(line, radius)).OrderBy(p => Around(p.X - x, p.Y - y)).ThenBy(p => p.X).ToArray();
            for (int i = 0; i < spots.Length && spots.Length > 2; i++)
            {
                var (a, b) = (spots[i], spots[(i + 1) % spots.Length]);
                double apart = Length(b.X - a.X, b.Y - a.Y), lucky = Draw(), bulge = 0.92 + 0.16 * Draw();
                var middle = new Spot((a.X + b.X) / 2, (a.Y + b.Y) / 2);
                double away = Length(middle.X - x, middle.Y - y);
                if (lucky > chance || apart < 80 || apart > radius * 1.45 || away < radius * 0.3) continue;
                // A curve that touches the ring half way between both roads.
                double grow = radius * bulge / away;
                var top = new Spot(2 * (x + (middle.X - x) * grow) - middle.X, 2 * (y + (middle.Y - y) * grow) - middle.Y);
                int steps = (int)Math.Ceiling(apart * 1.2 / Step);
                var line = new Spot[steps + 1];
                for (int n = 0; n <= steps; n++)
                {
                    double t = (double)n / steps, u = 1 - t;
                    line[n] = new(u * u * a.X + 2 * u * t * top.X + t * t * b.X, u * u * a.Y + 2 * u * t * top.Y + t * t * b.Y);
                }
                if (line.All(p => Open(p)) && Enumerable.Range(0, steps).All(n => Gentle(line[n], line[n + 1]))) all.Add([.. line]);
            }
        }
    }

    // How much of a road can be seen here, from 0 to 1.
    public double SeenAt(double px, double py) => Math.Clamp((Far - Length(px - x, py - y)) / Fades, 0, 1);

    // How far the closest main road is, also an old one.
    public double Away(double px, double py)
    {
        double best = double.PositiveInfinity;
        foreach (var line in all)
            for (int i = 0; i + 1 < line.Length; i++)
            {
                double dx = line[i + 1].X - line[i].X, dy = line[i + 1].Y - line[i].Y, square = dx * dx + dy * dy;
                double t = square == 0 ? 0 : Math.Clamp(((px - line[i].X) * dx + (py - line[i].Y) * dy) / square, 0, 1), ex = line[i].X + dx * t - px, ey = line[i].Y + dy * t - py;
                best = Math.Min(best, ex * ex + ey * ey);
            }
        return Math.Sqrt(best);
    }

    // The parts of an old road that are close enough.
    private void Follow(RailPath path)
    {
        var part = ImmutableArray.CreateBuilder<Spot>();
        for (long mm = 0; ; mm = Math.Min(mm + Step * 1000L, path.LengthMm))
        {
            var p = path.PointAt(mm);
            bool close = Length(p.X - x, p.Y - y) < Far;
            if (close) part.Add(new(p.X, p.Y));
            if (close && mm < path.LengthMm) continue;
            if (part.Count > 1) all.Add(part.ToImmutable());
            part.Clear();
            if (mm == path.LengthMm) return;
        }
    }

    // Lays a road that starts in the direction of heading and then keeps to its own way, with bends to both sides.
    private ImmutableArray<Spot>? Walk(Spot at, Spot heading, Spot own, uint key)
    {
        // Metres after which a road wants to go another way.
        const int calm = 220;
        double Wander(int n) => Noise.Mix(key + (uint)n) / 4294967296.0 * 0.9 - 0.45;
        var line = ImmutableArray.CreateBuilder<Spot>();
        line.Add(at);
        for (int gone = 0; Length(at.X - x, at.Y - y) < Far && gone < 2 * Far; gone += Step)
        {
            double part = gone % calm / (double)calm;
            var wanted = Turned(own, Wander(gone / calm) * (1 - part) + Wander(gone / calm + 1) * part);
            double cross = heading.X * wanted.Y - heading.Y * wanted.X, turn = Dot(heading, wanted) > 0 ? Math.Clamp(cross, -Bend, Bend) : cross > 0 ? Bend : -Bend;
            // Turns as it wants, or as little more as it needs to. In a corner it goes where it gets farthest.
            Spot best = heading;
            int farthest = 0;
            foreach (double other in Enumerable.Range(-5, 11).Select(i => i * Bend / 5).OrderBy(t => Math.Abs(t - turn)).Prepend(turn))
            {
                var next = Turned(heading, other);
                int free = Free(at, next);
                if (free <= farthest) continue;
                (best, farthest) = (next, free);
                if (free == Ahead) break;
            }
            if (farthest < 2 * Step) break;
            (at, heading) = (new(at.X + best.X * Step, at.Y + best.Y * Step), best);
            line.Add(at);
            if (gone >= Alone && Closest(at) is { } joined)
            {
                if (Gentle(at, joined)) line.Add(joined);
                break;
            }
        }
        if ((line.Count - 1) * Step < Least) return null;
        all.Add(line.ToImmutable());
        return all[^1];
    }

    // Metres that a road can go straight on.
    private int Free(Spot at, Spot way)
    {
        var last = at;
        for (int n = Step; n <= Ahead; n += Step)
        {
            var next = new Spot(at.X + way.X * n, at.Y + way.Y * n);
            if (!Open(next) || !Gentle(last, next)) return n - Step;
            last = next;
        }
        return Ahead;
    }

    private Spot? Closest(Spot at)
    {
        Spot? best = null;
        double least = Join * Join;
        foreach (var line in all)
            foreach (var p in line)
                if ((p.X - at.X) * (p.X - at.X) + (p.Y - at.Y) * (p.Y - at.Y) is var square && square < least) (best, least) = (p, square);
        return best;
    }

    private bool Open(Spot p) => land.At(p.X, p.Y).Usable && !others.Any(g => g.Holds(p.X, p.Y));
    private bool Gentle(Spot a, Spot b) => Math.Abs(land.At(a.X, a.Y).Height - land.At(b.X, b.Y).Height) * 100 <= Road.MaxClimb * Length(b.X - a.X, b.Y - a.Y);

    // Where a line crosses a circle around the city.
    private IEnumerable<Spot> Crossings(ImmutableArray<Spot> line, int radius)
    {
        for (int i = 0; i + 1 < line.Length; i++)
            if (Length(line[i].X - x, line[i].Y - y) < radius != Length(line[i + 1].X - x, line[i + 1].Y - y) < radius) yield return line[i];
    }

    // Only square roots, so that every computer finds the same roads.
    private static double Length(double dx, double dy) => Math.Sqrt(dx * dx + dy * dy);
    private static double Dot(Spot a, Spot b) => a.X * b.X + a.Y * b.Y;
    private static Spot Way(double fromX, double fromY, double toX, double toY) => Length(toX - fromX, toY - fromY) is var far && far > 0 ? new((toX - fromX) / far, (toY - fromY) / far) : new(1, 0);
    // Turns to the left by the angle with this tangent.
    private static Spot Turned(Spot way, double tangent) => Way(0, 0, way.X - way.Y * tangent, way.Y + way.X * tangent);
    // Rises from 0 to 4 once around the city.
    private static double Around(double dx, double dy) => Math.Abs(dx) + Math.Abs(dy) is var sum && sum == 0 ? 0 : dy >= 0 ? 1 - dx / sum : 3 + dx / sum;
}
