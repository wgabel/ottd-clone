using System.Globalization;
using System.Text;
using Transport.World;

namespace Transport.Presentation;

// Writes the program with which a graphics card works out DetailMesh.Leans for a noise from the noise node lab, and the numbers that it needs for
// each tile. Only light uses the result, because cards round differently.
//
// Cards count with 32 bits, which are too few for a place far from the middle of the map. So every octave gets the cell and the place in it where the
// tile begins, worked out here with 64 bits, and the card only adds the way from there.
//
// Every step is a vec3: the value and its change in x and y, which the card knows for every formula. Sharp light takes these changes, which are exact
// at every place. Otherwise Even compares the heights of neighbours over the same distance as DetailMesh.Sample, and the picture is the same as from
// a worker, with softer folds.
public sealed class DetailShader
{
    // An octave as the card reads it: cell x and y, place in it x and y, cells in a metre, height, key and, in the first one, what all octaves add that
    // are too narrow.
    private const int Octaves = 10, Bytes = 32;
    // The steps that read numbers of a tile. Each has room for as many octaves, and folded ridges keep their own numbers there.
    private readonly NoiseStep[] sources;

    // Places beyond every side of a tile that Even needs.
    public const int Around = 2;

    public string Text { get; }

    private DetailShader(IReadOnlyList<NoiseStep> steps)
    {
        sources = [.. steps.Where(s => s is NoiseEdges or NoiseFolded)];
        Text = Head + Body(steps) + Tail;
    }

    // Null if the noise has steps that no card knows yet.
    public static DetailShader? Of(NoiseGraph graph) => graph.Steps() is { } steps ? new(steps) : null;

    // The numbers of one tile: all octaves for its own level and then for the coarser one.
    public byte[] Numbers(DetailLand land, int level, int x, int y)
    {
        var all = new byte[2 * sources.Length * Octaves * Bytes];
        double left = x * DetailMesh.Size(level) - land.FromLab!.MovedX, low = y * DetailMesh.Size(level);
        for (int part = 0; part < 2; part++)
        {
            var (finest, fine, strength) = land.Grain(DetailMesh.Two(Math.Max(0, level - part)));
            for (int e = 0; e < sources.Length; e++)
            {
                int first = (part * sources.Length + e) * Octaves;
                if (sources[e] is NoiseFolded folded)
                {
                    Fold(folded, all.AsSpan(first * Bytes), left + folded.AsideX, low + folded.AsideY, finest, fine, strength);
                    continue;
                }
                var edge = (NoiseEdges)sources[e];
                double high = 1, wide = edge.Scale, rest = 0;
                for (int o = 0; o < edge.Keys.Count; o++, high *= edge.Persistence, wide /= edge.Lacunarity)
                {
                    double much = wide < fine ? strength : 1;
                    rest += edge.Mean * high * (wide < finest ? 1 : 1 - much);
                    if (wide < finest) continue;
                    Octave(all.AsSpan((first + o) * Bytes), (left + edge.AsideX) / wide, (low + edge.AsideY) / wide, 1 / wide, high * much, edge.Keys[o]);
                }
                BitConverter.TryWriteBytes(all.AsSpan(first * Bytes + 28), (float)rest);
            }
        }
        return all;
    }

    private static void Octave(Span<byte> to, double a, double b, double per, double high, uint key)
    {
        BitConverter.TryWriteBytes(to, unchecked((uint)(long)Math.Floor(a)));
        BitConverter.TryWriteBytes(to[4..], unchecked((uint)(long)Math.Floor(b)));
        BitConverter.TryWriteBytes(to[8..], (float)(a - Math.Floor(a)));
        BitConverter.TryWriteBytes(to[12..], (float)(b - Math.Floor(b)));
        BitConverter.TryWriteBytes(to[16..], (float)per);
        BitConverter.TryWriteBytes(to[20..], (float)high);
        BitConverter.TryWriteBytes(to[24..], key);
    }

    // First the bends, then one octave with other numbers: levels that show and bends, where the tile begins in scales, which share of a scale is
    // fine and how strong such branches are.
    private static void Fold(NoiseFolded from, Span<byte> to, double x, double y, double finest, double fine, double strength)
    {
        var (ridges, scale) = (from.Ridges, from.Ridges.Shape.Scale);
        double high = ridges.Shape.Wind * FoldedRidges.BendShare, far = FoldedRidges.FirstBend / scale;
        for (int o = 0; o < FoldedRidges.Bends; o++, high *= FoldedRidges.WeakerBend, far *= FoldedRidges.FinerBend)
            Octave(to[(o * Bytes)..], x * far, y * far, far, high, ridges.Key(o));
        to = to[(FoldedRidges.Bends * Bytes)..];
        int shown = ridges.Shown(finest);
        BitConverter.TryWriteBytes(to, (uint)shown);
        BitConverter.TryWriteBytes(to[4..], (uint)ridges.Bent(shown));
        BitConverter.TryWriteBytes(to[8..], (float)(x / scale));
        BitConverter.TryWriteBytes(to[12..], (float)(y / scale));
        BitConverter.TryWriteBytes(to[16..], (float)(fine / scale));
        BitConverter.TryWriteBytes(to[20..], (float)strength);
    }

    private string Body(IReadOnlyList<NoiseStep> steps)
    {
        var text = new StringBuilder();
        int place = 0, source = 0;
        static string Number(double v) => ((float)v).ToString("0.0########", CultureInfo.InvariantCulture);
        for (int i = 0; i < steps.Count; i++)
        {
            string line = steps[i] switch
            {
                NoiseEdges s => $"vec3 v{i} = edges((part * {sources.Length} + {source++}) * {Octaves}, p{s.Place}, x{s.Place}, y{s.Place});",
                NoiseFolded s => $"vec3 v{i} = folded((part * {sources.Length} + {source++}) * {Octaves}, p{s.Place}, x{s.Place}, y{s.Place}, "
                    + $"{Number(1 / s.Ridges.Shape.Scale)}, {Number(s.Ridges.Shape.Side)}, {Number(s.Ridges.Shape.Round * 0.06)}, "
                    + $"{Number(s.Ridges.Shape.Drop)}, {Number(s.Ridges.Shape.More)}, {s.Ridges.Key(0)}u);",
                NoiseChanged { How: "exp" } s => $"vec3 v{i} = grow(v{s.From}, {Number(s.By)});",
                NoiseChanged { How: "atan" } s => $"vec3 v{i} = tame(v{s.From}, {Number(s.By)});",
                NoiseChanged { How: "step" } s => $"vec3 v{i} = ease(v{s.From}, {Number(s.By)}, {Number(s.To)});",
                NoiseJoined { How: "add" } s => $"vec3 v{i} = v{s.A} + v{s.B} * {Number(s.Amount)};",
                NoiseJoined { How: "mul" } s => $"vec3 v{i} = mix(v{s.A}, times(v{s.A}, v{s.B}), {Number(s.Amount)});",
                NoiseMoved s => $"vec2 p{++place} = p{s.Place} + vec2(v{s.Right}.x, v{s.Up}.x) * {Number(s.Far)}, "
                    + $"x{place} = x{s.Place} + v{s.Right}.yz * {Number(s.Far)}, y{place} = y{s.Place} + v{s.Up}.yz * {Number(s.Far)};",
                _ => throw new NotSupportedException()
            };
            text.Append("    ").Append(line).Append('\n');
        }
        return text.Append($"    return v{steps.Count - 1};\n").ToString();
    }

    private static readonly string Finer = FoldedRidges.Finer.ToString("0.0###", CultureInfo.InvariantCulture);
    private static readonly string Head = $$"""
        #version 450
        layout(local_size_x = 8, local_size_y = 8) in;
        layout(set = 0, binding = 0, rgba32f) uniform restrict writeonly image2D raw;
        struct Octave { uvec2 cell; vec2 place; float per; float high; uint key; float rest; };
        layout(set = 0, binding = 1, std430) restrict readonly buffer Numbers { Octave octaves[]; };
        // Metres between places, how many metres high 1 is, and 1 for sharp light.
        layout(push_constant, std430) uniform Tile { float apart; float top; uint sharp; float unused; };

        uint mixed(uint v) {
            v = (v ^ v >> 16) * 0x7feb352du;
            v = (v ^ v >> 15) * 0x846ca68bu;
            return v ^ v >> 16;
        }

        // As Cells in NoiseGraph.cs. X and y say how the place p changes along both axes of the map.
        vec3 edges(int first, vec2 p, vec2 x, vec2 y) {
            vec3 sum = vec3(octaves[first].rest, 0.0, 0.0);
            for (int o = first; o < first + {{Octaves}} && octaves[o].high != 0.0; o++) {
                Octave octave = octaves[o];
                vec2 at = octave.place + p * octave.per, low = floor(at), in_cell = at - low, one = vec2(0.0), two = vec2(0.0);
                uvec2 cell = octave.cell + uvec2(ivec2(low));
                float near = 9.0, second = 9.0;
                // The nine closest cells, and then those around them that are rarely close enough.
                for (int ring = 1; ring <= 2; ring++) {
                    for (int i = -ring; i <= ring; i++) {
                        uint column = mixed(octave.key ^ (cell.x + uint(i)));
                        for (int j = -ring; j <= ring; j += ring == 1 || abs(i) == 2 ? 1 : 4) {
                            uint own = mixed(column + cell.y + uint(j));
                            vec2 away = in_cell - vec2(i, j) - 0.1 - 0.8 * vec2(own & 0xffffu, own >> 16) / 65535.0;
                            float far = dot(away, away);
                            if (far < near) { second = near; two = one; near = far; one = away; }
                            else if (far < second) { second = far; two = away; }
                        }
                    }
                    vec2 rest = min(in_cell + 1.1, 2.1 - in_cell);
                    if (min(rest.x, rest.y) * min(rest.x, rest.y) >= second) break;
                }
                near = sqrt(near);
                second = sqrt(second);
                sum += octave.high * vec3(second - near, (two / max(second, 1e-6) - one / max(near, 1e-6)) * octave.per);
            }
            return vec3(sum.x, sum.y * x + sum.z * y);
        }

        const vec2 ways[8] = vec2[8](vec2(1, 0), vec2(-1, 0), vec2(0, 1), vec2(0, -1), vec2(0.70710678), vec2(0.70710678, -0.70710678),
            vec2(-0.70710678, 0.70710678), vec2(-0.70710678));

        // One of the two noises that the corners of a cell hold.
        vec3 lean(uvec4 corners, int bits, vec2 at, vec2 s, vec2 slope) {
            vec2 a = ways[corners.x >> bits & 7u], b = ways[corners.y >> bits & 7u], c = ways[corners.z >> bits & 7u], d = ways[corners.w >> bits & 7u];
            vec3 p = vec3(dot(a, at), a), q = vec3(dot(b, at - vec2(1, 0)), b), r = vec3(dot(c, at - vec2(0, 1)), c), t = vec3(dot(d, at - 1.0), d);
            vec3 low = mix(p, q, s.x) + vec3(0.0, (q.x - p.x) * slope.x, 0.0), high = mix(r, t, s.x) + vec3(0.0, (t.x - r.x) * slope.x, 0.0);
            return 1.5 * (mix(low, high, s.y) + vec3(0.0, 0.0, (high.x - low.x) * slope.y));
        }

        vec3 beside(vec3 u, float whole) { vec3 part = u - vec3(whole, 0.0, 0.0); return part.x < 0.5 ? part : vec3(1.0, 0.0, 0.0) - part; }
        vec3 crest(vec3 top, vec3 d, vec3 w, float side) {
            float r = sqrt(d.x * d.x + w.x * w.x);
            return top - side * (vec3(r, (d.x * d.yz + w.x * w.yz) / max(r, 1e-12)) - w);
        }
        vec3 cube(vec3 v, float by) { return v.x > 0.0 ? by * v.x * v.x * vec3(v.x, 3.0 * v.yz) : vec3(0.0); }
        vec3 higher(vec3 low, vec3 high, float much) { return high.x > low.x ? mix(low, high, much) : low; }

        // As FoldedRidges.cs, with the change of every number in x and y.
        vec3 folded(int first, vec2 p, vec2 x, vec2 y, float per, float side, float round_, float drop, float more, uint key) {
            Octave own = octaves[first + {{FoldedRidges.Bends}}];
            int shown = int(own.cell.x), bends = int(own.cell.y);
            vec3 a = vec3(own.place.x + p.x * per, per, 0.0), u = vec3(own.place.y + p.y * per, 0.0, per);
            vec3 bend_x[{{FoldedRidges.Bends}}], bend_y[{{FoldedRidges.Bends}}];
            for (int o = 0; o < bends; o++) {
                Octave octave = octaves[first + o];
                vec2 at = octave.place + p * octave.per, low = floor(at), f = at - low;
                uvec2 cell = octave.cell + uvec2(ivec2(low));
                uint left = mixed(octave.key ^ cell.x), right = mixed(octave.key ^ (cell.x + 1u));
                uvec4 corners = uvec4(mixed(left + cell.y), mixed(right + cell.y), mixed(left + cell.y + 1u), mixed(right + cell.y + 1u));
                vec2 s = f * f * f * (f * (f * 6.0 - 15.0) + 10.0), slope = 30.0 * f * f * (f - 1.0) * (f - 1.0);
                vec3 scaled = vec3(1.0, octave.per, octave.per);
                bend_x[o] = lean(corners, 0, f, s, slope) * scaled;
                bend_y[o] = lean(corners, 3, f, s, slope) * scaled;
                a += bend_x[o] * octave.high;
                u += bend_y[o] * octave.high;
            }
            float n = floor(u.x), size = 1.0 / {{Finer}}, fall = 0.0;
            vec3 d = beside(u, n), top = vec3(0.87, 0.0, 0.0) + 0.15 * bend_x[0], best = crest(top, d, cube(top, round_), side);
            for (int l = 1; l < shown; l++, size /= {{Finer}}, drop *= more) {
                key = mixed(key + uint(int(n)) * 0x9E3779B9u + uint(l));
                vec3 r = vec3(key & 1023u, key >> 10 & 1023u, key >> 20 & 1023u) / 1023.0;
                float cosine = 0.35 + 0.35 * r.x, sine = sqrt(1.0 - cosine * cosine), gap = size * sine * (0.8 + 0.4 * r.z);
                if (l == 1 && key >> 31 == 1u) a = -a;
                a.x += r.y * size;
                float lost_own = drop * (0.7 + 0.6 * r.z), base = max(0.15 * lost_own, (lost_own - fall * cosine) / sine);
                vec3 uneven = 0.25 * bend_y[min(l, {{FoldedRidges.Bends - 1}})], lost = base * (vec3(1.0, 0.0, 0.0) + 1.2 * uneven);
                if (lost.x < 0.1 * lost_own) lost = vec3(0.1 * lost_own, 0.0, 0.0);
                if (lost.x > 0.95 * side) lost = vec3(0.95 * side, 0.0, 0.0);
                vec3 across = a * sine - d * cosine;
                float g = gap / {{Finer}}, spur_lost = lost.x, moved = r.x, spur = size / {{Finer}};
                // How the loss of a spur changes along the map, as a share of what it still lacks.
                vec2 lost_slope = lost.yz;
                for (int j = l + 1; j < shown && d.x < 6.0 * g; j++, g /= {{Finer}}, spur /= {{Finer}}) {
                    spur_lost += (side - spur_lost) * 0.3;
                    lost_slope *= 0.7;
                    moved = fract(moved * 7.13);
                    vec3 rest = (side - spur_lost) * (vec3(1.0, 0.0, 0.0) - uneven) - vec3(0.0, lost_slope * (1.0 - uneven.x));
                    vec3 line = top - side * d + vec3(rest.x * d.x, rest.x * d.yz + d.x * rest.yz);
                    if (d.x > 4.0 * g) line -= 3.0 * vec3(rest.x * (d.x - 4.0 * g), rest.x * d.yz + (d.x - 4.0 * g) * rest.yz);
                    if (line.x <= best.x) continue;
                    vec3 t = across / g + vec3(moved, 0.0, 0.0) + 0.48 * bend_x[min(j + 1, {{FoldedRidges.Bends - 1}})];
                    best = higher(best, line - side * g * beside(t, floor(t.x)), spur < own.per ? own.high : 1.0);
                }
                top -= vec3(lost.x * d.x, lost.x * d.yz + d.x * lost.yz);
                if (top.x <= best.x) break;
                fall = lost_own;
                u = across / gap;
                a = a * cosine + d * sine;
                n = floor(u.x);
                d = beside(u, n) * gap;
                best = higher(best, crest(top, d, cube(top, round_ * size), side), size < own.per ? own.high : 1.0);
            }
            return best.x > 0.0 ? vec3(best.x, best.y * x + best.z * y) : vec3(0.0);
        }

        vec3 grow(vec3 v, float by) { float e = exp(v.x * by); return vec3(e, v.yz * by * e); }
        vec3 tame(vec3 v, float by) { float t = v.x * by; return vec3(atan(t), v.yz * by / (1.0 + t * t)) * 0.636619772; }
        vec3 ease(vec3 v, float from, float to) {
            float t = clamp((v.x - from) / (to - from), 0.0, 1.0);
            return vec3(t * t * (3.0 - 2.0 * t), v.yz * 6.0 * t * (1.0 - t) / (to - from));
        }
        vec3 times(vec3 a, vec3 b) { return vec3(a.x * b.x, a.x * b.yz + b.x * a.yz); }

        vec3 height(int part, vec2 p0) {
            vec2 x0 = vec2(1.0, 0.0), y0 = vec2(0.0, 1.0);

        """;

    private const string Tail = """
        }

        void main() {
            vec2 p = (vec2(gl_GlobalInvocationID.xy) - 2.0) * apart;
            vec3 own = height(0, p), coarse = height(1, p);
            imageStore(raw, ivec2(gl_GlobalInvocationID.xy), (sharp == 1u ? vec4(own.yz, coarse.yz) : vec4(own.x, coarse.x, 0.0, 0.0)) * top);
        }

        """;

    // From the numbers at single places to the slopes of Leans. Without sharp light, the coarser level has every second
    // place, and the ones between are as in DetailMesh.Lean.
    public const string Even = """
        #version 450
        layout(local_size_x = 8, local_size_y = 8) in;
        layout(set = 0, binding = 0, rgba32f) uniform restrict readonly image2D raw;
        layout(set = 0, binding = 1, rgba16f) uniform restrict writeonly image2D leans;
        layout(push_constant, std430) uniform Tile { float apart; float top; uint sharp; float unused; };

        vec2 at(ivec2 p) { return imageLoad(raw, p + 2).xy; }
        vec2 own(ivec2 p) { return vec2(at(p + ivec2(1, 0)).x - at(p - ivec2(1, 0)).x, at(p + ivec2(0, 1)).x - at(p - ivec2(0, 1)).x) / (2.0 * apart); }
        vec2 coarse(ivec2 p) { return vec2(at(p + ivec2(2, 0)).y - at(p - ivec2(2, 0)).y, at(p + ivec2(0, 2)).y - at(p - ivec2(0, 2)).y) / (4.0 * apart); }

        void main() {
            ivec2 p = ivec2(gl_GlobalInvocationID.xy), a = p / 2 * 2, b = (p + 1) / 2 * 2;
            if (any(greaterThanEqual(p, imageSize(leans)))) return;
            if (sharp == 1u) { imageStore(leans, p, imageLoad(raw, p + 2)); return; }
            imageStore(leans, p, vec4(own(p), (coarse(a) + coarse(b) + coarse(ivec2(a.x, b.y)) + coarse(ivec2(b.x, a.y))) / 4.0));
        }
        """;

    // Makes the next smaller copy of a picture, for places that are narrower than a pixel of the screen.
    public const string Halve = """
        #version 450
        layout(local_size_x = 8, local_size_y = 8) in;
        layout(set = 0, binding = 0, rgba16f) uniform restrict readonly image2D from;
        layout(set = 0, binding = 1, rgba16f) uniform restrict writeonly image2D to;
        void main() {
            ivec2 at = ivec2(gl_GlobalInvocationID.xy), a = at * 2;
            if (any(greaterThanEqual(at, imageSize(to)))) return;
            imageStore(to, at, (imageLoad(from, a) + imageLoad(from, a + ivec2(1, 0)) + imageLoad(from, a + ivec2(0, 1)) + imageLoad(from, a + 1)) / 4.0);
        }
        """;
}
