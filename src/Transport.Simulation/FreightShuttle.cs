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
    // Compatibility accessors describe the built-in timber service only.
    public const int PitchMm = 13000;
    public const long WestMm = 54000, EastMm = 234000;
    public static FreightShuttle PineCrossing { get; } =
        new(Transport.World.PineCrossing.Line, RailScenario.Legacy, WestMm, EastMm);
    public static int Cars => RailScenario.Legacy.Cars;
    public static long HalfLengthMm => RailScenario.Legacy.HalfTrainMm;
    public static long SignalOffsetMm => RailScenario.Legacy.SignalMm;
    public static long CycleMs => PineCrossing.leg * 2;
    public RailScenario Rules { get; }
    public RailPath Line { get; }

    private readonly long first, last, run, leg, departure;
    private readonly LoopInterlocking? control;
    private readonly bool blue;
    private readonly Terminal origin, destination;

    internal static FreightShuttle OnBuiltLine(RailPath line, long departure, RailScenario rules, LoopInterlocking? control = null, bool blue = false)
    {
        // Round travel down to a whole millisecond so the consist fits at both ends.
        long distance = line.LengthMm - 2 * rules.HalfTrainMm;
        return new(line, rules, rules.HalfTrainMm, rules.HalfTrainMm + distance / rules.SpeedMps * rules.SpeedMps, Terminal.Start, Terminal.End, departure, control, blue);
    }

    private FreightShuttle(RailPath line, RailScenario rules, long first, long last,
        Terminal origin = Terminal.Sawmill, Terminal destination = Terminal.Depot, long departure = 0, LoopInterlocking? control = null, bool blue = false)
    {
        if (first >= last || first < rules.HalfTrainMm || last + rules.HalfTrainMm > line.LengthMm)
            throw new ArgumentException("Train exceeds track limits.");
        Rules = rules;
        Line = line;
        this.departure = departure;
        this.first = first;
        this.last = last;
        this.origin = origin;
        this.destination = destination;
        run = (last - first) / rules.SpeedMps;
        this.control = control;
        this.blue = blue;
        leg = run + rules.DwellMs;
    }

    public static long CarCentre(long centreMm, int car) => PineCrossing.VehicleCentre(centreMm, car);

    public long VehicleCentre(long centreMm, int car)
    {
        if ((uint)car >= Rules.Cars) throw new ArgumentOutOfRangeException(nameof(car));
        return centreMm + (Rules.Cars - 1L - 2L * car) * PitchMm / 2;
    }

    public TrainPose At(long tickMs)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(tickMs, departure);
        if (control != null) return control.At(tickMs - departure, blue);
        long phase = (tickMs - departure) % (2 * leg);
        bool outward = phase < leg;
        long elapsed = phase % leg;
        int velocity = outward ? Rules.SpeedMps : -Rules.SpeedMps;
        long centre = (outward ? first : last) + velocity * Math.Min(elapsed, run);
        bool moving = elapsed < run;
        return new(centre, moving ? velocity * 1000 : 0,
            outward ? destination : origin, (moving ? run : leg) - elapsed);
    }
}
