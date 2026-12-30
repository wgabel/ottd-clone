using Transport.World;

namespace Transport.Simulation;

// Where track stands on a bridge instead of a bank. Nothing is stored, because it follows from the tracks and the land. No rule reads it.
public sealed partial class Railway
{
    // Banks end this many metres beside the middle of a track that passes below.
    private const double Opening = 7;
    // Banks shorter than this between two bridges, in millimetres, give way to one longer bridge.
    private const long ShortBank = 10_000;

    // The lowest rails of all track, known again after every change of track.
    private (RailMap? Map, long Mm) lowest;
    private long LowestRails => (lowest = ReferenceEquals(lowest.Map, Map) ? lowest : (Map, Tracks.Select(t => Math.Min(t.StartHeightMm, t.EndHeightMm)).DefaultIfEmpty().Min())).Mm;

    // Stretches of a track on a bridge, in order. They are where it lies too high for a bank and where other track passes below.
    public IReadOnlyList<(long FromMm, long ToMm)> BridgesOf(int track) => BridgesOf(Tracks[track]);
    public IReadOnlyList<(long FromMm, long ToMm)> BridgesOf(RailTrack track)
    {
        long mm = track.Path.LengthMm;
        var found = new List<(long From, long To)>();
        if (!Land.IsEmpty || track.StartHeightMm != 0 || track.EndHeightMm != 0)
            for (long from = 0; from < mm; from += 1000)
            {
                long to = Math.Min(mm, from + 1000), at = (from + to) / 2;
                var p = track.Path.PointAt(at);
                if (track.HeightMm(at) - Land.HeightMm(p.X, p.Y) > Rules.MaxDigging * 1000L) found.Add((from, to));
            }
        // Most lines lie too low to pass over anything.
        if (Math.Max(track.StartHeightMm, track.EndHeightMm) - LowestRails >= HeadroomMm) foreach (var c in CrossesOf(track.Path, track.StartHeightMm, track.EndHeightMm))
            if (c.AboveMm >= HeadroomMm && (long)(Opening / Math.Sin(c.Angle) * 1000) is var half) found.Add((Math.Max(0, c.FromMm - half), Math.Min(mm, c.FromMm + half)));
        found.Sort();
        var bridges = new List<(long, long)>();
        foreach (var (from, to) in found)
            if (bridges.Count > 0 && bridges[^1] is var (first, last) && from - last < ShortBank) bridges[^1] = (first, Math.Max(last, to));
            else bridges.Add((from, to));
        return bridges;
    }
}
