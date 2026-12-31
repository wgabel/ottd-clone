using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using Godot;
using System.Linq;
using System.Runtime.CompilerServices;
using Transport.Presentation;
using Transport.World;

// Hills and mountains of one tile. A worker prepares the numbers and the main thread makes meshes from them. Rock has a fine
// mesh for close views and a coarser one of the same shape for wide views.
internal sealed class LandTile
{
    // Views wider than this show the coarser mesh.
    public const float Close = 500;
    private readonly Godot.Collections.Array? near, far, level;
    public float Top { get; }
    public float Low { get; }

    // Without detail only the coarser mesh is made and shown in every view.
    public LandTile(Earthworks ground, Transport.World.Window bounds, bool detail)
    {
        var coarse = new LandMesh(ground, bounds, 4);
        (Top, Low) = ((float)coarse.Top, (float)coarse.Low);
        level = Arrays(coarse.Corners, coarse.Level);
        far = Arrays(coarse.Corners, coarse.Triangles);
        if (!detail) return;
        var fine = new LandMesh(ground, bounds);
        (Top, Low) = ((float)fine.Top, (float)fine.Low);
        // Without rock both are the same.
        if (fine.Triangles.Count != coarse.Triangles.Count) near = Arrays(fine.Corners, fine.Triangles);
    }

    // For views from very high above.
    public LandTile(WideLand land) => (far, Top, Low) = (Arrays(land.Corners, land.Triangles), (float)land.Top, (float)land.Low);

    private static Godot.Collections.Array? Arrays(List<LandCorner> corners, List<int> triangles)
    {
        if (triangles.Count == 0) return null;
        var mesh = Sketch.Arrays();
        mesh[(int)Mesh.ArrayType.Vertex] = corners.Select(c => new Vector3((float)c.X, (float)c.Height, (float)c.Y)).ToArray();
        mesh[(int)Mesh.ArrayType.Normal] = corners.Select(c => new Vector3((float)c.NormalX, 1, (float)c.NormalY).Normalized()).ToArray();
        // The shader reads how bare the land is, whether somebody dug here, how deep it lies, whether it is a mountain and where the gullies are.
        // Mountains have 0, and craters from 1 for green to 2 for burnt.
        mesh[(int)Mesh.ArrayType.TexUV] = corners.Select(c => new Vector2((float)c.Bare, c.Dug ? 1 : 0)).ToArray();
        mesh[(int)Mesh.ArrayType.TexUV2] = corners.Select(c => new Vector2((float)c.Foot, c.Crater ? 1 + (float)c.Scorch : 0)).ToArray();
        mesh[(int)Mesh.ArrayType.Custom0] = corners.SelectMany(c => new[] { (float)c.Large.Across, (float)c.Large.Down, (float)c.Small.Across, (float)c.Small.Down }).ToArray();
        // How much of the rock belongs to other kinds of mountains, and how far down a chasm it lies.
        mesh[(int)Mesh.ArrayType.Custom1] = corners.SelectMany(c => new[] { (float)c.Rocks.Table, (float)c.Rocks.Tower, (float)c.Rocks.Volcano, (float)c.Dark }).ToArray();
        mesh[(int)Mesh.ArrayType.Index] = triangles.ToArray();
        return mesh;
    }

    // The plain in between, in every view. It has no edges that throw a shadow.
    public MeshInstance3D? Plain() => level == null ? null : new() { Mesh = Sketch.Surface(new(), level, Ink.Ground(), Format), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };

    private const long Format = (long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift | (long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom1Shift;
    // Each with the narrowest and widest view that shows it.
    public IEnumerable<(MeshInstance3D Node, float From, float To)> Nodes()
    {
        if (near != null) yield return (new() { Mesh = Sketch.Surface(new(), near, Ink.Ground(), Format) }, 0, Close);
        if (far != null) yield return (new() { Mesh = Sketch.Surface(new(), far, Ink.Ground(), Format) }, near == null ? 0 : Close, float.PositiveInfinity);
    }
}

internal static class Scenery
{
    // Each stretch that climbs evenly is a track of its own.
    public static ImmutableArray<BuiltTrack> Of(Transport.Simulation.RailTrack track) => Divided(track, []);
    // All track, and the level ground of freight yards. Stretches on bridges are tracks of their own too. Stays the same until track, yards or land change.
    private static (Transport.Simulation.RailMap Map, Relief Land, ImmutableArray<BuiltTrack> All)? known;
    public static ImmutableArray<BuiltTrack> Of(Transport.Simulation.Railway railway)
    {
        if (known is not { } last || !ReferenceEquals(last.Map, railway.Map) || !ReferenceEquals(last.Land, railway.Land)) known = last = (railway.Map, railway.Land, [.. Divided(railway)]);
        return last.All;
    }

    // The stretches of each track stay the same objects until its bridges change, so that only the land near an edit is drawn again.
    private static readonly ConditionalWeakTable<Transport.Simulation.RailTrack, Tuple<(long, long)[], ImmutableArray<BuiltTrack>>> divided = [];

    private static ImmutableArray<BuiltTrack> Divided(Transport.Simulation.RailTrack track, IReadOnlyList<(long From, long To)> bridges)
    {
        if (bridges.Count == 0 && track.Bends.IsEmpty) return [new(track.Path, track.StartHeightMm, track.EndHeightMm)];
        var parts = ImmutableArray.CreateBuilder<BuiltTrack>();
        long done = 0;
        int bend = 0;
        void Add(long to, bool bridge)
        {
            while (done < to)
            {
                while (bend < track.Bends.Length && track.Bends[bend].AtMm <= done) bend++;
                long next = bend < track.Bends.Length ? Math.Min(to, track.Bends[bend].AtMm) : to;
                parts.Add(new(track.Path.Part(done, next), track.HeightMm(done), track.HeightMm(next), Bridge: bridge));
                done = next;
            }
        }
        foreach (var (from, to) in bridges) { Add(from, false); Add(to, true); }
        Add(track.Path.LengthMm, false);
        return parts.ToImmutable();
    }

    private static IEnumerable<BuiltTrack> Divided(Transport.Simulation.Railway railway) => railway.Tracks.SelectMany((track, i) =>
        {
            (long, long)[] bridges = [.. railway.BridgesOf(i)];
            if (divided.TryGetValue(track, out var known) && known.Item1.SequenceEqual(bridges)) return known.Item2;
            var parts = Divided(track, bridges);
            divided.AddOrUpdate(track, new(bridges, parts));
            return parts;
        })
        .Concat(railway.Yards.SelectMany(y => y.Ground.Select(line => new BuiltTrack(line, y.HeightMm, y.HeightMm, false))));
}
