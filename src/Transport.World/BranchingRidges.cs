using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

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
    // A part of the map that is asked for at once gets no branches narrower than this share of it, because they could not be seen.
    private const int Most = 200;
    // Places that lie close together share a block, which is so many times as wide as its narrowest branches. So many of the last ones are kept.
    private const int Wide = 48, Kept = 120;
    private readonly record struct Key(int Shown, double Scale, long X, long Y);
    private sealed class Entry(Func<Block> make)
    {
        public readonly Lazy<Block> Block = new(make);
        public long Used;
    }
    private readonly ConcurrentDictionary<Key, Entry> blocks = new();
    private long uses;

    public double At(double x, double y, double finest, double fine, double strength) => All([x], [y], finest, fine, strength)[0];

    public double[] All(double[] x, double[] y, double finest, double fine, double strength)
    {
        if (x.Length == 0) return [];
        finest = Math.Max(finest, Math.Max(x.Max() - x.Min(), y.Max() - y.Min()) / Most);
        var all = Land(x, y, finest);
        if (!Stronger(finest, fine, strength)) return all;
        var coarse = Land(x, y, fine);
        for (int k = 0; k < all.Length; k++) all[k] = coarse[k] + (all[k] - coarse[k]) * strength;
        return all;
    }

    private double[] Land(double[] x, double[] y, double finest)
    {
        // Main ridges closer together could not be seen.
        double scale = Math.Max(shape.Scale, finest / 2);
        int shown = 1;
        while (shown < shape.Levels && scale * Math.Pow(FoldedRidges.Finer, -shown) >= finest) shown++;
        // Everything in a block is in scales and counted from its corner.
        double wide = Wide * Math.Pow(FoldedRidges.Finer, 1 - shown);
        var found = new double[x.Length];
        Key last = default;
        Block? block = null;
        for (int k = 0; k < found.Length; k++)
        {
            double a = x[k] / scale, b = y[k] / scale;
            var key = new Key(shown, scale, (long)Math.Floor(a / wide), (long)Math.Floor(b / wide));
            if (block == null || key != last) (last, block) = (key, Find(key, wide));
            found[k] = block.At(a - key.X * wide, b - key.Y * wide);
        }
        return found;
    }

    private Block Find(Key key, double wide)
    {
        var entry = blocks.GetOrAdd(key, k => new(() => new(new Lines(shape, k.X * wide, k.Y * wide, wide, k.Shown), wide, shape.Side)));
        entry.Used = Interlocked.Increment(ref uses);
        var block = entry.Block.Value;
        if (blocks.Count > Kept)
            foreach (var (old, _) in blocks.ToArray().OrderBy(b => b.Value.Used).Take(Kept / 8)) blocks.TryRemove(old, out _);
        return block;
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
        private readonly double left, low, wide, side, shortest;
        private readonly double[] pathX = new double[65], pathY = new double[65];
        private Piece[] pieces = new Piece[4096];
        private int count;

        public ReadOnlySpan<Piece> Pieces => pieces.AsSpan(0, count);

        public Lines(FoldedShape shape, double left, double low, double wide, int shown)
        {
            (this.shape, side) = (shape, shape.Side);
            (this.left, this.low, this.wide) = (left, low, wide);
            // Pieces of lines that are much shorter than the narrowest branches would not show. If nothing finer exists, they are shorter still.
            shortest = Math.Pow(FoldedRidges.Finer, 1 - shown) / (shown < shape.Levels ? 4 : 64);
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
            int right = (int)Math.Ceiling(left + wide + halo), up = (int)Math.Ceiling(low + wide + halo);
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
                (firstY, lastY) = ((int)Math.Floor((all.low - halo) / s), (int)Math.Ceiling((all.low + all.wide + halo) / s));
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

    // The land of a block. Which pieces can make it is narrowed down in halves, until a part is one of some squares. Land never changes faster than
    // Bound says, so a piece that is too low in the middle of a part is too low everywhere in it. Ceiling is the highest that a piece reaches in a
    // part. What is left gives the exact land.
    private sealed class Block
    {
        // So many squares lie along a side.
        private const int Squares = 10;
        private readonly Piece[] pieces;
        private readonly double side, wide;
        private readonly int[][] lists = new int[Squares * Squares][];
        // Made when somebody asks for a place in them. Two workers may make the same one at once, which does no harm.
        private readonly Patch?[] patches = new Patch?[Squares * Squares];

        public Block(Lines lines, double across, double side)
        {
            (this.side, wide) = (side, across / Squares);
            new Narrowing(this, lines.Pieces).Part(0, 0, Squares, Squares);
            // Only pieces that some square needs stay.
            int[] place = new int[lines.Pieces.Length];
            var used = new List<Piece>();
            foreach (int[] list in lists)
                for (int k = 0; k < list.Length; k++)
                {
                    if (place[list[k]] == 0)
                    {
                        used.Add(lines.Pieces[list[k]]);
                        place[list[k]] = used.Count;
                    }
                    list[k] = place[list[k]] - 1;
                }
            pieces = [.. used];
        }

        public double At(double x, double y)
        {
            int a = Math.Clamp((int)(x / wide), 0, Squares - 1), b = Math.Clamp((int)(y / wide), 0, Squares - 1), at = b * Squares + a;
            double middleX = (a + 0.5) * wide, middleY = (b + 0.5) * wide;
            var patch = Volatile.Read(ref patches[at]);
            if (patch == null) Volatile.Write(ref patches[at], patch = new(pieces, lists[at], side, middleX, middleY, wide));
            return patch.At((float)(x - middleX), (float)(y - middleY));
        }

        private ref struct Narrowing
        {
            private readonly Block block;
            private readonly ReadOnlySpan<Piece> pieces;
            private (int Piece, double Ceiling)[] work;

            public Narrowing(Block block, ReadOnlySpan<Piece> pieces)
            {
                (this.block, work) = (block, new (int, double)[pieces.Length * 3 + 64]);
                this.pieces = pieces;
                for (int i = 0; i < pieces.Length; i++) work[i] = (i, double.MaxValue);
            }

            public void Part(int a, int b, int across, int deep) => Part(a, b, across, deep, 0, pieces.Length);

            private void Part(int a, int b, int across, int deep, int start, int end)
            {
                double wide = block.wide;
                int last = Narrow((a + across / 2.0) * wide, (b + deep / 2.0) * wide,
                    Math.Sqrt((double)across * across + deep * deep) / 2 * wide * 1.0001, start, end);
                if (across * deep == 1)
                {
                    int[] list = block.lists[b * Squares + a] = new int[last - end];
                    for (int k = 0; k < list.Length; k++) list[k] = work[end + k].Piece;
                }
                else if (across > deep)
                {
                    int m = across / 2;
                    Part(a, b, m, deep, end, last);
                    Part(a + m, b, across - m, deep, end, last);
                }
                else
                {
                    int m = deep / 2;
                    Part(a, b, across, m, end, last);
                    Part(a, b + m, across, deep - m, end, last);
                }
            }

            // Writes the pieces from start to end that can count within far of a place behind end. Gives the end of them.
            private int Narrow(double x, double y, double far, int start, int end)
            {
                if (work.Length < end * 2 - start) Array.Resize(ref work, end * 3);
                int stop = end;
                double least = 0;
                for (int k = start; k < end; k++)
                {
                    if (work[k].Ceiling <= least) continue;
                    int i = work[k].Piece;
                    double land = pieces[i].Land(x, y, block.side), change = Bound(pieces[i], block.side) * far;
                    if (land + change <= least) continue;
                    least = Math.Max(least, land - change);
                    work[stop++] = (i, land + change);
                }
                int last = end;
                for (int k = end; k < stop; k++) if (work[k].Ceiling > least) work[last++] = work[k];
                return last;
            }
        }
    }

    // How fast the land of a piece can change at most.
    private static double Bound(in Piece piece, double side)
    {
        double along = piece.Rise * piece.Rise / piece.Square, round = 1 + 3 * side * piece.Wide;
        return Math.Sqrt(side * side + along * round * round);
    }

    // A square of a block with the pieces that count in it, eight in a group, which are worked out at once. It is divided into cells. Each knows the
    // groups that count there, with the highest that they reach first. Numbers are counted from the middle, so that short ones are exact enough.
    private sealed class Patch
    {
        private const int Cells = 8, Numbers = 8;
        private readonly Vector256<float>[] groups;
        private readonly int[] ends = new int[Cells * Cells + 1];
        private readonly (int Group, float Ceiling)[] counting;
        private readonly float side, half, cell;

        public Patch(Piece[] pieces, int[] list, double side, double x, double y, double wide)
        {
            (this.side, half, cell) = ((float)side, (float)(wide / 2), (float)(wide / Cells));
            int count = (list.Length + 7) / 8;
            groups = new Vector256<float>[count * Numbers];
            var bounds = new Vector256<float>[count];
            Span<float> numbers = stackalloc float[Numbers * 8], bound = stackalloc float[8];
            for (int g = 0; g < count; g++)
            {
                for (int k = 0; k < 8; k++)
                {
                    // The last group is filled up with its last piece.
                    ref readonly var p = ref pieces[list[Math.Min(g * 8 + k, list.Length - 1)]];
                    (numbers[k], numbers[8 + k], numbers[16 + k], numbers[24 + k]) = ((float)(p.X - x), (float)(p.Y - y), (float)p.AlongX, (float)p.AlongY);
                    (numbers[32 + k], numbers[40 + k], numbers[48 + k], numbers[56 + k]) = ((float)p.High, (float)p.Rise, (float)(1 / p.Square), (float)p.Wide);
                    bound[k] = (float)Bound(p, side);
                }
                for (int n = 0; n < Numbers; n++) groups[g * Numbers + n] = Vector256.Create<float>(numbers[(n * 8)..]);
                bounds[g] = Vector256.Create<float>(bound);
            }
            var found = new List<(int, float)>(count * 8);
            var ceilings = new float[count];
            float far = cell * 0.7072f;
            for (int c = 0; c < Cells * Cells; c++)
            {
                float middleX = (c % Cells + 0.5f) * cell - half, middleY = (c / Cells + 0.5f) * cell - half, least = 0;
                for (int g = 0; g < count; g++)
                {
                    Vector256<float> land = Land(g, middleX, middleY), change = bounds[g] * far;
                    least = Math.Max(least, Highest(land - change));
                    ceilings[g] = Highest(land + change);
                }
                for (int g = 0; g < count; g++) if (ceilings[g] > least) found.Add((g, ceilings[g]));
                ends[c + 1] = found.Count;
                CollectionsMarshal.AsSpan(found)[ends[c]..].Sort((p, q) => q.Item2.CompareTo(p.Item2));
            }
            counting = [.. found];
        }

        public double At(float x, float y)
        {
            int at = Math.Clamp((int)((y + half) / cell), 0, Cells - 1) * Cells + Math.Clamp((int)((x + half) / cell), 0, Cells - 1);
            float best = 0;
            for (int k = ends[at]; k < ends[at + 1] && counting[k].Ceiling > best; k++) best = Math.Max(best, Highest(Land(counting[k].Group, x, y)));
            return best;
        }

        // As Piece.Land.
        private Vector256<float> Land(int group, float x, float y)
        {
            var n = groups.AsSpan(group * Numbers, Numbers);
            Vector256<float> a = Vector256.Create(x) - n[0], b = Vector256.Create(y) - n[1],
                t = Vector256.Min(Vector256<float>.One, Vector256.Max(Vector256<float>.Zero, (a * n[2] + b * n[3]) * n[6])), h = n[4] + n[5] * t,
                w = n[7] * h * h * h;
            a -= n[2] * t;
            b -= n[3] * t;
            return h - (Vector256.Sqrt(a * a + b * b + w * w) - w) * side;
        }

        private static float Highest(Vector256<float> v)
        {
            var half = Vector128.Max(v.GetLower(), v.GetUpper());
            half = Vector128.Max(half, Vector128.Shuffle(half, Vector128.Create(2, 3, 0, 1)));
            return Math.Max(half[0], half[1]);
        }
    }
}
