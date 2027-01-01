using System.Text.Json;

namespace Transport.World;

// Noise that was put together in the noise node lab, tools/noise-lab. It reads the file that the lab saves and gives its value at any place in
// metres. tools/noise-lab/FORMAT.md describes the file. Only the detail lab uses it, and no game does.
//
// The formulas must stay the same as in the lab, or the land would not look like the picture there. The lab rounds to 32 bits between nodes, so
// the last digits differ. Turned grids and powers use sines and Math.Pow, which may differ in the last digit between machines. Rules of the game
// need an answer to that before they read it.
public sealed class NoiseGraph
{
    public const string Format = "noise-graph";
    public const int Version = 1;
    private const int MostNodes = 300, MostOctaves = 10;
    // Where the noise that bends another one is read for the second direction, in metres from the first.
    private const double AsideX = 71317, AsideY = -43891;

    // Which octaves of a noise count. Those narrower than Finest metres are left out, for corners that stand too far apart to show them. Those
    // narrower than Fine metres are Strength times as strong.
    private readonly record struct Grain(double Finest, double Fine, double Strength)
    {
        public static readonly Grain All = new(0, 0, 1);
    }

    private abstract record Node
    {
        public abstract double At(double x, double y, Grain grain);
    }

    private readonly Node? final;

    public string Name { get; }

    private NoiseGraph(string name, Node? final) => (Name, this.final) = (name, final);

    public double At(double x, double y) => final?.At(x, y, Grain.All) ?? 0;

    // The same for corners that can show nothing narrower than so many metres. Octaves that are left out count with their mean, so that the land
    // neither rises nor sinks. Those narrower than fine metres are made stronger or weaker.
    public double At(double x, double y, double finest, double fine, double strength) => final?.At(x, y, new(finest, fine, strength)) ?? 0;

    // Throws InvalidDataException if the text is no noise that this version can read.
    public static NoiseGraph Read(string text)
    {
        try
        {
            using var file = JsonDocument.Parse(text);
            var root = file.RootElement;
            if (root.GetProperty("format").GetString() != Format) throw new InvalidDataException("This is not a file of the noise node lab.");
            if (root.GetProperty("version").GetInt32() != Version) throw new InvalidDataException("This noise was saved by another version of the lab.");
            var nodes = root.GetProperty("nodes").EnumerateArray().ToDictionary(n => n.GetProperty("id").GetInt32());
            if (nodes.Count > MostNodes) throw new InvalidDataException($"A noise can have up to {MostNodes} nodes.");
            var last = nodes.Values.Single(n => n.GetProperty("type").GetString() == "out");
            return new(root.GetProperty("name").GetString() ?? "", new Reader(nodes).Input(last, 0));
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or ArgumentException)
        {
            throw new InvalidDataException("This noise cannot be read. " + e.Message, e);
        }
    }

    // Builds only the nodes that lead to the final noise.
    private sealed class Reader(Dictionary<int, JsonElement> nodes)
    {
        private readonly Dictionary<int, Node> made = [];
        private readonly HashSet<int> open = [];

        public Node? Input(JsonElement node, int index)
        {
            var id = node.GetProperty("in")[index];
            return id.ValueKind == JsonValueKind.Null ? null : Make(id.GetInt32());
        }

        private Node Make(int id)
        {
            if (made.TryGetValue(id, out var known)) return known;
            if (!open.Add(id)) throw new InvalidDataException("The wires of this noise lead in a circle.");
            var node = nodes[id];
            var built = Build(node, node.GetProperty("p"));
            return made[id] = Users(id) > 1 ? new Shared(built) : built;
        }

        private int Users(int id) => nodes.Values.Sum(n =>
            n.GetProperty("in").EnumerateArray().Count(w => w.ValueKind != JsonValueKind.Null && w.GetInt32() == id));

        private Node Build(JsonElement node, JsonElement p)
        {
            double Number(string name) => p.GetProperty(name).GetDouble();
            string Text(string name) => p.GetProperty(name).GetString() ?? "";
            switch (node.GetProperty("type").GetString())
            {
                case "noise":
                    return Source.Of(Text("kind"), p.GetProperty("seed").GetUInt32(), Math.Clamp(p.GetProperty("octaves").GetInt32(), 1, MostOctaves),
                        new(Number("scale"), Number("persistence"), Number("lacunarity"), Number("ox"), Number("oy")));
                // Only colors for the lab. The heights pass.
                case "tint":
                    return new Changed(Input(node, 0), v => v);
                case "one" when Text("how") == "norm":
                    return new Normal(Input(node, 0));
                case "one" when Text("how") == "share":
                    return new Lowest(Input(node, 0), Number("by"));
                case "one":
                    return new Changed(Input(node, 0), Change(Text("how"), Number("by"), p.TryGetProperty("to", out var to) ? to.GetDouble() : 0));
                case "two":
                    var (a, b) = (Input(node, 0), Input(node, 1));
                    return a == null || b == null ? new Changed(a ?? b, v => v) : new Joined(a, b, Join(Text("how")), Number("amount"));
                case "bend":
                    return new Bent(Input(node, 0), Input(node, 1), Number("far"));
                default:
                    throw new InvalidDataException("This noise has an unknown type of node.");
            }
        }
    }

    private static Func<double, double> Change(string how, double by, double to) => how switch
    {
        "abs" => Math.Abs,
        "invert" => v => -v,
        "times" => v => v * by,
        "plus" => v => v + by,
        // Keeps the sign, so that values below 0 have powers too.
        "power" => v => Math.Sign(v) * Math.Pow(Math.Abs(v), by),
        "cut" => v => v < by ? to : v,
        "step" => v => by == to ? v >= by ? 1 : 0 : Math.Clamp((v - by) / (to - by), 0, 1) is var t ? t * t * (3 - 2 * t) : 0,
        "root" => v => Math.Sign(v) * Math.Sqrt(Math.Abs(v)),
        "sine" => v => Math.Sin(2 * Math.PI * v * by),
        "cosine" => v => Math.Cos(2 * Math.PI * v * by),
        "tangent" => v => Math.Tan(2 * Math.PI * v * by),
        "asin" => v => Math.Asin(Math.Clamp(v, -1, 1)) * 2 / Math.PI,
        "atan" => v => Math.Atan(v * by) * 2 / Math.PI,
        "exp" => v => Math.Exp(v * by),
        "over" => v => by / v,
        "floor" => v => Math.Floor(v / by) * by,
        "rest" => v => v - Math.Floor(v / by) * by,
        _ => throw new InvalidDataException($"This noise has an unknown operation, {how}.")
    };

    private static Func<double, double, double> Join(string how) => how switch
    {
        "add" => (a, b) => a + b,
        "sub" => (a, b) => a - b,
        "mul" => (a, b) => a * b,
        "max" => Math.Max,
        "min" => Math.Min,
        "diff" => (a, b) => Math.Abs(a - b),
        "mix" => (_, b) => b,
        "div" => (a, b) => a / b,
        "pow" => (a, b) => Math.Sign(a) * Math.Pow(Math.Abs(a), b),
        "rest" => (a, b) => a - Math.Floor(a / b) * b,
        "hypot" => (a, b) => Math.Sqrt(a * a + b * b),
        "angle" => (a, b) => Math.Atan2(b, a) / (2 * Math.PI),
        _ => throw new InvalidDataException($"This noise has an unknown way to combine, {how}.")
    };

    // Dividing by 0 and numbers too large for the lab give 0.
    private static double Safe(double v) => Math.Abs(v) < 3e38 ? v : 0;

    // A node that several others read, usually at the same place one after the other. Every thread keeps its last answer.
    private sealed record Shared(Node From) : Node
    {
        private sealed class Last
        {
            public double X = double.NaN, Y, Value;
            public Grain Grain;
        }

        private readonly ThreadLocal<Last> last = new(() => new());

        public override double At(double x, double y, Grain grain)
        {
            var kept = last.Value!;
            if (kept.X == x && kept.Y == y && kept.Grain == grain) return kept.Value;
            double value = From.At(x, y, grain);
            (kept.X, kept.Y, kept.Grain, kept.Value) = (x, y, grain, value);
            return value;
        }
    }

    private sealed record Changed(Node? From, Func<double, double> How) : Node
    {
        public override double At(double x, double y, Grain grain) => From == null ? 0 : Safe(How(From.At(x, y, grain)));
    }

    // The lowest value of the map of the lab becomes 0 and its highest 1. Places outside of that map can be lower or higher and are cut off.
    private sealed record Normal(Node? From) : Node
    {
        private const int Side = 256;
        private const double Wide = 8192;
        private readonly Lazy<(double Low, double High)> ends = new(() => Measure(From));

        public override double At(double x, double y, Grain grain)
        {
            if (From == null) return 0;
            var (low, high) = ends.Value;
            return high > low ? Safe(Math.Clamp((From.At(x, y, grain) - low) / (high - low), 0, 1)) : 0;
        }

        private static (double, double) Measure(Node? from)
        {
            double low = double.PositiveInfinity, high = double.NegativeInfinity;
            for (var row = 0; row < Side; row++)
                for (var column = 0; column < Side; column++)
                {
                    var value = from?.At(((column + .5) / Side - .5) * Wide, ((row + .5) / Side - .5) * Wide, Grain.All) ?? 0;
                    low = Math.Min(low, value);
                    high = Math.Max(high, value);
                }
            return (low, high);
        }
    }

    // The lowest part of the map becomes 0, and the rest is as high as it lies above that. The map is the one of the lab, so places outside of it
    // use the same level.
    private sealed record Lowest(Node? From, double Percent) : Node
    {
        private const int Side = 128;
        private const double Wide = 8192;
        private readonly Lazy<double> level = new(() => Measure(From, Percent));

        private static double Measure(Node? from, double percent)
        {
            if (from == null) return 0;
            var all = new double[Side * Side];
            for (int k = 0; k < all.Length; k++) all[k] = from.At(((k % Side + 0.5) / Side - 0.5) * Wide, ((k / Side + 0.5) / Side - 0.5) * Wide, Grain.All);
            Array.Sort(all);
            double at = Math.Clamp(percent / 100, 0, 1) * (all.Length - 1);
            int i = (int)at;
            return all[i] + (all[Math.Min(i + 1, all.Length - 1)] - all[i]) * (at - i);
        }

        public override double At(double x, double y, Grain grain) => From == null ? 0 : Math.Max(0, From.At(x, y, grain) - level.Value);
    }

    private sealed record Joined(Node A, Node B, Func<double, double, double> How, double Amount) : Node
    {
        public override double At(double x, double y, Grain grain)
        {
            double a = A.At(x, y, grain);
            return Safe(a + (How(a, B.At(x, y, grain)) - a) * Amount);
        }
    }

    private sealed record Bent(Node? From, Node? By, double Far) : Node
    {
        public override double At(double x, double y, Grain grain)
        {
            if (From == null) return 0;
            return By == null ? From.At(x, y, grain)
                : From.At(x + By.At(x, y, grain) * Far, y + By.At(x + AsideX, y + AsideY, grain) * Far, grain);
        }
    }

    private readonly record struct Settings(double Scale, double Persistence, double Lacunarity, double MovedX, double MovedY);

    // Mean is the mean of one octave.
    private sealed record Source(Func<int, double, double, double> One, double Mean, int Octaves, Settings Set) : Node
    {
        public static Node Of(string kind, uint seed, int octaves, Settings set)
        {
            var keys = Enumerable.Range(0, octaves).Select(o => Noise.Mix(unchecked(seed + (uint)o * 0x9E3779B9))).ToArray();
            if (kind == "today") return new Today(new DetailLand(seed), set);
            return new Source(kind switch
            {
                "perlin" => (o, x, y) => Turned(keys[o], o, x, y),
                "simplex" => (o, x, y) => Simplex(keys[o], x, y),
                "value" => (o, x, y) => Value(keys[o], x, y),
                "cells" => (o, x, y) => Cells(keys[o], x, y).Near,
                "edges" => (o, x, y) => Cells(keys[o], x, y) is var (near, second) ? second - near : 0,
                _ => throw new InvalidDataException($"This noise has an unknown kind, {kind}.")
            }, kind switch { "cells" => 0.414, "edges" => 0.286, _ => 0 }, octaves, set);
        }

        public override double At(double x, double y, Grain grain)
        {
            double sum = 0, high = 1, wide = Set.Scale;
            (x, y) = (x + Set.MovedX, y + Set.MovedY);
            for (int o = 0; o < Octaves; o++)
            {
                double value = wide < grain.Finest ? Mean : One(o, x / wide, y / wide);
                sum += (wide < grain.Fine ? Mean + (value - Mean) * grain.Strength : value) * high;
                high *= Set.Persistence;
                wide /= Set.Lacunarity;
            }
            return sum;
        }
    }

    // The land of the detail lab. 1 is 1,000 m high.
    private sealed record Today(DetailLand Land, Settings Set) : Node
    {
        public override double At(double x, double y, Grain grain) => Land.Height(x + Set.MovedX, y + Set.MovedY, DetailLand.Rules) / 1000;
    }

    // Every octave has its grid turned and moved, as in DetailLand.
    private static double Turned(uint key, int octave, double x, double y)
    {
        var (sin, cos) = Math.SinCos(octave * 0.7 + 0.3);
        return Noise.Smooth(key, x * cos - y * sin + (key & 0xff) / 256.0, x * sin + y * cos + (key >> 8 & 0xff) / 256.0);
    }

    private static uint Corner(uint key, double i, double j) => Noise.Mix(unchecked(Noise.Mix(key ^ (uint)(long)i) + (uint)(long)j));

    private static double Simplex(uint key, double x, double y)
    {
        const double skew = 0.3660254037844386, back = 0.21132486540518713, d = 0.7071067811865476;
        double s = (x + y) * skew, i = Math.Floor(x + s), j = Math.Floor(y + s), t = (i + j) * back, u = x - i + t, v = y - j + t;
        double Part(int p, int q, double moved)
        {
            double dx = u - p + moved, dy = v - q + moved, near = 0.5 - dx * dx - dy * dy;
            if (near <= 0) return 0;
            double slope = (Corner(key, i + p, j + q) & 7) switch
            {
                0 => dx, 1 => -dx, 2 => dy, 3 => -dy, 4 => (dx + dy) * d, 5 => (dx - dy) * d, 6 => (dy - dx) * d, _ => -(dx + dy) * d
            };
            return near * near * near * near * slope;
        }
        int right = u > v ? 1 : 0;
        return 70 * (Part(0, 0, 0) + Part(right, 1 - right, back) + Part(1, 1, 2 * back));
    }

    private static double Value(uint key, double x, double y)
    {
        double i = Math.Floor(x), j = Math.Floor(y), s = Ease(x - i), t = Ease(y - j);
        double At(int a, int b) => Corner(key, i + a, j + b) / 2147483648.0 - 1;
        return (At(0, 0) * (1 - s) + At(1, 0) * s) * (1 - t) + (At(0, 1) * (1 - s) + At(1, 1) * s) * t;
    }

    private static double Ease(double t) => t * t * t * (t * (t * 6 - 15) + 10);

    // The cells around one, the closest first, so that most of the others need no look.
    private static readonly (int A, int B)[] around =
        [.. Enumerable.Range(0, 25).Select(k => (A: k % 5 - 2, B: k / 5 - 2)).OrderBy(c => c.A * c.A + c.B * c.B)];

    // How far the nearest and the second nearest point are. Every cell has one point, at least a tenth of its width from its border.
    private static (double Near, double Second) Cells(uint key, double x, double y)
    {
        double i = Math.Floor(x), j = Math.Floor(y), near = 9, second = 9;
        double u = x - i, v = y - j;
        foreach (var (a, b) in around)
        {
            double besideX = Math.Max(0, Math.Max(a + 0.1 - u, u - a - 0.9)), besideY = Math.Max(0, Math.Max(b + 0.1 - v, v - b - 0.9));
            if (besideX * besideX + besideY * besideY > second) continue;
            uint own = Corner(key, i + a, j + b);
            double dx = u - a - 0.1 - 0.8 * (own & 0xffff) / 65535, dy = v - b - 0.1 - 0.8 * (own >> 16) / 65535, far = dx * dx + dy * dy;
            if (far < near) (near, second) = (far, near);
            else if (far < second) second = far;
        }
        return (Math.Sqrt(near), Math.Sqrt(second));
    }
}
