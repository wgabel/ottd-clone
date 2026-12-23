using Transport.World;

namespace Transport.Simulation;

public enum Terminal { Sawmill, Depot }
public readonly record struct TrainPose(long CentreMm, int SpeedMmPerSecond, Terminal Terminal, long UntilChangeMs)
{
    public bool Stopped => SpeedMmPerSecond == 0;
}

// A reversible freight working. The engine pulls outward and pushes on return.
// Queries have no side effects. One cycle is two journeys and two terminal stops.
public sealed class FreightShuttle
{
    public static FreightShuttle PineCrossing { get; } = new(Transport.World.PineCrossing.Line);
    public const int Cars = 5, PitchMm = 13000, HalfLengthMm = Cars * PitchMm / 2;
    public const long WestMm = 54000, EastMm = 234000;
    private const int Speed = 10; // mm per millisecond
    private const long RunMs = (EastMm - WestMm) / Speed, DwellMs = 3000;
    private const long LegMs = RunMs + DwellMs;
    public const long CycleMs = 2 * LegMs;
    public RailPath Line { get; }

    private FreightShuttle(RailPath line)
    {
        if (WestMm < HalfLengthMm || EastMm + HalfLengthMm > line.LengthMm)
            throw new ArgumentException("Train exceeds track limits.");
        Line = line;
    }

    public static long CarCentre(long centreMm, int car)
    {
        if ((uint)car >= Cars) throw new ArgumentOutOfRangeException(nameof(car));
        return centreMm + (Cars / 2 - car) * PitchMm;
    }

    public TrainPose At(long tickMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(tickMs);
        long phase = tickMs % CycleMs;
        bool outward = phase < LegMs;
        long elapsed = phase % LegMs;
        int velocity = outward ? Speed : -Speed;
        long centre = (outward ? WestMm : EastMm) + velocity * Math.Min(elapsed, RunMs);
        bool moving = elapsed < RunMs;
        return new(centre, moving ? velocity * 1000 : 0,
            outward ? Terminal.Depot : Terminal.Sawmill, (moving ? RunMs : LegMs) - elapsed);
    }
}
