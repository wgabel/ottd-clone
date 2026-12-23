using Transport.World;

namespace Transport.Simulation;

public sealed partial class TrackBuilder
{
    // Attach a branch to a distance along an existing straight. Keep the host intact for undo.
    private readonly record struct Junction(int Host, long OffsetMm, bool Backward, long? RejoinMm = null);
    private readonly Dictionary<int, Junction> junctions = [];
    private readonly List<int> roots = [];
    public int RouteCount => roots.Count;
    public int RouteNumber { get; private set; }
    public RailPath? SelectedRoute { get; private set; }
    public long LatestLengthMm => SelectedRoute?.LengthMm ?? 0;
    public bool IsBranch => RouteNumber > 0 && junctions.ContainsKey(roots[RouteNumber - 1]);

    public bool ChooseRoute(int number)
    {
        if (Active != null || number < 1 || number > RouteCount) return false;
        SelectRoute(roots[number - 1]);
        return true;
    }

    public (string Kind, RailPath Path) InspectRoute(int number)
    {
        int root = roots[number - 1];
        string kind = !junctions.TryGetValue(root, out var junction) ? "line" :
            junction.RejoinMm.HasValue ? "loop" : "branch";
        return (kind, BuildRoute(root));
    }

    public bool CycleRoute()
    {
        if (Active != null || RouteCount < 2) return false;
        return ChooseRoute(RouteNumber % RouteCount + 1);
    }

    private IEnumerable<(int Index, bool Reverse)> Ordered(int root, bool backward)
    {
        // Segments added at the initial end run in reverse insertion order.
        for (int i = links.Count - 1; i >= root; i--)
            if (links[i].Chain == root && links[i].Reverse != backward) yield return (i, true);
        for (int i = root; i < links.Count; i++)
            if (links[i].Chain == root && links[i].Reverse == backward) yield return (i, false);
    }

    private void SelectRoute(int root)
    {
        RouteNumber = roots.IndexOf(root) + 1;
        SelectedRoute = root < 0 ? null : BuildRoute(root);
    }

    private RailPath BuildRoute(int root)
    {
        RailPose? start = null;
        var pieces = new List<(long, double)>();
        void Append(int index, bool reverse, long length)
        {
            var span = Paths[index].Spans[0];
            var end = span.At(span.LengthMm);
            start ??= reverse ? end with { Angle = end.Angle + Math.PI } : span.Start;
            pieces.Add((length, reverse ? -span.Curvature : span.Curvature));
        }

        if (junctions.TryGetValue(root, out var junction))
        {
            var host = links[junction.Host];
            foreach (var (index, reverse) in Ordered(host.Chain, junction.Backward ^ host.Reverse))
            {
                long length = Paths[index].LengthMm;
                if (index == junction.Host)
                {
                    Append(index, reverse, reverse ? length - junction.OffsetMm : junction.OffsetMm);
                    break;
                }
                Append(index, reverse, length);
            }
        }
        if (junction.RejoinMm is long exit)
        {
            foreach (var span in Paths[root].Spans) pieces.Add((span.LengthMm, span.Curvature));
            var host = links[junction.Host];
            Append(junction.Host, false, Paths[junction.Host].LengthMm - exit);
            foreach (var (index, reverse) in Ordered(host.Chain, host.Reverse)
                         .SkipWhile(item => item.Index != junction.Host).Skip(1))
                Append(index, reverse, Paths[index].LengthMm);
        }
        else
        {
            foreach (var (index, reverse) in Ordered(root, false))
                Append(index, reverse, Paths[index].LengthMm);
        }
        return new RailPath(start!.Value, pieces.ToArray());
    }

    private Junction? FindJunction(BuildPoint point, BuildPoint target)
    {
        for (int i = 0; i < Paths.Length; i++)
        {
            var span = Paths[i].Spans[0];
            if (span.Curvature != 0 || junctions.ContainsKey(links[i].Chain)) continue;
            var (sin, cos) = Math.SinCos(span.Start.Angle);
            long mm = (long)Math.Round(1000 * ((point.X - span.Start.X) * cos + (point.Y - span.Start.Y) * sin));
            if (mm < Rules.MinTrack * 1000L || mm > span.LengthMm - Rules.MinTrack * 1000L) continue;
            var pose = span.At(mm);
            if (double.Hypot(point.X - pose.X, point.Y - pose.Y) > Rules.Snap) continue;
            bool backward = (target.X - pose.X) * cos + (target.Y - pose.Y) * sin < 0;
            return new(i, mm, backward);
        }
        return null;
    }

    public RailPose? TurnoutAnchor(BuildPoint point) =>
        FindJunction(point, point) is { } join ? Paths[join.Host].PointAt(join.OffsetMm) : null;
}
