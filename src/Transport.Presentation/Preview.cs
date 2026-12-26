using System.Collections.Immutable;
using Transport.World;

namespace Transport.Presentation;

// Shared immutable fixture for the terminal and desktop clients.
public static class Preview
{
    public static readonly Window Bounds = PineCrossing.Bounds;

    public static ScenerySnapshot Scene(uint seed, bool railway) =>
        new(seed, ForestGenerator.Version, [new Forest(0, 0, 105, 58291, 80, Thing.Conifer)], []) { Alignment = railway ? PineCrossing.Line : null };
    // Scenery around the track players have built. The planted forest belongs to worlds that began as Pine Crossing.
    public static ScenerySnapshot World(uint seed, bool pineForest, ImmutableArray<BuiltTrack> built, LandShape land = default, ImmutableArray<Site> sites = default) =>
        (pineForest ? Scene(seed, false) : new ScenerySnapshot(seed, ForestGenerator.Version, [], [])) with { Built = built, Land = land, Sites = sites.IsDefault ? [] : sites };

    // Preserve the sampling grid while skipping intervals entirely outside the view.
    public static IEnumerable<long> Samples(RailPath path, long step, double x, double y, double radius)
    {
        return Visit(0, (path.LengthMm + step - 1) / step);

        IEnumerable<long> Visit(long first, long last)
        {
            long mid = (first + last) / 2;
            var p = path.PointAt(Math.Min(path.LengthMm, mid * step));
            // Arc length bounds displacement from the midpoint for curves and lines alike.
            double reach = radius + (last - mid) * step / 1000d;
            if (Math.Abs(p.X - x) > reach || Math.Abs(p.Y - y) > reach) yield break;
            if (last - first <= 32)
            {
                for (long i = first; i <= last; i++) yield return Math.Min(path.LengthMm, i * step);
                yield break;
            }
            foreach (long d in Visit(first, mid)) yield return d;
            foreach (long d in Visit(mid + 1, last)) yield return d;
        }
    }
}
