using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// Saved records hold only facts that cannot be derived from the others. Adding gameplay state means adding it here.
// Blocks and connections follow from track and signals.
public sealed record RailState(RailScenario Rules, ImmutableArray<RailTrack> Tracks, ImmutableArray<RailSignal> Signals);

public sealed partial class Railway
{
    public RailState Capture() => new(Rules, Tracks, Signals);

    // Rebuilds the exact railway. Placement rules are not applied again, so changing them never invalidates a saved line.
    // Checks only what the simulation relies on and reports the damaged part.
    public static Railway Restore(RailState state)
    {
        static void Require(bool valid, string part)
        {
            if (!valid) throw new InvalidDataException($"The save is damaged. Invalid {part}.");
        }
        Require(!state.Tracks.IsDefault && !state.Signals.IsDefault, "track or signal list");
        var railway = new Railway(state.Rules);
        for (int i = 0; i < state.Tracks.Length; i++)
        {
            string name = $"track {i + 1}";
            Require(state.Tracks[i]?.Path != null, name);
            var (path, start, end) = state.Tracks[i];
            foreach (var (pose, joint) in new[] { (path.PointAt(0), start), (path.PointAt(path.LengthMm), end) })
            {
                if (joint is { } at)
                {
                    // A joint names the earlier track that owns the place and continues it smoothly.
                    Require(at.Track >= 0 && at.Track < i && at.AtMm >= 0 && at.AtMm <= state.Tracks[at.Track].Path.LengthMm &&
                        RailMap.Resolve(state.Tracks, at) == at, name);
                    var host = state.Tracks[at.Track].Path.PointAt(at.AtMm);
                    Require(RailCurve.Meets(pose, host) || RailCurve.Meets(pose, host.Reversed), name);
                }
                else
                {
                    // Later track never touches an open end of earlier track without joining it.
                    Require(!state.Tracks.Take(i).Any(t => t.Path.Within(pose.X, pose.Y, RailCurve.JoinTolerance)), name);
                }
            }
        }
        var joints = state.Tracks.SelectMany(t => new[] { t.Start, t.End }).OfType<TrackPoint>().ToHashSet();
        var taken = new HashSet<TrackPoint>();
        for (int i = 0; i < state.Signals.Length; i++)
        {
            var signal = state.Signals[i];
            Require(signal != null && signal.At.Track >= 0 && signal.At.Track < state.Tracks.Length && signal.At.AtMm > 0 &&
                signal.At.AtMm < state.Tracks[signal.At.Track].Path.LengthMm && Enum.IsDefined(signal.Way) &&
                !joints.Contains(signal.At) && taken.Add(signal.At), $"signal {i + 1}");
        }
        railway.Change(state.Tracks, state.Signals);
        return railway;
    }
}
