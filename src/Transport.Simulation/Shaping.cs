using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// One corner of the land and its height before and after.
public readonly record struct CornerMove(int I, int J, int FromMm, int ToMm);

// What the brush does with the land below it.
public enum LandBrush { Higher, Lower, Smooth }

// What one step of the brush would change, or why it changes nothing.
// Steel is the price in tonnes, or what comes back if it is negative. SteelAtHand lies in the homestead.
public sealed record LandPlan(ImmutableArray<CornerMove> Moves, string? Error, int Steel = 0, int SteelAtHand = 0)
{
    public bool Valid => Error is null;
    public bool TooDear => Steel > SteelAtHand;
    // Cubic metres. Every corner stands for one square of the land.
    public long Dug => Moves.Sum(m => Math.Max(0L, m.FromMm - m.ToMm)) * Railway.CornerArea / 1000;
    public long Raised => Moves.Sum(m => Math.Max(0L, m.ToMm - m.FromMm)) * Railway.CornerArea / 1000;
    public long DeepestMm => Moves.Select(m => (long)m.FromMm - m.ToMm).Append(0).Max();
    public long HighestMm => Moves.Select(m => (long)m.ToMm - m.FromMm).Append(0).Max();
}

// Earth that the player moves. The land remembers only which corners no longer have their natural height.
public sealed partial class Railway
{
    internal const int CornerArea = Relief.Cell * Relief.Cell;
    // One tonne of steel pays for so many cubic metres.
    public const int EarthPerSteel = 2000;
    // How wide the brush is, in metres.
    public static readonly ImmutableArray<int> BrushSizes = [30, 60, 120];
    public const int UsualBrush = 60;
    // One step moves the middle of the brush by so much. Bumps smaller than Smoothed stay, so that smoothing comes to an end.
    private const int StepMm = 500, Smoothed = 20;
    // The brush never makes land rise by more than half a metre on every metre, here between neighbours and along the diagonal.
    private const int BesideMm = Relief.Cell * 500, DiagonalMm = 5656;
    // Changing a corner changes the land up to the next corners, also along the diagonal.
    private const double Touch = Relief.Cell * 1.4143;

    // One step of the brush. Corners that cannot move stay as they are and the others still move.
    public LandPlan PreviewBrush(LandBrush brush, BuildPoint middle, int size = UsualBrush)
    {
        if (!BrushSizes.Contains(size)) return new([], $"The brush is {string.Join(", ", BrushSizes.SkipLast(1))} or {BrushSizes[^1]} m wide");
        if (!Inside(middle.X, middle.Y)) return new([], "Outside build area");
        // Smoothing looks at the land so many metres around each corner.
        int radius = size / 2, around = Math.Max(12, size / 4), most = Rules.MaxDigging * 1000;
        int half = (radius + around) / Relief.Cell + 2, wide = 2 * half + 1;
        int left = (int)Math.Floor(middle.X / (double)Relief.Cell) - half, low = (int)Math.Floor(middle.Y / (double)Relief.Cell) - half;
        var now = new int[wide * wide];
        for (int k = 0; k < now.Length; k++) now[k] = Land.CornerMm(left + k % wide, low + k / wide);
        var next = (int[])now.Clone();
        var near = Tracks.Select(t => t.Path).Where(p => p.Within(middle.X, middle.Y, radius + Touch)).ToArray();

        // Why the corner closest to the middle stays.
        (long Away, string Why)? stuck = null;
        var changed = new List<int>();
        for (int k = 0; k < now.Length; k++)
        {
            int i = left + k % wide, j = low + k / wide;
            long dx = (long)i * Relief.Cell - middle.X, dy = (long)j * Relief.Cell - middle.Y, away = dx * dx + dy * dy, whole = (long)radius * radius;
            if (away >= whole) continue;
            // The whole step in the middle, less and less towards the edge.
            int step = (int)((StepMm * (whole - away) * (whole - away) + whole * whole / 2) / (whole * whole));
            long wanted = brush switch { LandBrush.Higher => now[k] + step, LandBrush.Lower => now[k] - step, _ => Smooth(k, step) };
            if (wanted == now[k]) continue;
            int natural = Natural.CornerMm(i, j);
            int to = (int)Math.Clamp(wanted, Math.Min((long)natural - most, now[k]), Math.Max((long)natural + most, now[k]));
            string? why = Blocked(i, j, near) ?? (to == now[k] ? $"At most {Rules.MaxDigging} m {(to < natural ? "below" : "above")} the natural land" : null);
            if (why == null) { next[k] = to; changed.Add(k); }
            else if (stuck is not { } known || away < known.Away) stuck = (away, why);
        }
        bool any = changed.Count > 0;
        KeepGentle();
        ImmutableArray<CornerMove> moves = [.. changed.Where(k => next[k] != now[k]).Select(k => new CornerMove(left + k % wide, low + k / wide, now[k], next[k]))];
        if (moves.IsEmpty) return new([], any ? "The land would get too steep" : stuck?.Why ?? "The land is already smooth here");
        if (!Rules.Industry) return new(moves, null);
        long after = moved + moves.Sum(m => Distance(m.I, m.J, m.ToMm) - Distance(m.I, m.J, m.FromMm));
        int steel = SteelIn(after) - SteelIn(moved), have = SteelAtHand;
        return new(moves, steel > have ? TooDear(steel, have) : null, steel, have);

        // Towards the mean height around the corner, but no faster than the other brushes.
        long Smooth(int k, int step)
        {
            long sum = 0;
            int count = 0, reach = around / Relief.Cell;
            for (int b = -reach; b <= reach; b++)
            for (int a = -reach; a <= reach; a++)
            {
                if ((a * a + b * b) * CornerArea > around * around) continue;
                sum += now[k + b * wide + a];
                count++;
            }
            int off = (int)Math.Floor(sum / (double)count + 0.5) - now[k];
            return Math.Abs(off) <= Smoothed ? now[k] : now[k] + Math.Clamp(off, -step, step);
        }

        // Takes back what would make a slope too steep. Corners only ever go back towards the height they had, so this ends.
        void KeepGentle()
        {
            for (bool again = true; again;)
            {
                again = false;
                foreach (int k in changed)
                {
                    int here = next[k];
                    for (int b = -1; b <= 1; b++)
                    for (int a = -1; a <= 1; a++)
                    {
                        if (a == 0 && b == 0) continue;
                        int beside = next[k + b * wide + a], room = a == 0 || b == 0 ? BesideMm : DiagonalMm;
                        if (here > now[k]) here = Math.Max(now[k], Math.Min(here, beside + room));
                        else if (here < now[k]) here = Math.Min(now[k], Math.Max(here, beside - room));
                    }
                    if (here == next[k]) continue;
                    next[k] = here;
                    again = true;
                }
            }
        }
    }

    // Rock and lakes stay as they are. A lake also ends if the land beside it moves.
    private string? Unbuildable(int i, int j)
    {
        if (Natural.Corner(i, j).Rock) return "Rock is in the way";
        for (int b = j - 1; b <= j + 1; b++)
        for (int a = i - 1; a <= i + 1; a++)
            if (Natural.Water.At(a * (double)Relief.Cell, b * (double)Relief.Cell) > 0) return "Water is in the way";
        return null;
    }

    // Why the land has to stay as it is at a corner.
    private string? Blocked(int i, int j, RailPath[] near)
    {
        double x = i * (double)Relief.Cell, y = j * (double)Relief.Cell;
        if (!Inside(x, y)) return "Outside build area";
        if (Yards.FirstOrDefault(s => s.From(x, y) < Touch) is { } yard) return $"Freight yard {yard.Id} is in the way";
        if (near.Any(p => p.Within(x, y, Touch))) return "Track is in the way";
        if (Rifts.FirstOrDefault(r => r.Station == null && double.Hypot(r.StationX - x, r.StationY - y) < Industry.Footprint + Touch) is { } rift) return $"The station of {rift.Kind.Title()} {rift.Id} needs this ground";
        return PlaceAt(x, y) is { } actor ? $"The ground of {actor.Kind.Title()} {actor.Id} is protected" : Unbuildable(i, j);
    }

    // The place whose ground would change with a corner. The land around the corner counts too, because it moves as well.
    private ActorState? PlaceAt(double x, double y)
    {
        foreach (var actor in Industry.Actors)
        {
            const double far = PlaceGround.Farthest + Relief.Cell;
            if (Math.Abs(actor.X - x) > far || Math.Abs(actor.Y - y) > far) continue;
            if (double.Hypot(actor.X - x, actor.Y - y) < Industry.Footprint + Touch) return actor;
            var ground = Industry.GroundOf(actor);
            for (int b = -2; b <= 2; b++)
            for (int a = -2; a <= 2; a++)
                if (ground.Holds(x + a * Relief.Cell / 2, y + b * Relief.Cell / 2)) return actor;
        }
        return null;
    }

    // The sum of all distances of corners from their natural height, in millimetres. It follows from the land.
    private long moved;
    private long Distance(int i, int j, int height) => Math.Abs((long)height - Natural.CornerMm(i, j));

    // The steel that all shaped land together holds, in whole tonnes. An edit costs or gives the difference, so many small edits
    // cost as much as a large one and natural land always gives everything back.
    private static int SteelIn(long millimetres) => (int)Math.Min(int.MaxValue, (millimetres * CornerArea + EarthPerSteel * 1000L - 1) / (EarthPerSteel * 1000L));

    public string? Brush(LandBrush brush, BuildPoint middle, int size = UsualBrush)
    {
        var plan = PreviewBrush(brush, middle, size);
        if (!plan.Valid) return plan.Error;
        // Land that gets closer to its natural height gives steel.
        if (plan.Steel != 0) Industry.Store(Resource.Steel, -plan.Steel);
        SetLand(Land.With(plan.Moves.Select(m => new MovedCorner(m.I, m.J, m.ToMm))));
        return null;
    }

    private void SetLand(Relief land)
    {
        Land = land;
        moved = land.Moved.Sum(m => Distance(m.I, m.J, m.HeightMm));
    }
}
