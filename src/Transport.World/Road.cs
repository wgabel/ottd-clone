using System.Collections.Immutable;

namespace Transport.World;

// A road of the old world between two junctions or places. It is always complete. Condition is the share in percent that is
// left of the surface of each section, from the start of the path. 0 cannot be seen. Only pictures read it.
public sealed record Road(RailPath Path, ImmutableArray<int> Condition)
{
    // In metres, and the steepest climb in percent.
    public const int Width = 6, Section = 20, MinRadius = 15, MaxClimb = 12;
    public static int SectionsOf(RailPath path) => (int)((path.LengthMm + Section * 1000L - 1) / (Section * 1000L));

    // The condition along the path. It changes evenly from the middle of one section to the next and ends where a road that cannot
    // be seen begins.
    public double ConditionAt(long mm)
    {
        double at = mm / (Section * 1000d);
        int here = Math.Clamp((int)at, 0, Condition.Length - 1), next = here + (at - here < 0.5 ? -1 : 1);
        if (Condition[here] == 0 || next < 0 || next >= Condition.Length) return Condition[here];
        double border = Condition[next] == 0 ? 0 : (Condition[here] + Condition[next]) / 2d;
        return border + (Condition[here] - border) * Math.Clamp(1 - Math.Abs(at - here - 0.5) * 2, 0, 1);
    }
}
