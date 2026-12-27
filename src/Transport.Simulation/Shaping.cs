using System.Collections.Immutable;
using Transport.World;

namespace Transport.Simulation;

// One corner of the land and its height before and after.
public readonly record struct CornerMove(int I, int J, int FromMm, int ToMm);

// What moving earth would change, or why it cannot be done. Outline runs once around the rectangle, with the new heights.
// Steel is the price in tonnes, or what comes back if it is negative. SteelAtHand lies at the yards that would pay.
public sealed record LandPlan(ImmutableArray<CornerMove> Moves, ImmutableArray<(int X, int Y, int HeightMm)> Outline, string? Error, int Steel = 0, int SteelAtHand = 0)
{
    public bool Valid => Error is null;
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
    // The edges of shaped land rise or fall by half a metre on every metre, which is gentler than any rock of the plain.
    private const int EdgeMm = 500;
    // A side of the rectangle in metres, and rings of corners around it. They only keep one command small.
    public const int LongestShape = 512;
    private const int MostRings = 64;
    // Changing a corner changes the land up to the next corners, also along the diagonal.
    private const double Touch = Relief.Cell * 1.4143;

    // The rectangle between two places, in corners of the land.
    private readonly record struct Patch(int Left, int Bottom, int Right, int Top)
    {
        // How many corners a corner lies outside, 0 on the border and inside.
        public (int Across, int Along) Out(int i, int j) => (Math.Max(0, Math.Max(Left - i, i - Right)), Math.Max(0, Math.Max(Bottom - j, j - Top)));
        public int Ring(int i, int j) => Out(i, j) is var (a, b) ? Math.Max(a, b) : 0;
        public double Metres(int i, int j) => Out(i, j) is var (a, b) ? double.Hypot(a, b) * Relief.Cell : 0;

        // All corners inside, or those of one ring around it, row by row.
        public IEnumerable<(int I, int J)> Corners(int ring)
        {
            for (int j = Bottom - ring; j <= Top + ring; j++)
            {
                bool whole = ring == 0 || j == Bottom - ring || j == Top + ring;
                for (int i = Left - ring; i <= Right + ring; i += whole ? 1 : Right - Left + 2 * ring) yield return (i, j);
            }
        }

        // Once around the border, and back to the first corner.
        public IEnumerable<(int I, int J)> Border()
        {
            for (int i = Left; i < Right; i++) yield return (i, Bottom);
            for (int j = Bottom; j < Top; j++) yield return (Right, j);
            for (int i = Right; i > Left; i--) yield return (i, Top);
            for (int j = Top; j >= Bottom; j--) yield return (Left, j);
        }
    }

    private (Patch Patch, string? Error) PatchOf(BuildPoint from, BuildPoint to)
    {
        static int Nearest(int metres) => (int)Math.Floor(metres / (double)Relief.Cell + 0.5);
        var patch = new Patch(Nearest(Math.Min(from.X, to.X)), Nearest(Math.Min(from.Y, to.Y)), Nearest(Math.Max(from.X, to.X)), Nearest(Math.Max(from.Y, to.Y)));
        string? error = !Inside(from.X, from.Y) || !Inside(to.X, to.Y) ? "Outside build area" :
            patch.Left == patch.Right || patch.Bottom == patch.Top ? $"Drag at least {Relief.Cell} m far and wide" :
            Math.Max((long)patch.Right - patch.Left, (long)patch.Top - patch.Bottom) * Relief.Cell > LongestShape ? $"At most {LongestShape} m long and wide at once" : null;
        return (patch, error);
    }

    // The land in the rectangle gets the height that it has at the first place, and so many metres more. Around it the land
    // is cut or filled until the edge meets it.
    public LandPlan PreviewLevel(BuildPoint from, BuildPoint to, int metres = 0)
    {
        var (patch, error) = PatchOf(from, to);
        if (error != null) return new([], [], error);
        long level = Land.HeightMm((double)from.X, from.Y) + metres * 1000L;
        if (Math.Abs(level) > int.MaxValue / 2) return new([], [], "Too far from the natural land");
        var moves = new Dictionary<(int I, int J), CornerMove>();
        string? steep = null;
        foreach (var (i, j) in patch.Corners(0)) error ??= Unbuildable(i, j) ?? Move(i, j, level);
        for (int ring = 1; error == null; ring++)
        {
            int before = moves.Count;
            foreach (var (i, j) in patch.Corners(ring))
            {
                // Goes on only from corners that had to move. Where the edge has met the land, nothing changes any more.
                if (!Beside(i, j)) continue;
                long room = (long)Math.Round(patch.Metres(i, j) * EdgeMm), here = Land.CornerMm(i, j), wanted = Math.Clamp(here, level - room, level + room);
                if (wanted != here) error ??= Unbuildable(i, j) ?? Move(i, j, wanted);

                bool Beside(int x, int y)
                {
                    for (int b = y - 1; b <= y + 1; b++)
                    for (int a = x - 1; a <= x + 1; a++)
                        if (patch.Ring(a, b) == ring - 1 && moves.ContainsKey((a, b))) return true;
                    return false;
                }
            }
            if (moves.Count == before) break;
            if (ring == MostRings) steep = "The land is too steep here for an edge to meet it";
            if (steep != null) break;
        }
        return Planned(patch, moves, error ?? steep ?? (moves.Count == 0 ? "The land is already level here" : null), (_, _) => (int)level);

        string? Move(int i, int j, long to)
        {
            int here = Land.CornerMm(i, j);
            if (here != to) moves[(i, j)] = new(i, j, here, (int)to);
            long above = to - Natural.CornerMm(i, j);
            return Math.Abs(above) > Rules.MaxDigging * 1000L ? $"More than {Rules.MaxDigging} m {(above < 0 ? "below" : "above")} the natural land" : null;
        }
    }

    // The land in the rectangle gets its natural height again. Around it nothing stays farther from the natural land than an
    // edge allows, so no wall is left behind. It never moves a corner that is natural already.
    public LandPlan PreviewRestore(BuildPoint from, BuildPoint to)
    {
        var (patch, error) = PatchOf(from, to);
        if (error != null) return new([], [], error);
        var moves = new Dictionary<(int I, int J), CornerMove>();
        // No land is farther than this from its natural height.
        int rings = (int)Math.Min(MostRings, (Rules.MaxDigging * 1000L + EdgeMm * Relief.Cell - 1) / (EdgeMm * Relief.Cell));
        for (int ring = 0; ring <= rings; ring++)
            foreach (var (i, j) in patch.Corners(ring))
            {
                long natural = Natural.CornerMm(i, j), here = Land.CornerMm(i, j), room = (long)Math.Round(patch.Metres(i, j) * EdgeMm);
                long wanted = natural + Math.Clamp(here - natural, -room, room);
                if (wanted != here) moves[(i, j)] = new(i, j, (int)here, (int)wanted);
            }
        return Planned(patch, moves, moves.Count == 0 ? "Nobody has shaped the land here" : null, Natural.CornerMm);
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

    // Looks for what stands on the moved land and adds the price.
    private LandPlan Planned(Patch patch, Dictionary<(int I, int J), CornerMove> moves, string? error, Func<long, long, int> height)
    {
        ImmutableArray<CornerMove> all = [.. moves.Values.OrderBy(m => m.J).ThenBy(m => m.I)];
        var plan = new LandPlan(all, [.. patch.Border().Select(c => (c.I * Relief.Cell, c.J * Relief.Cell, height(c.I, c.J)))], error ?? InTheWay(all));
        if (!Rules.Industry || all.IsEmpty) return plan;
        long after = moved + all.Sum(m => Distance(m.I, m.J, m.ToMm) - Distance(m.I, m.J, m.FromMm));
        int steel = SteelIn(after) - SteelIn(moved), have = YardsFrom(TrackNear(plan)).Sum(y => y.Stock[(int)Resource.Steel]);
        return plan with { Steel = steel, SteelAtHand = have, Error = plan.Error ?? (steel > have ? TooDear(steel, have) : null) };
    }

    private string? InTheWay(ImmutableArray<CornerMove> moves)
    {
        if (moves.IsEmpty) return null;
        double left = moves.Min(m => m.I) * (double)Relief.Cell, right = moves.Max(m => m.I) * (double)Relief.Cell, low = moves[0].J * (double)Relief.Cell, high = moves[^1].J * (double)Relief.Cell;
        double reach = double.Hypot(right - left, high - low) / 2 + Touch;
        RailPath[] near = [.. Tracks.Select(t => t.Path).Where(p => p.Within((left + right) / 2, (low + high) / 2, reach))];
        foreach (var m in moves)
        {
            double x = m.I * (double)Relief.Cell, y = m.J * (double)Relief.Cell;
            if (!Inside(x, y)) return "Outside build area";
            if (Yards.FirstOrDefault(s => s.From(x, y) < Touch) is { } yard) return $"Freight yard {yard.Id} is in the way";
            if (near.Any(p => p.Within(x, y, Touch))) return "Track is in the way";
            if (Industry.Actors.FirstOrDefault(a => double.Hypot(a.X - x, a.Y - y) < Industry.Footprint + Touch) is { } actor) return $"{actor.Kind.Title()} {actor.Id} is in the way";
        }
        return null;
    }

    // The sum of all distances of corners from their natural height, in millimetres. It follows from the land.
    private long moved;
    private long Distance(int i, int j, int height) => Math.Abs((long)height - Natural.CornerMm(i, j));

    // The steel that all shaped land together holds, in whole tonnes. An edit costs or gives the difference, so many small edits
    // cost as much as a large one and natural land always gives everything back.
    private static int SteelIn(long millimetres) => (int)Math.Min(int.MaxValue, (millimetres * CornerArea + EarthPerSteel * 1000L - 1) / (EarthPerSteel * 1000L));

    // Land is not connected to anything, so the track nearest to it says which yards pay.
    private IEnumerable<int> TrackNear(LandPlan plan)
    {
        if (Tracks.IsEmpty) return [];
        double x = (plan.Outline.Min(p => p.X) + (double)plan.Outline.Max(p => p.X)) / 2, y = (plan.Outline.Min(p => p.Y) + (double)plan.Outline.Max(p => p.Y)) / 2;
        return [Enumerable.Range(0, Tracks.Length).MinBy(i => Tracks[i].Path.Nearest(x, y).Distance)];
    }

    public string? Level(BuildPoint from, BuildPoint to, int metres = 0) => Shape(PreviewLevel(from, to, metres));
    public string? RestoreLand(BuildPoint from, BuildPoint to) => Shape(PreviewRestore(from, to));

    private string? Shape(LandPlan plan)
    {
        if (!plan.Valid) return plan.Error;
        if (plan.Steel > 0) TakeSteel(YardsFrom(TrackNear(plan)), plan.Steel);
        else if (plan.Steel < 0)
        {
            // Without a yard it becomes spare track, like the steel of removed track.
            int[] track = [.. TrackNear(plan)];
            if (track.Length > 0 && YardsFrom(track).Length > 0) TakeSteelBack(track[0], -plan.Steel);
            else Industry.SpareTrackMm += -plan.Steel * TrackPerSteel;
        }
        SetLand(Land.With(plan.Moves.Select(m => new MovedCorner(m.I, m.J, m.ToMm))));
        return null;
    }

    private void SetLand(Relief land)
    {
        Land = land;
        moved = land.Moved.Sum(m => Distance(m.I, m.J, m.HeightMm));
    }
}
