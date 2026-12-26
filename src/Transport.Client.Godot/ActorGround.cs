using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Transport.Presentation;
using Transport.Simulation;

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
        public Yard Road(params (float X, float Z)[] by)
        {
            var points = by.Select(b => new Vector2(b.X, b.Z)).ToArray();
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
            return this;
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

    // One layer for each kind, in the order of ActorKind.
    public static Texture2DArray Maps()
    {
        if (maps != null) return maps;
        var pictures = new byte[Enum.GetValues<ActorKind>().Length][];
        Parallel.For(0, pictures.Length, i => pictures[i] = Draw((ActorKind)i).Picture());
        maps = new();
        maps.CreateFromImages([.. pictures.Select(p => Image.CreateFromData(Points, Points, false, Image.Format.Rgba8, p))]);
        return maps;
    }

    private static Yard Draw(ActorKind kind) => kind switch
    {
        ActorKind.CoalMine => new Yard().Earth(4, 0, 38).Earth(-22, 24, 16).Earth(-24, -34, 18).Dust(-11, -4, 24).Dust(-3, -29, 14).Dust(18, -8, 12).Marks(kind, true)
            .Road((-108, 34), (-78, 40), (-44, 27), (-34, 22), (-20, 18), (-4, 18), (8, 9), (22, 5)).Road((8, 9), (24, 24), (34, 36), (52, 58), (84, 70)),
        ActorKind.IronMine => new Yard().Earth(0, 0, 36).Earth(24, 14, 15).Earth(-24, 34, 14).Dust(-24, 16, 17).Dust(-8, 28, 12).Dust(26, 10, 9).Dust(-14, -8, 12).Marks(kind, true)
            .Road((106, 20), (74, 38), (42, 26), (26, 21), (10, 16), (-4, 14), (-12, 16)).Road((10, 16), (18, 0), (18, -18), (30, -36), (34, -66), (56, -92)),
        ActorKind.Steelworks => new Yard().Earth(4, 2, 40).Earth(-14, 44, 30).Earth(-22, 66, 20).Dust(-8, -8, 26).Dust(22, 12, 10).Marks(kind, false)
            .Road((108, 34), (74, 18), (44, 25), (28, 23), (12, 22)).Road((12, 22), (4, 10), (12, -2), (34, -4), (60, -12), (82, -44)),
        ActorKind.City => new Yard().Earth(0, 0, 42).Earth(-46, 24, 9).Earth(40, 34, 10).Paved(0, 2, 16).Paved(-20, 4, 9).Paved(18, 18, 9).Paved(8, -20, 9).Paved(50, 2, 8).Paved(-52, -14, 9).Paved(6, 54, 7)
            .Road((-108, 18), (-74, -8), (-42, -2), (-20, -3), (0, -6), (18, -9), (38, -4), (66, 6), (106, -10)).Road((0, -6), (4, 10), (0, 26), (6, 44), (-8, 74), (6, 106)).Road((18, -9), (30, -34), (24, -64), (44, -98)),
        ActorKind.Farm => new Yard().Earth(-4, -12, 25).Earth(24, -8, 9).Field(ActorModels.Wheat).Field(ActorModels.Greens)
            .Fallow(52, 34, 34, 26, -0.25f).Fallow(8, 52, 44, 24, 0.08f).Fallow(-52, 40, 26, 34, 0.12f).Fallow(-56, -34, 30, 24, -0.2f)
            .Road((-106, -8), (-74, -12), (-42, -10), (-28, 0), (-8, 1), (10, 1), (28, -1), (44, 10), (74, 12), (106, 32)),
        ActorKind.OwnFarm => new Yard().Earth(0, -10, 19).Field(ActorModels.OwnWheat).Fallow(-34, 24, 24, 20, 0.15f).Fallow(36, 18, 24, 26, -0.1f)
            .Road((-90, 16), (-60, 2), (-40, -4), (-20, -1), (0, -1), (14, -2)),
        ActorKind.ScrapPile => new Yard().Earth(0, 0, 34).Earth(34, 26, 14).Dust(-12, -6, 17).Dust(13, 8, 16).Dust(28, 26, 9)
            .Road((-106, 24), (-76, 40), (-40, 24), (-18, 10), (0, 2), (18, -8), (40, -20), (72, -34), (104, -30)),
        _ => new Yard().Earth(-4, 0, 34).Earth(40, 10, 20).Earth(68, 24, 16).Dust(-14, -2, 20).Marks(kind, false)
            .Road((92, -40), (60, -34), (40, -26), (22, -20), (6, -18), (-10, -18))
    };
}
