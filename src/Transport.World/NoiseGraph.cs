using System.Runtime.Intrinsics;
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
    private const int MostNodes = 300, MostOctaves = 10, MostLevels = 12;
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

        // Adds what this node does to the steps and returns the one with its number. The place is read so many metres aside.
        public virtual int Tell(Telling to, int place, double asideX, double asideY) => throw new NotSupportedException();

        // The same numbers for many places at once. Nobody may change the list that comes back, because others may read it too.
        public virtual double[] All(Places at)
        {
            var all = new double[at.X.Length];
            for (int k = 0; k < all.Length; k++) all[k] = At(at.X[k], at.Y[k], at.Grain);
            return all;
        }
    }

    // A noise while it becomes a list of steps. Nodes that are read again at the same place keep their step.
    private sealed class Telling
    {
        private readonly Dictionary<(Node, int, double, double), int> told = [];
        public List<NoiseStep> Steps { get; } = [];
        public int Places { get; private set; } = 1;

        public int Add(NoiseStep step)
        {
            Steps.Add(step);
            return Steps.Count - 1;
        }

        public int Move(NoiseMoved step)
        {
            Steps.Add(step);
            return Places++;
        }

        public int Of(Node node, int place, double asideX, double asideY)
        {
            var key = (node, place, asideX, asideY);
            return told.TryGetValue(key, out int known) ? known : told[key] = node.Tell(this, place, asideX, asideY);
        }
    }

    // Places that are asked for together, with the answers of nodes that several others read.
    private sealed record Places(double[] X, double[] Y, Grain Grain)
    {
        public Dictionary<Node, double[]> Known { get; } = new(ReferenceEqualityComparer.Instance);
    }

    private readonly Node? final;

    public string Name { get; }

    private NoiseGraph(string name, Node? final) => (Name, this.final) = (name, final);

    public double At(double x, double y) => final?.At(x, y, Grain.All) ?? 0;

    // The same for corners that can show nothing narrower than so many metres. Octaves that are left out count with their mean, so that the land
    // neither rises nor sinks. Those narrower than fine metres are made stronger or weaker.
    public double At(double x, double y, double finest, double fine, double strength) => final?.At(x, y, new(finest, fine, strength)) ?? 0;

    // This noise as a list of steps, the last of which gives its number. Null if it has nodes that no step describes yet.
    public IReadOnlyList<NoiseStep>? Steps()
    {
        if (final == null) return null;
        var to = new Telling();
        try
        {
            return to.Of(final, 0, 0, 0) == to.Steps.Count - 1 ? to.Steps : null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    // The same for many places at once, and much faster if they lie close together.
    public double[] All(double[] x, double[] y, double finest, double fine, double strength) =>
        final?.All(new(x, y, new(finest, fine, strength))) ?? new double[x.Length];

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
            double Maybe(string name) => p.TryGetProperty(name, out var number) ? number.GetDouble() : 0;
            string Text(string name) => p.GetProperty(name).GetString() ?? "";
            switch (node.GetProperty("type").GetString())
            {
                case "noise" when Text("kind") is "fold" or "tree":
                    var shape = new FoldedShape(p.GetProperty("seed").GetUInt32(), Math.Clamp(p.GetProperty("levels").GetInt32(), 1, MostLevels),
                        Number("scale"), Number("wind"), Number("drop"), Number("more"), Number("side"), Number("round"),
                        Maybe("summit"), Maybe("uneven"));
                    return Text("kind") == "fold" ? new Folded(new(shape), Number("ox"), Number("oy")) : new Branching(new(shape), Number("ox"), Number("oy"));
                case "noise":
                    return Source.Of(Text("kind"), p.GetProperty("seed").GetUInt32(), Math.Clamp(p.GetProperty("octaves").GetInt32(), 1, MostOctaves),
                        new(Number("scale"), Number("persistence"), Number("lacunarity"), Number("ox"), Number("oy")), Maybe("fade"),
                        p.TryGetProperty("reach", out var reach) ? reach.GetDouble() : 0.8);
                // Only colors for the lab. The heights pass.
                case "tint":
                    return Input(node, 0) ?? new Changed(null, v => v);
                case "one" when Text("how") == "norm":
                    return new Normal(Input(node, 0));
                case "one" when Text("how") == "share":
                    return new Lowest(Input(node, 0), Number("by"));
                case "one":
                    double end = p.TryGetProperty("to", out var to) ? to.GetDouble() : 0;
                    return new Changed(Input(node, 0), Change(Text("how"), Number("by"), end), Text("how"), Number("by"), end);
                case "two":
                    var (a, b) = (Input(node, 0), Input(node, 1));
                    return a == null || b == null ? new Changed(a ?? b, v => v) : new Joined(a, b, Join(Text("how")), Number("amount"), Text("how"));
                case "grow":
                    return Grow(Input(node, 0), Input(node, 1), Number("strength"), Number("peaks"), Change("step", Number("from"), Number("to")));
                case "bend":
                    return new Bent(Input(node, 0), Input(node, 1), Number("far"), Maybe("straight"),
                        p.TryGetProperty("centered", out var centered) && centered.GetBoolean());
                default:
                    throw new InvalidDataException("This noise has an unknown type of node.");
            }
        }
    }

    // Nothing grows without a second noise.
    private static Node Grow(Node? from, Node? where, double strength, double peaks, Func<double, double> much) =>
        from == null || where == null ? new Changed(from, v => v) : new Grown(from, where, strength, peaks, much);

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

        public override int Tell(Telling to, int place, double asideX, double asideY) => to.Of(From, place, asideX, asideY);

        public override double[] All(Places at) => at.Known.TryGetValue(From, out var known) ? known : at.Known[From] = From.All(at);
    }

    private sealed record Changed(Node? From, Func<double, double> How, string Name = "", double By = 0, double To = 0) : Node
    {
        public override int Tell(Telling to, int place, double asideX, double asideY) =>
            From != null && (Name is "exp" or "atan" || Name == "step" && By != To)
                ? to.Add(new NoiseChanged(to.Of(From, place, asideX, asideY), Name, By, To)) : throw new NotSupportedException();

        public override double At(double x, double y, Grain grain) => From == null ? 0 : Safe(How(From.At(x, y, grain)));

        public override double[] All(Places at) => From == null ? new double[at.X.Length] : Array.ConvertAll(From.All(at), v => Safe(How(v)));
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
            return Share(From.At(x, y, grain));
        }

        // How high a value lies between the ends, from 0 to 1.
        public double Share(double value)
        {
            var (low, high) = ends.Value;
            return high > low ? Safe(Math.Clamp((value - low) / (high - low), 0, 1)) : 0;
        }

        // How far the ends are apart.
        public double Span => ends.Value.High - ends.Value.Low;

        public override double[] All(Places at)
        {
            var (low, high) = From == null ? default : ends.Value;
            return high > low ? Array.ConvertAll(From!.All(at), v => Safe(Math.Clamp((v - low) / (high - low), 0, 1))) : new double[at.X.Length];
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

        public override double[] All(Places at) =>
            From == null ? new double[at.X.Length] : Array.ConvertAll(From.All(at), v => Math.Max(0, v - level.Value));
    }

    private sealed record Joined(Node A, Node B, Func<double, double, double> How, double Amount, string Name) : Node
    {
        public override int Tell(Telling to, int place, double asideX, double asideY) => Name is "add" or "mul"
            ? to.Add(new NoiseJoined(to.Of(A, place, asideX, asideY), to.Of(B, place, asideX, asideY), Name, Amount)) : throw new NotSupportedException();

        public override double At(double x, double y, Grain grain)
        {
            double a = A.At(x, y, grain);
            return Safe(a + (How(a, B.At(x, y, grain)) - a) * Amount);
        }

        public override double[] All(Places at)
        {
            double[] a = A.All(at), b = B.All(at), all = new double[a.Length];
            for (int k = 0; k < all.Length; k++) all[k] = Safe(a[k] + (How(a[k], b[k]) - a[k]) * Amount);
            return all;
        }
    }

    // Lifts a noise where another one is high, its highest places the most.
    private sealed record Grown(Node From, Node Where, double Strength, double Peaks, Func<double, double> Much) : Node
    {
        private readonly Normal from = new(From), where = new(Where);

        private double Lifted(double value, double other) =>
            Safe(value + from.Span * Strength * Much(where.Share(other)) * Math.Pow(from.Share(value), Peaks));

        public override double At(double x, double y, Grain grain) => Lifted(From.At(x, y, grain), Where.At(x, y, grain));

        public override double[] All(Places at)
        {
            double[] a = From.All(at), b = Where.All(at), all = new double[a.Length];
            for (int k = 0; k < all.Length; k++) all[k] = Lifted(a[k], b[k]);
            return all;
        }
    }

    // Straight is 0, or about how many metres lines stay straight.
    private sealed record Bent(Node? From, Node? By, double Far, double Straight, bool Centered) : Node
    {
        private const int Side = 128;
        private const double Wide = 8192;
        // The mean of both directions over the map of the lab. Without it the bend would move everything one way.
        private readonly Lazy<(double Right, double Up)> mean = new(() => Centered && By != null ? (Mean(By, 0, 0), Mean(By, AsideX, AsideY)) : default);

        private static double Mean(Node by, double asideX, double asideY)
        {
            double sum = 0;
            for (int k = 0; k < Side * Side; k++)
                sum += by.At(((k % Side + 0.5) / Side - 0.5) * Wide + asideX, ((k / Side + 0.5) / Side - 0.5) * Wide + asideY, Grain.All);
            return sum / (Side * Side);
        }

        public override int Tell(Telling to, int place, double asideX, double asideY)
        {
            if (From == null || By == null || Straight > 0) throw new NotSupportedException();
            int right = to.Of(By, place, asideX, asideY), up = to.Of(By, place, asideX + AsideX, asideY + AsideY);
            return to.Of(From, to.Move(new(place, right, up, Far)), asideX - mean.Value.Right * Far, asideY - mean.Value.Up * Far);
        }

        public override double At(double x, double y, Grain grain)
        {
            if (From == null) return 0;
            if (By != null && Straight > 0) return All(new([x], [y], grain))[0];
            if (By == null) return From.At(x, y, grain);
            var (right, up) = mean.Value;
            return From.At(x + (By.At(x, y, grain) - right) * Far, y + (By.At(x + AsideX, y + AsideY, grain) - up) * Far, grain);
        }

        public override double[] All(Places at)
        {
            if (From == null || By == null) return From?.All(at) ?? new double[at.X.Length];
            var net = Straight > 0 ? new Net(at, Straight) : null;
            var own = net?.Corners ?? at;
            double[] right = By.All(own), up = By.All(new(Array.ConvertAll(own.X, x => x + AsideX), Array.ConvertAll(own.Y, y => y + AsideY), own.Grain));
            if (net != null) (right, up) = (net.Spread(right), net.Spread(up));
            double[] movedX = new double[right.Length], movedY = new double[right.Length];
            var (meanRight, meanUp) = mean.Value;
            for (int k = 0; k < right.Length; k++)
                (movedX[k], movedY[k]) = (at.X[k] + (right[k] - meanRight) * Far, at.Y[k] + (up[k] - meanUp) * Far);
            return From.All(new(movedX, movedY, at.Grain));
        }
    }

    // The corners of a net of triangles around some places, each listed once, and how much the three around a place count there. What changes evenly in
    // every triangle keeps lines straight in it.
    private sealed class Net
    {
        private static readonly double skew = (Math.Sqrt(3) - 1) / 2, back = (3 - Math.Sqrt(3)) / 6;
        private readonly (int A, int B, int C, double ShareA, double ShareB, double ShareC)[] around;

        public Places Corners { get; }

        public Net(Places at, double side)
        {
            double wide = side * Math.Sqrt(1.5);
            around = new (int, int, int, double, double, double)[at.X.Length];
            var known = new Dictionary<(double, double), int>();
            List<double> x = [], y = [];
            for (int k = 0; k < around.Length; k++)
            {
                double u = at.X[k] / wide, v = at.Y[k] / wide, s = (u + v) * skew, i = Math.Floor(u + s), j = Math.Floor(v + s), a = u + s - i, b = v + s - j;
                around[k] = (Corner(i, j), a > b ? Corner(i + 1, j) : Corner(i, j + 1), Corner(i + 1, j + 1),
                    1 - Math.Max(a, b), Math.Abs(a - b), Math.Min(a, b));
            }
            Corners = new([.. x], [.. y], at.Grain);

            int Corner(double i, double j)
            {
                if (known.TryGetValue((i, j), out int old)) return old;
                double s = (i + j) * back;
                x.Add((i - s) * wide);
                y.Add((j - s) * wide);
                return known[(i, j)] = x.Count - 1;
            }
        }

        public double[] Spread(double[] corners) =>
            Array.ConvertAll(around, t => corners[t.A] * t.ShareA + corners[t.B] * t.ShareB + corners[t.C] * t.ShareC);
    }

    private readonly record struct Settings(double Scale, double Persistence, double Lacunarity, double MovedX, double MovedY);

    // Mean is the mean of one octave.
    private sealed record Source(Func<int, double, double, double> One, uint[] Keys, string Kind, double Mean, int Octaves, Settings Set) : Node
    {
        public override int Tell(Telling to, int place, double asideX, double asideY) => Kind == "edges"
            ? to.Add(new NoiseEdges(place, asideX + Set.MovedX, asideY + Set.MovedY, Set.Scale, Set.Persistence, Set.Lacunarity, Mean, Keys))
            : throw new NotSupportedException();

        public static Node Of(string kind, uint seed, int octaves, Settings set, double fade, double reach)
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
                "corners" or "sides" => Lines(keys, kind == "sides", fade, reach),
                _ => throw new InvalidDataException($"This noise has an unknown kind, {kind}.")
            }, keys, kind, kind switch { "cells" => 0.414, "edges" => 0.286,
                "corners" => 0.094 + 0.045 * fade, "sides" => 0.2 + 0.24 * (1 - reach) * (1 - reach) + 0.09 * fade, _ => 0 }, octaves, set);
        }

        private static Func<int, double, double, double> Lines(uint[] keys, bool sides, double fade, double reach)
        {
            var lines = Array.ConvertAll(keys, key => new CellLines(key, sides, fade, reach));
            return (o, x, y) => lines[o].At(x, y);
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

        public override double[] All(Places at)
        {
            double[] sum = new double[at.X.Length], x = new double[sum.Length], y = new double[sum.Length], value = new double[sum.Length];
            double high = 1, wide = Set.Scale;
            for (int o = 0; o < Octaves; o++)
            {
                if (wide < at.Grain.Finest) Array.Fill(value, Mean);
                else
                {
                    for (int k = 0; k < x.Length; k++) (x[k], y[k]) = ((at.X[k] + Set.MovedX) / wide, (at.Y[k] + Set.MovedY) / wide);
                    if (Kind is not ("cells" or "edges") || !ManyCells(Keys[o], x, y, value, Kind == "edges"))
                        for (int k = 0; k < x.Length; k++) value[k] = One(o, x[k], y[k]);
                }
                bool fine = wide < at.Grain.Fine;
                for (int k = 0; k < sum.Length; k++) sum[k] += (fine ? Mean + (value[k] - Mean) * at.Grain.Strength : value[k]) * high;
                high *= Set.Persistence;
                wide /= Set.Lacunarity;
            }
            return sum;
        }
    }

    // Ridges whose lines branch again and again. Branches that are left out make the land a little lower.
    private sealed record Folded(FoldedRidges Ridges, double MovedX, double MovedY) : Node
    {
        public override int Tell(Telling to, int place, double asideX, double asideY) =>
            to.Add(new NoiseFolded(place, asideX + MovedX, asideY + MovedY, Ridges));

        public override double At(double x, double y, Grain grain) => Ridges.At(x + MovedX, y + MovedY, grain.Finest, grain.Fine, grain.Strength);

        public override double[] All(Places at)
        {
            var all = new double[at.X.Length];
            Ridges.All(Array.ConvertAll(at.X, x => x + MovedX), Array.ConvertAll(at.Y, y => y + MovedY), at.Grain.Finest, at.Grain.Fine,
                at.Grain.Strength, all);
            return all;
        }
    }

    // The same look, but every branch looks for the ridge that it grows from. Slower, and no step describes it yet.
    private sealed record Branching(BranchingRidges Ridges, double MovedX, double MovedY) : Node
    {
        public override double At(double x, double y, Grain grain) => Ridges.At(x + MovedX, y + MovedY, grain.Finest, grain.Fine, grain.Strength);

        public override double[] All(Places at) => Ridges.All(Array.ConvertAll(at.X, x => x + MovedX), Array.ConvertAll(at.Y, y => y + MovedY),
            at.Grain.Finest, at.Grain.Fine, at.Grain.Strength);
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

    internal static uint Corner(uint key, double i, double j) => Noise.Mix(unchecked(Noise.Mix(key ^ (uint)(long)i) + (uint)(long)j));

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

    // Cells for many places, as Cells gives them for one. Places of one tile share their cells, so the point of every cell is worked out only once.
    // False if the places lie so far apart that this would not help.
    private static bool ManyCells(uint key, double[] x, double[] y, double[] into, bool edges)
    {
        if (x.Length == 0) return true;
        double left = double.PositiveInfinity, low = left, right = double.NegativeInfinity, top = right;
        for (int k = 0; k < x.Length; k++)
            (left, right, low, top) = (Math.Min(left, x[k]), Math.Max(right, x[k]), Math.Min(low, y[k]), Math.Max(top, y[k]));
        // Two more cells on every side.
        (left, low) = (Math.Floor(left) - 2, Math.Floor(low) - 2);
        double across = Math.Floor(right) - left + 3, up = Math.Floor(top) - low + 3;
        if (!(across * up <= 2.0 * x.Length + 64)) return false;
        int row = (int)across;
        double[] pointX = new double[row * (int)up], pointY = new double[pointX.Length];
        for (int k = 0; k < pointX.Length; k++)
        {
            uint own = Corner(key, left + k % row, low + k / row);
            (pointX[k], pointY[k]) = (0.8 * (own & 0xffff) / 65535, 0.8 * (own >> 16) / 65535);
        }
        var columns = Vector256.Create(-1.0, 0, 1, 2);
        for (int k = 0; k < x.Length; k++)
        {
            double i = Math.Floor(x[k]), j = Math.Floor(y[k]), u = x[k] - i, v = y[k] - j;
            int at = (int)(j - low) * row + (int)(i - left);
            var besideX = Vector256.Create(u) - columns - Vector256.Create(0.1);
            // Three rows of four cells at once. Near and second hold the two closest of each column.
            Vector256<double> a = Far(-1), b = Far(0), c = Far(1), near = Vector256.Min(a, b), second = Vector256.Max(a, b);
            (near, second) = (Vector256.Min(near, c), Vector256.Min(second, Vector256.Max(near, c)));
            double first = 9, next = 9;
            for (int n = 0; n < 4; n++)
            {
                Take(near[n]);
                Take(second[n]);
            }
            // The cells around those are rarely close enough.
            double rest = Math.Min(Math.Min(u, v) + 1.1, 2.1 - v);
            if (rest * rest < next)
                for (int n = -2; n <= 2; n++)
                {
                    if (Math.Abs(n) == 2)
                        for (int m = -2; m <= 2; m++) Take(One(m, n));
                    else Take(One(-2, n));
                }
            into[k] = edges ? Math.Sqrt(next) - Math.Sqrt(first) : Math.Sqrt(first);

            Vector256<double> Far(int n)
            {
                var dx = besideX - Vector256.LoadUnsafe(ref pointX[at + n * row - 1]);
                var dy = Vector256.Create(v - n - 0.1) - Vector256.LoadUnsafe(ref pointY[at + n * row - 1]);
                return dx * dx + dy * dy;
            }
            double One(int m, int n)
            {
                double dx = u - m - 0.1 - pointX[at + n * row + m], dy = v - n - 0.1 - pointY[at + n * row + m];
                return dx * dx + dy * dy;
            }
            void Take(double far)
            {
                if (far < first) (first, next) = (far, first);
                else if (far < next) next = far;
            }
        }
        return true;
    }
}
