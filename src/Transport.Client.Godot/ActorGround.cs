using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Transport.Presentation;
using Transport.Simulation;
using Transport.World;

// What people did to the ground around their places. Each kind of actor has one picture that the shader of the ground reads:
// bare earth, dust, roads, and crops or paving. The places of buildings are in ActorModels.cs, and both use the same metres.
internal static class ActorGround
{
    // Side of a picture in points and in metres. The same metres are in ground.gdshader.
    private const int Points = 256;
    private const float Side = 224;

    private sealed class Yard
    {
        private readonly float[] earth = new float[Points * Points], dust = new float[Points * Points], road = new float[Points * Points], special = new float[Points * Points];

        // Reads metres from the middle of an actor and keeps the largest value. One half is the edge.
        private static void Each(float[] into, Func<Vector2, float> value)
        {
            for (int i = 0; i < into.Length; i++)
                into[i] = Math.Max(into[i], value(new((i % Points + 0.5f) * Side / Points - Side / 2, (i / Points + 0.5f) * Side / Points - Side / 2)));
        }

        // Fades out over so many metres around the edge.
        private static float Edge(float inside, float soft) => Math.Clamp(0.5f + inside / (2 * soft), 0, 1);
        private static void Round(float[] into, float x, float z, float r, float soft) => Each(into, p => Edge(r - p.DistanceTo(new(x, z)), soft));

        public Yard Earth(float x, float z, float r) { Round(earth, x, z, r, 7); return this; }
        public Yard Dust(float x, float z, float r) { Round(dust, x, z, r, 7); return this; }
        public Yard Paved(float x, float z, float r) { Round(special, x, z, r, 7); return this; }
        // Slag, soot, red mud or a furrow along the lines of Scars.cs.
        public Yard Marks(ActorKind kind, bool dusty)
        {
            foreach (var line in Scars.Of(kind.ToString()))
                Each(dusty ? dust : special, p =>
                {
                    float best = -9;
                    for (int i = 0; i + 1 < line.Length; i++)
                    {
                        Vector2 a = new((float)line[i].X, (float)line[i].Y), b = new((float)line[i + 1].X, (float)line[i + 1].Y);
                        float t = Along(p, a, b);
                        best = Math.Max(best, Mathf.Lerp((float)line[i].R, (float)line[i + 1].R, t) - p.DistanceTo(a.Lerp(b, t)));
                    }
                    return Edge(best, 6);
                });
            return this;
        }

        // How far along a line from 0 to 1 the closest place is. Worker threads must not ask the engine.
        private static float Along(Vector2 p, Vector2 a, Vector2 b) => Math.Clamp((p - a).Dot(b - a) / (b - a).LengthSquared(), 0, 1);

        // Old fields that nobody sows any more, turned a little.
        public Yard Fallow(float x, float z, float w, float d, float turn)
        {
            Each(special, p =>
            {
                var q = (p - new Vector2(x, z)).Rotated(turn);
                return Math.Min(0.7f, Edge(Math.Min(w / 2 - Math.Abs(q.X), d / 2 - Math.Abs(q.Y)), 3));
            });
            return this;
        }

        public Yard Field(Rect2 field)
        {
            Each(special, p => Edge(Math.Min(field.Size.X / 2 - Math.Abs(p.X - field.GetCenter().X), field.Size.Y / 2 - Math.Abs(p.Y - field.GetCenter().Y)), 1));
            return this;
        }

        // A curve through the given places. It holds how close its middle is and ends before the edge of the picture.
        public Yard Roads(ActorKind kind) { foreach (var line in Scars.Roads(kind.ToString())) Road(line); return this; }
        private void Road(Scars.Spot[] by)
        {
            var points = by.Select(b => new Vector2((float)b.X, (float)b.Y)).ToArray();
            var line = new List<Vector2>();
            for (int i = 0; i + 1 < points.Length; i++)
                for (int j = 0; j < 8; j++)
                    line.Add(points[i].CubicInterpolate(points[i + 1], points[Math.Max(0, i - 1)], points[Math.Min(points.Length - 1, i + 2)], j / 8f));
            line.Add(points[^1]);
            Each(road, p =>
            {
                float near = 8;
                for (int i = 0; i + 1 < line.Count; i++) near = Math.Min(near, p.DistanceTo(line[i].Lerp(line[i + 1], Along(p, line[i], line[i + 1]))));
                return 1 - near / 8 - Math.Max(0, p.Length() - 84) / 60;
            });
        }

        public byte[] Picture()
        {
            var data = new byte[Points * Points * 4];
            for (int i = 0; i < earth.Length; i++)
                foreach (var (from, at) in new[] { (earth, 0), (dust, 1), (road, 2), (special, 3) }) data[i * 4 + at] = (byte)(Math.Clamp(from[i], 0, 1) * 255);
            return data;
        }
    }

    private static Texture2DArray? maps;

    // Pure numbers, so a worker can make them before the first use.
    private static readonly Lazy<byte[][]> pictures = new(() =>
    {
        var made = new byte[Enum.GetValues<ActorKind>().Length][];
        Parallel.For(0, made.Length, i => made[i] = Draw((ActorKind)i).Picture());
        return made;
    });
    public static void Prepare() => _ = pictures.Value;

    // One layer for each kind, in the order of ActorKind.
    public static Texture2DArray Maps()
    {
        if (maps != null) return maps;
        maps = new();
        maps.CreateFromImages([.. pictures.Value.Select(p => Image.CreateFromData(Points, Points, false, Image.Format.Rgba8, p))]);
        return maps;
    }

    // How far the ground of each place reaches, with the numbers that the rules use. One layer for each place.
    public static Texture2DArray Grounds(IEnumerable<PlaceGround> grounds)
    {
        var layers = new Texture2DArray();
        layers.CreateFromImages([.. grounds.Select(g => Image.CreateFromData(PlaceGround.Side, PlaceGround.Side, false, Image.Format.Rf, MemoryMarshal.AsBytes(g.Values).ToArray()))]);
        return layers;
    }

    private static Yard Draw(ActorKind kind) => kind switch
    {
        ActorKind.CoalMine => new Yard().Earth(4, 0, 38).Earth(-22, 24, 16).Earth(-24, -34, 18).Dust(-11, -4, 24).Dust(-3, -29, 14).Dust(18, -8, 12).Marks(kind, true).Roads(kind),
        ActorKind.IronMine => new Yard().Earth(0, 0, 36).Earth(24, 14, 15).Earth(-24, 34, 14).Dust(-24, 16, 17).Dust(-8, 28, 12).Dust(26, 10, 9).Dust(-14, -8, 12).Marks(kind, true).Roads(kind),
        ActorKind.Steelworks => new Yard().Earth(4, 2, 40).Earth(-14, 44, 30).Earth(-22, 66, 20).Dust(-8, -8, 26).Dust(22, 12, 10).Marks(kind, false).Roads(kind),
        ActorKind.City => new Yard().Earth(0, 0, 42).Earth(-46, 24, 9).Earth(40, 34, 10).Paved(0, 2, 16).Paved(-20, 4, 9).Paved(18, 18, 9).Paved(8, -20, 9).Paved(50, 2, 8).Paved(-52, -14, 9).Paved(6, 54, 7).Roads(kind),
        ActorKind.Farm => new Yard().Earth(-4, -12, 25).Earth(24, -8, 9).Field(ActorModels.Wheat).Field(ActorModels.Greens)
            .Fallow(52, 34, 34, 26, -0.25f).Fallow(8, 52, 44, 24, 0.08f).Fallow(-52, 40, 26, 34, 0.12f).Fallow(-56, -34, 30, 24, -0.2f).Roads(kind),
        ActorKind.Homestead => new Yard().Earth(-20, -13, 19).Earth(10, -11, 20).Earth(28, 1, 11).Dust(-22, -16, 13).Dust(-13, -4, 8).Dust(31, 4, 5)
            .Field(ActorModels.OwnWheat).Field(ActorModels.OwnGreens).Fallow(-40, 32, 24, 18, 0.15f).Fallow(42, 30, 20, 24, -0.1f).Roads(kind),
        ActorKind.ScrapPile => new Yard().Earth(0, 0, 34).Earth(34, 26, 14).Dust(-12, -6, 17).Dust(13, 8, 16).Dust(28, 26, 9).Roads(kind),
        ActorKind.OilWell => new Yard().Earth(0, 0, 36).Earth(24, 22, 14).Dust(-10, -8, 22).Dust(14, 10, 16).Dust(-22, 20, 10),
        ActorKind.EngineWorks => new Yard().Earth(0, 0, 40).Earth(38, 18, 14).Dust(12, -10, 14).Paved(-8, 24, 9).Paved(10, 26, 9),
        ActorKind.SwiftStation or ActorKind.ChangingStation or ActorKind.LeadenStation or ActorKind.PortalStation => new Yard().Earth(0, 0, 30).Earth(18, 16, 12).Dust(-6, -4, 16),
        ActorKind.TitanWreck => new Yard().Earth(0, 0, 36).Earth(-30, 22, 14).Dust(-10, 0, 24).Dust(20, 8, 14),
        ActorKind.Wanderer => new Yard().Earth(0, 0, 24).Dust(0, 0, 14),
        _ => new Yard().Earth(-4, 0, 34).Earth(40, 10, 20).Earth(68, 24, 16).Dust(-14, -2, 20).Marks(kind, false).Roads(kind)
    };
}
