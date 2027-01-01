using System.Collections.Concurrent;

namespace Transport.World;

// Which rules the land of the detail lab follows, see below. Depth is how deep gullies are, 1 as designed.
public sealed record DetailShape(bool Bent = true, bool Ridged = true, bool Worn = true, bool Large = true,
    bool Floors = true, bool Gullies = true, double Depth = 1);

// Land from the noise node lab. 1 in the noise is High metres, and the place in the middle of the map there lies at MovedX metres.
public sealed record DetailNoise(NoiseGraph Graph, double High, double MovedX);

// Simple land for the detail lab. No game has it. It consists of layers of noise, and each level of detail adds one that is half as
// wide as the last. A level is only asked for heights that stand far enough apart to show its layers.
//
// Six rules make it look like worn mountains, and each can be switched off.
// Bent: all layers are read at a moved place, so that ridges wind.
// Ridged: wide layers have sharp crests.
// Worn: a layer is weaker where the wider ones are already steep.
// Large: a few great mountains carry everything, with quiet land between them.
// Floors: the lowest places are filled, and little else happens on them.
// Gullies: grooves show the way water takes. They begin below the ridges, never cut through one and run into larger ones. Nothing flows.
// They are a formula of the place, after the erosion filter that Erosion.cs in Transport.Presentation names.
//
// With a noise from the noise node lab, that is the land, and none of the six rules counts.
//
// High stretches all heights. Strength changes the layers that are finer than the 8 m between corners of the land in games, and Last is the
// finest one that there is.
public sealed class DetailLand(uint seed, double strength = 1, DetailShape? shape = null, int last = DetailLand.Levels - 1,
    DetailNoise? noise = null, double high = 1)
{
    private readonly DetailShape shape = shape ?? new();

    // Metres between corners at level 0. Every further level has half as many.
    public const double Widest = 512;
    public const int Levels = 15;
    // The level with a corner every 8 m, as in the land of games.
    public const int Rules = 6;
    // A layer is this many times as wide as the distance between corners, so that they can show it.
    private const double Wave = 4;
    // How far level 0 rises in metres, and the share of it that each further layer has.
    private const double First = 520, Share = 0.47, FineShare = 0.42;
    // Layers up to here have sharp crests all over. Later ones take turns between crests and round bumps.
    private const int Crests = 4;
    // How much steep land weakens the layers on it.
    private const double Worn = 1.1;
    // Mountains stand in some regions, and the plains between them keep this share of all layers.
    private const double Regions = 9000, Calm = 0.12, Swell = 260;
    // The same with great mountains, which rise so many metres by themselves.
    private const double LargeRegions = 6500, LargeSwell = 900, LargeCalm = 0.07, LargeLayers = 1.15;
    // The last level that decides where valleys are. Their floors lie at this share of the first layer, are so round at the edge, and
    // keep this share of all detail.
    private const int Broad = 1;
    private const double Floor = -0.30, Round = 0.10, FloorDetail = 0.12;
    // The levels that have gullies, from 512 to 16 m apart. Textures show smaller ones. Their depth is a share of that distance, and half of it where the
    // land already rises by the steepest share of its length.
    private const int FirstGully = 2, LastGully = 7;
    private const double Steepest = 0.8, Depth = 0.19;
    // How much of the slope of a gully leads the smaller ones. With all of it they would turn too quickly and stand like the teeth of a comb.
    private const double Lead = 0.6;
    // What gullies leave of the noise that is as wide as they are.
    private const double Beside = 0.3;
    // Gullies begin so far from the ridges of the widest layers, as a share of how far those can swing.
    private const double Whole = 0.09;
    // How wide the bends are, and how far they move a place, in metres.
    private static readonly (double Width, double Far)[] bends = [(3400, 620), (1100, 170), (340, 38)];

    // What each level adds to a noise from the noise node lab, in metres. No formula tells, so it is the most at some places and a little more.
    // It is kept, because it takes up to a few seconds for slow noises.
    private static readonly ConcurrentDictionary<(DetailNoise, double), double[]> known = new();
    private readonly Lazy<double[]> steps = new(() => noise == null ? [] : known.GetOrAdd((noise, strength), k => Steps(k.Item1, k.Item2)));

    private static double[] Steps(DetailNoise noise, double strength)
    {
        // 25 groups of 16 places. Places close together are much faster for some noises.
        const int groups = 5, places = 4;
        const double apart = 1500, near = 41, more = 1.5;
        var most = new double[Levels];
        // The groups at once, because they do not depend on each other.
        Parallel.For(0, groups * groups, g =>
        {
            double[] x = new double[places * places], y = new double[x.Length];
            for (int k = 0; k < x.Length; k++)
                (x[k], y[k]) = ((g % groups - 2.5) * apart + k % places * near - noise.MovedX, (g / groups - 2.5) * apart + k / places * near);
            double[] Land(int level) => noise.Graph.All(x, y, Wave * Spacing(level), Wave * Spacing(Rules), strength);
            var coarser = Land(0);
            for (int level = 1; level < Levels; level++)
            {
                var land = Land(level);
                double step = 0;
                for (int k = 0; k < x.Length; k++) step = Math.Max(step, Math.Abs(land[k] - coarser[k]) * noise.High * more);
                lock (most) most[level] = Math.Max(most[level], step);
                coarser = land;
            }
        });
        return most;
    }

    // The noise from the lab, if this land is one.
    public DetailNoise? FromLab => noise;

    // What a noise from the lab is asked for at a level: the narrowest octave that counts and the first one that Strength changes, in metres.
    public (double Finest, double Fine, double Strength) Grain(int level) => (Wave * Spacing(Math.Min(level, last)), Wave * Spacing(Rules), strength);

    // How many metres high 1 in that noise is.
    public double Top => high * (noise?.High ?? 0);

    private static double Drawn(DetailNoise noise, double strength, double x, double y, int level) =>
        noise.Graph.At(x - noise.MovedX, y, Wave * Spacing(level), Wave * Spacing(Rules), strength) * noise.High;

    public static double Spacing(int level) => Widest / (1 << level);

    // How the mountains rise at a place by themselves, how strong the layers are on them, and how both change along both axes.
    private readonly record struct Region(double High, double HighX, double HighY, double Much, double MuchX, double MuchY);

    // The place that the layers are read at, and how it moves with the real one.
    private readonly record struct Bend(double U, double V, double UX, double UY, double VX, double VY);

    // The land while layers are added to it. Steep is its slope, which leads the gullies. Quiet is the share of detail that valleys keep, and
    // Open the share of depth that gullies have here, 0 on a ridge.
    private struct Work
    {
        public double High, SteepX, SteepY, Quiet, Open;
    }

    // The height in metres with all layers up to a level.
    public double Height(double x, double y, int level) => high * Plain(x, y, level);

    // The same for many places at once.
    public double[] Heights(double[] x, double[] y, int level)
    {
        if (noise == null) return [.. x.Zip(y, (a, b) => Height(a, b, level))];
        var (finest, fine, much) = Grain(level);
        var all = noise.Graph.All(Array.ConvertAll(x, a => a - noise.MovedX), y, finest, fine, much);
        return Array.ConvertAll(all, v => high * (v * noise.High));
    }

    private double Plain(double x, double y, int level)
    {
        if (noise != null) return Drawn(noise, strength, x, y, Math.Min(level, last));
        var region = Mountains(x, y);
        var bend = Bent(x, y);
        var land = new Work { High = region.High, SteepX = region.HighX, SteepY = region.HighY, Quiet = 1, Open = 1 };
        // The slope at the place that is read weakens layers.
        double slopeX = 0, slopeY = 0, sum = 0;
        int end = Math.Min(level, last);
        for (int i = 0; i <= end; i++)
        {
            double width = Wave * Spacing(i), high = Reach(i) * land.Quiet, soft = 0.5 / (1 << Math.Min(20, level - i));
            if (shape.Gullies && i is >= FirstGully and <= LastGully)
            {
                Carve(ref land, i, x, y, width, soft);
                high *= Beside;
            }
            var (value, dx, dy) = Layer(i, bend, width, soft, out double away);
            if (i <= Broad) land.Open *= Step(away / Whole);
            (slopeX, slopeY) = (slopeX + dx * high * region.Much / width, slopeY + dy * high * region.Much / width);
            high /= 1 + (shape.Worn ? Worn : 0) * (slopeX * slopeX + slopeY * slopeY);
            sum += value * high;
            land.High += value * high * region.Much;
            (dx, dy) = (dx * high * region.Much / width, dy * high * region.Much / width);
            (land.SteepX, land.SteepY) = (land.SteepX + dx * bend.UX + dy * bend.VX, land.SteepY + dx * bend.UY + dy * bend.VY);
            if (i != Math.Min(Broad, end)) continue;
            // The layers grow with the mountains.
            (land.SteepX, land.SteepY) = (land.SteepX + region.MuchX * sum, land.SteepY + region.MuchY * sum);
            if (shape.Floors) Fill(ref land, region, sum / First);
        }
        return land.High;
    }

    private Region Mountains(double x, double y)
    {
        double wide = shape.Large ? LargeRegions : Regions;
        var (value, dx, dy) = Read(40, x, y, wide);
        if (!shape.Large)
        {
            double at = Math.Clamp((value + 0.22) / 0.5, 0, 1), more = (1 - Calm) * 6 * at * (1 - at) / 0.5 / wide;
            return new(value * Swell, dx * Swell / wide, dy * Swell / wide, Calm + (1 - Calm) * Step(at), dx * more, dy * more);
        }
        // They get steeper towards the top, so that there is a summit and no plateau.
        double up = Math.Max(0, (value + 0.08) / 0.6), rise = up * up, turn = 2 * up / 0.6 / wide, layers = LargeLayers * (1 - LargeCalm) * turn;
        return new(rise * LargeSwell, dx * turn * LargeSwell, dy * turn * LargeSwell,
            LargeLayers * (LargeCalm + (1 - LargeCalm) * rise), dx * layers, dy * layers);
    }

    private Bend Bent(double x, double y)
    {
        var all = new Bend(x, y, 1, 0, 0, 1);
        for (int i = 0; shape.Bent && i < bends.Length; i++)
        {
            var (width, far) = bends[i];
            var (a, ax, ay) = Read(41 + 2 * i, x, y, width);
            var (b, bx, by) = Read(42 + 2 * i, x, y, width);
            double turn = far / width;
            all = new(all.U + a * far, all.V + b * far, all.UX + ax * turn, all.UY + ay * turn, all.VX + bx * turn, all.VY + by * turn);
        }
        return all;
    }

    // One layer of noise. Soft makes its crests rounder where corners are far apart, or they would be jagged lines of triangles. The slope turns
    // slowly from one side of a crest to the other. Gullies follow it, and they would be spikes where it turns at once.
    // Away is how far the noise is from its crest.
    private (double Value, double X, double Y) Layer(int i, Bend bend, double width, double soft, out double away)
    {
        var (value, dx, dy) = Read(i, bend.U, bend.V, width);
        away = 1;
        if (!shape.Ridged || i > Crests && i % 2 == 0) return (value, dx, dy);
        away = Math.Abs(value);
        double turn = -1.7 * value / Math.Sqrt(value * value + 0.12);
        return (0.45 - 1.7 * Math.Sqrt(value * value + 0.0025 + soft * soft), dx * turn, dy * turn);
    }

    private void Carve(ref Work land, int i, double x, double y, double width, double soft)
    {
        double steep = Math.Sqrt(land.SteepX * land.SteepX + land.SteepY * land.SteepY);
        // Level land has none, and no ridge is cut. Where the land is very steep they are shallow, or there would be walls.
        double deep = Depth * shape.Depth * width * Step((steep - 0.06) / 0.5) * land.Open * land.Quiet * (i > Rules ? strength : 1);
        deep /= 1 + steep * steep / (Steepest * Steepest);
        if (deep < 0.001) return;
        double sideX = -land.SteepY / steep, sideY = land.SteepX / steep;
        var (cos, sin) = Groove(i, x, y, width, sideX, sideY);
        // Ridges are sharper than beds.
        double half = Math.Max(0, (1 - cos) / 2) + 0.004;
        land.High += deep * (0.45 * cos + 0.55 * (1 - 2 * Math.Sqrt(half + soft * soft)));
        double across = -sin * (0.45 + 0.55 / (2 * Math.Sqrt(half + 0.08))) * 2 * Math.PI / width * deep * Lead;
        (land.SteepX, land.SteepY) = (land.SteepX + sideX * across, land.SteepY + sideY * across);
        // Smaller ones run down the sides of this one and stay below the ridges beside it. Shallow ones have none worth keeping.
        land.Open *= 1 - Step((cos - 0.3) / 0.6) * Math.Min(1, deep / (0.03 * width));
    }

    // Takes the higher one of the land and a floor, with a round edge between them. Layers is the height of all layers as a share of the first.
    private static void Fill(ref Work land, Region region, double layers)
    {
        double above = layers - Floor, edge = Math.Sqrt(above * above + Round * Round), open = (1 + above / edge) / 2;
        land.High += (Floor + (above + edge) / 2 - layers) * First * region.Much;
        (land.SteepX, land.SteepY) = (land.SteepX * open, land.SteepY * open);
        land.Quiet = FloorDetail + (1 - FloorDetail) * Step((open - 0.15) / 0.75);
    }

    // Grooves that run along a slope and lie so many metres apart, as a point on a circle. Cos is 1 on the ridge between two of them and -1 in the
    // bed. Side points across the slope. Every cell has waves of its own, which blend with those of the cells around it.
    private (double Cos, double Sin) Groove(int kind, double x, double y, double width, double sideX, double sideY)
    {
        const double reach = 1.15, cells = 1.35, jitter = 0.7;
        uint key = Noise.Mix(seed + (uint)(kind + 60) * 0x9E3779B9);
        double size = width * cells, a = x / size, b = y / size, left = Math.Floor(a), low = Math.Floor(b), cos = 0, sin = 0, all = 0;
        for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                uint own = Noise.Mix(unchecked(Noise.Mix(key ^ (uint)(long)(left + i)) + (uint)(long)(low + j)));
                double dx = a - left - i - 0.5 - jitter * ((own & 0xffff) / 65535.0 - 0.5), dy = b - low - j - 0.5 - jitter * ((own >> 16) / 65535.0 - 0.5);
                double near = 1 - (dx * dx + dy * dy) / (reach * reach);
                if (near <= 0) continue;
                near *= near * near;
                var (s, c) = Math.SinCos((dx * sideX + dy * sideY) * cells * 2 * Math.PI);
                (cos, sin, all) = (cos + c * near, sin + s * near, all + near);
            }
        // Waves that meet halfway would cancel each other, so they are made about equally strong.
        double strong = Math.Sqrt(cos * cos + sin * sin + 0.04 * all * all);
        return strong > 0 ? (cos / strong, sin / strong) : (0, 0);
    }

    // The most that a level can add to the height of the one before it, in metres.
    public double Most(int level) => high * (noise != null ? steps.Value[level] :
        Reach(level) * 1.8 + (level is >= FirstGully and <= LastGully ? Depth * shape.Depth * Wave * Spacing(level) * 1.3 : 0));

    private double Reach(int level) =>
        First * Math.Pow(Share, Math.Min(level, Rules)) * Math.Pow(FineShare, Math.Max(0, level - Rules)) * (level > Rules ? strength : 1);

    private static double Step(double t) => (t = Math.Clamp(t, 0, 1)) * t * (3 - 2 * t);

    // Noise of a width, and how it changes along both axes over that width. Every kind has its grid turned and moved, or all would be zero at the
    // same places.
    private (double Value, double X, double Y) Read(int kind, double x, double y, double width)
    {
        uint key = Noise.Mix(seed + (uint)kind * 0x9E3779B9);
        var (sin, cos) = Math.SinCos(kind * 0.7 + 0.3);
        double a = (x * cos - y * sin) / width + (key & 0xff) / 256.0, b = (x * sin + y * cos) / width + (key >> 8 & 0xff) / 256.0;
        var (value, da, db) = Sloped(key, a, b);
        return (value, da * cos + db * sin, db * cos - da * sin);
    }

    // The same noise as Noise.Smooth, with its slopes.
    private static (double Value, double X, double Y) Sloped(uint key, double x, double y)
    {
        double left = Math.Floor(x), low = Math.Floor(y), u = x - left, v = y - low;
        uint i = unchecked((uint)(long)left), j = unchecked((uint)(long)low);
        var (ax, ay) = Way(key, i, j);
        var (bx, by) = Way(key, i + 1, j);
        var (cx, cy) = Way(key, i, j + 1);
        var (dx, dy) = Way(key, i + 1, j + 1);
        double a = ax * u + ay * v, b = bx * (u - 1) + by * v, c = cx * u + cy * (v - 1), d = dx * (u - 1) + dy * (v - 1);
        double s = u * u * u * (u * (u * 6 - 15) + 10), t = v * v * v * (v * (v * 6 - 15) + 10);
        double ds = 30 * u * u * (u - 1) * (u - 1), dt = 30 * v * v * (v - 1) * (v - 1);
        double Mix(double p, double q, double r, double w) => (p * (1 - s) + q * s) * (1 - t) + (r * (1 - s) + w * s) * t;
        return (Mix(a, b, c, d), Mix(ax, bx, cx, dx) + ds * ((b - a) * (1 - t) + (d - c) * t), Mix(ay, by, cy, dy) + dt * ((c - a) * (1 - s) + (d - b) * s));
    }

    private static (double X, double Y) Way(uint key, uint i, uint j)
    {
        const double d = 0.7071067811865476;
        return (Noise.Mix(unchecked(Noise.Mix(key ^ i) + j)) & 7) switch
        {
            0 => (1, 0), 1 => (-1, 0), 2 => (0, 1), 3 => (0, -1), 4 => (d, d), 5 => (d, -d), 6 => (-d, d), _ => (-d, -d)
        };
    }
}
