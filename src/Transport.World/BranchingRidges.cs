namespace Transport.World;

// Ridges that branch, and branches that branch again. Main lines join the points of a wide, uneven grid and stay high. Every point of each finer
// grid looks for the line that makes the highest land where it stands, and sends a branch from there, which gets lower with its length. Land falls
// to both sides of all lines, and the highest counts. All numbers come from the seed and the place of a point, so any part of the map can be worked
// out alone and fits the next one. 1 is the highest main ridge.
//
// The same lines are in tools/noise-lab/index.html. The lab draws the land between them with a quick guess, and here it is exact.
public sealed class BranchingRidges(FoldedShape shape)
{
    // So many points away, in the grid of a level, there can be parents.
    private const int Reach = 3;
    // A piece must be so much higher than another to count as the higher one. Two that meet are equally high around that place, and then
    // rounding, which differs between parts of the map, would choose.
    private const double Equal = 1e-9;
    // No branch is longer, and winding takes it a little further. The land of a line can be seen so far away. Traces of it that are a few decimetres
    // high reach further, which clients must hide where tiles meet.
    private const int Longest = 3, Seen = 3;
    private const double Winding = 1.2;
    // A part of the map gets no branches narrower than this share of it, because that would take all memory.
    private const int Most = 200;
    // Single places are worked out from the lines of a square that is so many metres wide, which are kept for the next ones.
    private const double Patch = 100;
    private const int Kept = 4;
    private readonly record struct Spot(long X, long Y, double Finest);
    private volatile (Spot Spot, Lines Lines)[] kept = [];

    public double At(double x, double y, double finest, double fine, double strength)
    {
        double all = At(x, y, finest), low = Stronger(finest, fine, strength) ? At(x, y, fine) : all;
        return low + (all - low) * strength;
    }

    private double At(double x, double y, double finest)
    {
        var spot = new Spot((long)Math.Floor(x / Patch), (long)Math.Floor(y / Patch), finest);
        var known = Array.Find(kept, k => k.Spot == spot).Lines;
        if (known == null)
        {
            known = new(shape, spot.X * Patch, spot.Y * Patch, Patch, Patch, finest);
            kept = [(spot, known), .. kept.Take(Kept - 1)];
        }
        return known.At(x, y);
    }

    public double[] All(double[] x, double[] y, double finest, double fine, double strength)
    {
        if (x.Length == 0) return [];
        double left = x.Min(), low = y.Min(), wide = x.Max() - left, deep = y.Max() - low;
        var all = Land(finest);
        if (!Stronger(finest, fine, strength)) return all;
        var coarse = Land(fine);
        for (int k = 0; k < all.Length; k++) all[k] = coarse[k] + (all[k] - coarse[k]) * strength;
        return all;

        double[] Land(double to) => new Lines(shape, left, low, wide, deep, to).All(x, y);
    }

    // Branches narrower than fine can be stronger or weaker. The land without them is needed then.
    private static bool Stronger(double finest, double fine, double strength) => strength != 1 && finest < fine;

    // A piece of a line: where it starts and where it leads, its height there and how that changes, the square of its length and how round it is.
    private readonly record struct Piece(double X, double Y, double AlongX, double AlongY, double High, double Rise, double Square, double Wide)
    {
        public double Nearest(double x, double y) => Math.Clamp(((x - X) * AlongX + (y - Y) * AlongY) / Square, 0, 1);

        // How high the land is that it makes at a place. Wide floors and round crests belong to high lines.
        public double Land(double x, double y, double side)
        {
            double t = Nearest(x, y), a = x - X - AlongX * t, b = y - Y - AlongY * t, h = High + Rise * t, w = Wide * h * h * h;
            return h - side * (Math.Sqrt(a * a + b * b + w * w) - w);
        }
    }

    // All lines that can matter in a part of the map. Everything is in scales and counted from a corner of that part.
    private sealed class Lines
    {
        private readonly FoldedShape shape;
        private readonly double scale, left, low, wide, deep, side, shortest;
        private readonly double[] pathX = new double[65], pathY = new double[65];
        private Piece[] pieces = new Piece[4096];
        private int count;

        public Lines(FoldedShape shape, double left, double low, double wide, double deep, double finest)
        {
            finest = Math.Max(finest, Math.Max(wide, deep) / Most);
            (this.shape, side) = (shape, shape.Side);
            // Main ridges closer together could not be seen.
            scale = Math.Max(shape.Scale, finest / 2);
            (this.left, this.low, this.wide, this.deep, shortest) = (left / scale, low / scale, wide / scale, deep / scale, finest / 4 / scale);
            int shown = 1;
            while (shown < shape.Levels && scale * Math.Pow(FoldedRidges.Finer, -shown) >= finest) shown++;
            // Parents can lie outside, and theirs even further.
            var halo = new double[shown];
            double all = 0;
            for (int l = shown - 1; l >= 0; l--)
            {
                double s = Math.Pow(FoldedRidges.Finer, -l);
                halo[l] = all + (Longest * Winding + (l == shown - 1 ? Seen : 0)) * s;
                all = halo[l] + (Reach + 0.5) * s;
            }
            Main(Math.Max(halo[0], 1 / side) + 1.5);
            for (int l = 1; l < shown; l++) new Level(this, l, halo[l]).Grow();
        }

        private (double X, double Y, uint Random) Point(uint key, int i, int j, double s)
        {
            uint h = Noise.Mix(unchecked(Noise.Mix(key ^ (uint)i) + (uint)j));
            return ((i + 0.1 + 0.8 * (h & 65535) / 65535) * s - left, (j + 0.1 + 0.8 * (h >> 16) / 65535) * s - low, Noise.Mix(h));
        }

        // Every point of the widest grid is joined to the highest one around it. That one is joined to the next, and so on until a summit.
        private void Main(double halo)
        {
            uint key = Noise.Mix(shape.Seed);
            int right = (int)Math.Ceiling(left + wide + halo), up = (int)Math.Ceiling(low + deep + halo);
            for (int j = (int)Math.Floor(low - halo); j <= up; j++)
                for (int i = (int)Math.Floor(left - halo); i <= right; i++)
                {
                    if (Above(i, j) is not { } q) continue;
                    var (own, top) = (Point(key, i, j, 1), Point(key, q.I, q.J, 1));
                    Draw(top.X, top.Y, own.X, own.Y, Height(top.Random), Height(own.Random), own.Random, 6, shape.Round * 0.2, Way(q.I, q.J),
                        Apart(own, top));
                }

            static double Height(uint random) => 0.75 + 0.25 * random / 4294967296;

            static double Apart((double X, double Y, uint) a, (double X, double Y, uint) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

            // The highest point around another, or null for a summit.
            (int I, int J)? Above(int i, int j)
            {
                (int, int)? found = null;
                uint top = Point(key, i, j, 1).Random;
                for (int k = 0; k < 9; k++)
                    if (Point(key, i + k % 3 - 1, j + k / 3 - 1, 1).Random is var near && near > top) (top, found) = (near, (i + k % 3 - 1, j + k / 3 - 1));
                return found;
            }

            double Way(int i, int j)
            {
                double far = 0;
                while (Above(i, j) is var (a, b))
                {
                    far += Apart(Point(key, i, j, 1), Point(key, a, b, 1));
                    (i, j) = (a, b);
                }
                return far;
            }
        }

        // A line from high to low. Its middle moves aside, then the middles of both halves, and so on until the pieces are too short to show. Main ridges
        // begin so far from their summit and get so much further away. They fall quickly at first and ever less, but never to nothing.
        private void Draw(double fromX, double fromY, double toX, double toY, double from, double to, uint random, int times, double round,
            double away = 0, double further = 0, double windier = 1)
        {
            int all = 1 << times, m = 2;
            double length = Math.Sqrt((toX - fromX) * (toX - fromX) + (toY - fromY) * (toY - fromY));
            while (m < all && length / m > shortest) m *= 2;
            int skip = all / m;
            (pathX[0], pathY[0], pathX[m], pathY[m]) = (fromX, fromY, toX, toY);
            for (int q = m; q > 1; q >>= 1)
                for (int i = 0; i < m; i += q)
                {
                    double x = pathX[i + q] - pathX[i], y = pathY[i + q] - pathY[i],
                        aside = (Noise.Mix(unchecked(random + (uint)(i * skip * 512 + q * skip))) / 2147483648.0 - 1) * shape.Wind * windier;
                    (pathX[i + q / 2], pathY[i + q / 2]) =
                        ((pathX[i] + pathX[i + q]) / 2 - y * aside, (pathY[i] + pathY[i + q]) / 2 + x * aside);
                }
            if (count + m > pieces.Length) Array.Resize(ref pieces, pieces.Length * 2);
            for (int i = 0; i < m; i++)
            {
                double x = pathX[i + 1] - pathX[i], y = pathY[i + 1] - pathY[i], high = High(i), next = High(i + 1);
                pieces[count++] = new(pathX[i], pathY[i], x, y, high, next - high, Math.Max(x * x + y * y, 1e-30), round);
            }

            double High(int i) => (from + (to - from) * i / m) / (1 + shape.Summit * (away + further * i / m));
        }

        public double At(double x, double y)
        {
            (x, y) = (x / scale - left, y / scale - low);
            double best = 0;
            for (int i = 0; i < count; i++) best = Math.Max(best, pieces[i].Land(x, y, side));
            return best;
        }

        public double[] All(double[] x, double[] y) =>
            new Search(pieces.AsSpan(0, count).ToArray(), side, Array.ConvertAll(x, a => a / scale - left), Array.ConvertAll(y, b => b / scale - low)).Run();

        // The branches of one level, and all earlier pieces in squares as wide as the grid, so that only near ones are looked at.
        private sealed class Level
        {
            private readonly Lines all;
            private readonly int level, firstX, firstY, lastX, lastY, columns, rows;
            private readonly double s, cornerX, cornerY;
            private readonly int[] from, list;
            private readonly double[] high;

            public Level(Lines all, int level, double halo)
            {
                (this.all, this.level, s) = (all, level, Math.Pow(FoldedRidges.Finer, -level));
                (firstX, lastX) = ((int)Math.Floor((all.left - halo) / s), (int)Math.Ceiling((all.left + all.wide + halo) / s));
                (firstY, lastY) = ((int)Math.Floor((all.low - halo) / s), (int)Math.Ceiling((all.low + all.deep + halo) / s));
                (cornerX, cornerY) = ((firstX - Reach) * s - all.left, (firstY - Reach) * s - all.low);
                (columns, rows) = (lastX - firstX + 1 + 2 * Reach, lastY - firstY + 1 + 2 * Reach);
                (from, high) = (new int[columns * rows + 1], new double[columns * rows]);
                Array.Fill(high, -9);
                var own = new int[all.count];
                for (int i = 0; i < own.Length; i++)
                {
                    ref readonly var piece = ref all.pieces[i];
                    int a = (int)Math.Floor((piece.X + piece.AlongX / 2 - cornerX) / s), b = (int)Math.Floor((piece.Y + piece.AlongY / 2 - cornerY) / s);
                    own[i] = a < 0 || b < 0 || a >= columns || b >= rows ? -1 : b * columns + a;
                    if (own[i] < 0) continue;
                    from[own[i] + 1]++;
                    high[own[i]] = Math.Max(high[own[i]], piece.High + Math.Max(0, piece.Rise));
                }
                for (int q = 0; q < high.Length; q++) from[q + 1] += from[q];
                int[] next = [.. from];
                list = new int[from[^1]];
                for (int i = 0; i < own.Length; i++) if (own[i] >= 0) list[next[own[i]]++] = i;
            }

            public void Grow()
            {
                var shape = all.shape;
                double most = all.side * 0.95, fall = Math.Min(shape.Drop, most) * Math.Pow(shape.More, level - 1);
                uint key = Noise.Mix(unchecked(shape.Seed + (uint)level * 0x9E3779B9));
                int times = Math.Max(2, 6 - level);
                for (int j = firstY; j <= lastY; j++)
                    for (int i = firstX; i <= lastX; i++)
                    {
                        var (x, y, random) = all.Point(key, i, j, s);
                        // Chance decides whether a branch grows, how far up it leaves, how fast it falls and how much it winds.
                        uint w = Noise.Mix(random ^ 0x5bd1e995);
                        double chance = (w & 1023) / 1023.0, more = 2 * (w >> 10 & 1023) / 1023.0 - 1, r = (w >> 20 & 1023) / 1023.0;
                        if (chance < 0.25 * shape.Uneven || Parent(x, y, 1 + 0.8 * shape.Uneven * more) is not { } foot) continue;
                        double length = Math.Sqrt((x - foot.X) * (x - foot.X) + (y - foot.Y) * (y - foot.Y));
                        if (foot.High > 0 && length <= Longest * s)
                            all.Draw(foot.X, foot.Y, x, y, foot.High, foot.High - length * Math.Min(fall * Math.Pow(2, shape.Uneven * (2 * r - 1)), most),
                                random, times, shape.Round * 0.2 * s, windier: 1 + 1.4 * shape.Uneven * r);
                    }
            }

            // Where the branch to a point begins. It leaves its parent further up than straight across, so that it runs straight down the slope
            // beside it. Lean changes that angle.
            private (double X, double Y, double High)? Parent(double x, double y, double lean)
            {
                int best = Highest(x, y);
                if (best < 0) return null;
                var near = Foot(best, x, y);
                double far = Math.Sqrt((x - near.X) * (x - near.X) + (y - near.Y) * (y - near.Y));
                if (far < 0.4 * s || far > Reach * s) return null;
                var parent = all.pieces[best];
                double along = Math.Sqrt(parent.Square), back = Math.Min(1.35, -parent.Rise / along / all.side * lean) * far / along,
                    fromX = near.X - parent.AlongX * back, fromY = near.Y - parent.AlongY * back;
                int second = Highest(fromX, fromY);
                return Foot(second < 0 ? best : second, fromX, fromY);
            }

            private (double X, double Y, double High) Foot(int i, double x, double y)
            {
                ref readonly var piece = ref all.pieces[i];
                double t = piece.Nearest(x, y);
                return (piece.X + piece.AlongX * t, piece.Y + piece.AlongY * t, piece.High + piece.Rise * t);
            }

            // The piece that makes the highest land at a place, or -1. Squares further away come later and mostly lie too low.
            private int Highest(double x, double y)
            {
                int best = -1, a = (int)Math.Floor((x - cornerX) / s), b = (int)Math.Floor((y - cornerY) / s);
                double top = -1e9;
                for (int d = 0; d <= Reach; d++)
                    for (int j = -d; j <= d; j++)
                        for (int i = -d; i <= d; i += Math.Abs(j) == d ? 1 : 2 * d)
                        {
                            int u = a + i, v = b + j, q = v * columns + u;
                            if (u < 0 || v < 0 || u >= columns || v >= rows || high[q] - all.side * Math.Max(0, d - 1.3) * s <= top) continue;
                            for (int k = from[q]; k < from[q + 1]; k++)
                                if (all.pieces[list[k]].Land(x, y, all.side) is var land && land > top + Equal) (top, best) = (land, list[k]);
                        }
                return best;
            }
        }
    }

    // The land at many places. Which pieces can make it is narrowed down in halves, until a part holds only a few places. Land never changes faster than
    // Bound says, so a piece that is too low in the middle of a part is too low everywhere in it. What is left gives the exact land. Ceiling is the
    // highest that a piece reaches in a part. The best one comes first, so that most others need not be worked out at all.
    private sealed class Search
    {
        // So many places lie along a side of the smallest parts.
        private const int Leaf = 3;
        private readonly Piece[] pieces;
        private readonly double[] x, y, bound, found;
        private readonly double side, cell;
        private readonly int columns, rows;
        private readonly int[] from, list;
        private (int Piece, double Ceiling)[] work;

        public Search(Piece[] pieces, double side, double[] x, double[] y)
        {
            (this.pieces, this.side, this.x, this.y, found) = (pieces, side, x, y, new double[x.Length]);
            bound = Array.ConvertAll(pieces, p =>
            {
                double along = Math.Abs(p.Rise) / Math.Sqrt(p.Square) * (1 + 3 * side * p.Wide);
                return Math.Sqrt(side * side + along * along);
            });
            double wide = x.Max(), deep = y.Max();
            cell = Math.Max(Leaf * Math.Sqrt(wide * deep / x.Length), Math.Max(Math.Max(wide, deep) / 1000, 1e-9));
            (columns, rows) = ((int)(wide / cell) + 1, (int)(deep / cell) + 1);
            (from, list) = (new int[columns * rows + 1], new int[x.Length]);
            int[] own = new int[x.Length];
            for (int k = 0; k < own.Length; k++)
                from[(own[k] = Math.Clamp((int)(y[k] / cell), 0, rows - 1) * columns + Math.Clamp((int)(x[k] / cell), 0, columns - 1)) + 1]++;
            for (int k = 1; k < from.Length; k++) from[k] += from[k - 1];
            int[] next = [.. from];
            for (int k = 0; k < own.Length; k++) list[next[own[k]]++] = k;
            work = new (int, double)[pieces.Length * 3 + 64];
        }

        public double[] Run()
        {
            for (int i = 0; i < pieces.Length; i++) work[i] = (i, double.MaxValue);
            Part(0, 0, columns, rows, 0, pieces.Length);
            return found;
        }

        private void Part(int a, int b, int wide, int deep, int start, int end)
        {
            int last = Narrow((a + wide / 2.0) * cell, (b + deep / 2.0) * cell, Math.Sqrt((double)wide * wide + deep * deep) / 2 * cell * 1.000001, start, end);
            if (last - end < Leaf || wide * deep == 1)
            {
                // From the highest ceiling down, after the best one.
                if (last > end + 2) work.AsSpan(end + 1, last - end - 1).Sort((p, q) => q.Ceiling.CompareTo(p.Ceiling));
                for (int v = b; v < b + deep; v++)
                    for (int k = from[v * columns + a]; k < from[v * columns + a + wide]; k++) found[list[k]] = Highest(x[list[k]], y[list[k]], end, last);
            }
            else if (wide > deep)
            {
                int m = wide / 2;
                Part(a, b, m, deep, end, last);
                Part(a + m, b, wide - m, deep, end, last);
            }
            else
            {
                int m = deep / 2;
                Part(a, b, wide, m, end, last);
                Part(a, b + m, wide, deep - m, end, last);
            }
        }

        // Writes the pieces from start to end that can count within far of a place behind end, the best one first. Gives the end of them.
        private int Narrow(double x, double y, double far, int start, int end)
        {
            if (work.Length < end * 2 - start) Array.Resize(ref work, end * 3);
            int stop = end, top = -1;
            double least = 0, peak = double.MinValue;
            for (int k = start; k < end; k++)
            {
                if (work[k].Ceiling <= least) continue;
                int i = work[k].Piece;
                double land = pieces[i].Land(x, y, side), change = bound[i] * far;
                if (land + change <= least) continue;
                least = Math.Max(least, land - change);
                if (land > peak) (peak, top) = (land, stop);
                work[stop++] = (i, land + change);
            }
            int last = end;
            for (int k = end; k < stop; k++)
            {
                if (work[k].Ceiling <= least) continue;
                if (k == top) top = last;
                work[last++] = work[k];
            }
            if (top >= end && top < last) (work[top], work[end]) = (work[end], work[top]);
            return last;
        }

        private double Highest(double x, double y, int start, int end)
        {
            double best = 0;
            for (int w = start; w < end; w++)
            {
                if (work[w].Ceiling > best) best = Math.Max(best, pieces[work[w].Piece].Land(x, y, side));
                else if (w > start) break;
            }
            return best;
        }
    }
}
