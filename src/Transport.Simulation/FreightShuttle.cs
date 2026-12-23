using Transport.World;

namespace Transport.Simulation;

public enum Terminal { Sawmill, Depot, Start, End }
public readonly record struct TrainPose(long CentreMm, int SpeedMmPerSecond, Terminal Terminal, long UntilChangeMs)
{
    public bool WaitingForSignal { get; init; }
    public Terminal? ClearedExit { get; init; }
    public bool Stopped => SpeedMmPerSecond == 0;
}

// A reversible freight working. The engine pulls outward and pushes on return.
// Queries have no side effects. One cycle is two journeys and two terminal stops.
public sealed class FreightShuttle
{
    public static FreightShuttle PineCrossing { get; } = new(Transport.World.PineCrossing.Line);
    public const int Cars = 5, PitchMm = 13000, HalfLengthMm = Cars * PitchMm / 2;
    public const long WestMm = 54000, EastMm = 234000;
    internal const int Speed = 10; // mm per millisecond
    public const int SignalOffsetMm = 36000;
    internal const int DwellMs = 3000;
    private const long RunMs = (EastMm - WestMm) / Speed;
    private const long LegMs = RunMs + DwellMs;
    public const long CycleMs = 2 * LegMs;
    public RailPath Line { get; }

    private readonly long first, last, run, leg, departure;
    private readonly LoopInterlocking? control;
    private readonly bool blue;
    private readonly Terminal origin, destination;

    internal static FreightShuttle OnBuiltLine(RailPath line, long departure, LoopInterlocking? control = null, bool blue = false)
    {
        // Round travel down to a whole millisecond, leaving at most 9 mm extra at the far end.
        long distance = line.LengthMm - 2 * HalfLengthMm;
        return new(line, HalfLengthMm, HalfLengthMm + distance / Speed * Speed, Terminal.Start, Terminal.End, departure, control, blue);
    }

    private FreightShuttle(RailPath line, long first = WestMm, long last = EastMm,
        Terminal origin = Terminal.Sawmill, Terminal destination = Terminal.Depot, long departure = 0, LoopInterlocking? control = null, bool blue = false)
    {
        if (first >= last || first < HalfLengthMm || last + HalfLengthMm > line.LengthMm)
            throw new ArgumentException("Train exceeds track limits.");
        Line = line;
        this.departure = departure;
        this.first = first;
        this.last = last;
        this.origin = origin;
        this.destination = destination;
        run = (last - first) / Speed;
        this.control = control;
        this.blue = blue;
        leg = run + DwellMs;
    }

    public static long CarCentre(long centreMm, int car)
    {
        if ((uint)car >= Cars) throw new ArgumentOutOfRangeException(nameof(car));
        return centreMm + (Cars / 2 - car) * PitchMm;
    }

    public TrainPose At(long tickMs)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(tickMs, departure);
        if (control != null) return control.At(tickMs - departure, blue);
        long phase = (tickMs - departure) % (2 * leg);
        bool outward = phase < leg;
        long elapsed = phase % leg;
        int velocity = outward ? Speed : -Speed;
        long centre = (outward ? first : last) + velocity * Math.Min(elapsed, run);
        bool moving = elapsed < run;
        return new(centre, moving ? velocity * 1000 : 0,
            outward ? destination : origin, (moving ? run : leg) - elapsed);
    }
}
