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
    private readonly NoiseEdges[] edges;

    // Places beyond every side of a tile that Even needs.
    public const int Around = 2;

    public string Text { get; }

    private DetailShader(IReadOnlyList<NoiseStep> steps)
    {
        edges = [.. steps.OfType<NoiseEdges>()];
        Text = Head + Body(steps) + Tail;
    }

    // Null if the noise has steps that no card knows yet.
    public static DetailShader? Of(NoiseGraph graph) => graph.Steps() is { } steps ? new(steps) : null;

    // The numbers of one tile: all octaves for its own level and then for the coarser one.
    public byte[] Numbers(DetailLand land, int level, int x, int y)
    {
        var all = new byte[2 * edges.Length * Octaves * Bytes];
        double left = x * DetailMesh.Size(level) - land.FromLab!.MovedX, low = y * DetailMesh.Size(level);
        for (int part = 0; part < 2; part++)
        {
            var (finest, fine, strength) = land.Grain(DetailMesh.Two(Math.Max(0, level - part)));
            for (int e = 0; e < edges.Length; e++)
            {
                var edge = edges[e];
                int first = (part * edges.Length + e) * Octaves;
                double high = 1, wide = edge.Scale, rest = 0;
                for (int o = 0; o < edge.Keys.Count; o++, high *= edge.Persistence, wide /= edge.Lacunarity)
                {
                    double much = wide < fine ? strength : 1;
                    rest += edge.Mean * high * (wide < finest ? 1 : 1 - much);
                    if (wide < finest) continue;
                    double a = (left + edge.AsideX) / wide, b = (low + edge.AsideY) / wide;
                    var to = all.AsSpan((first + o) * Bytes, Bytes);
                    BitConverter.TryWriteBytes(to, unchecked((uint)(long)Math.Floor(a)));
                    BitConverter.TryWriteBytes(to[4..], unchecked((uint)(long)Math.Floor(b)));
                    BitConverter.TryWriteBytes(to[8..], (float)(a - Math.Floor(a)));
                    BitConverter.TryWriteBytes(to[12..], (float)(b - Math.Floor(b)));
                    BitConverter.TryWriteBytes(to[16..], (float)(1 / wide));
                    BitConverter.TryWriteBytes(to[20..], (float)(high * much));
                    BitConverter.TryWriteBytes(to[24..], edge.Keys[o]);
                }
                BitConverter.TryWriteBytes(all.AsSpan(first * Bytes + 28), (float)rest);
            }
        }
        return all;
    }

    private string Body(IReadOnlyList<NoiseStep> steps)
    {
        var text = new StringBuilder();
        int place = 0, edge = 0;
        static string Number(double v) => ((float)v).ToString("0.0########", CultureInfo.InvariantCulture);
        for (int i = 0; i < steps.Count; i++)
        {
            string line = steps[i] switch
            {
                NoiseEdges s => $"vec3 v{i} = edges((part * {edges.Length} + {edge++}) * {Octaves}, p{s.Place}, x{s.Place}, y{s.Place});",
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
