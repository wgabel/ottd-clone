using System.Text.Json.Serialization;
using Transport.World;

namespace Transport.Simulation;

// The single clock of the game. Everything that changes over time happens on a tick.
public static class GameTime
{
    public const int TicksPerSecond = 20;
}

// Authored world, infrastructure and service parameters. Distances are metres unless named Mm.
// Null dimensions leave the corresponding axis open within the integer coordinate representation.
public sealed record RailScenario
{
    public const int PitchMm = 13000;

    public int? Width { get; init; }
    public int? Height { get; init; }
    // Marks worlds that began as Pine Crossing. Affects planted scenery only.
    public bool PineForest { get; init; }
    public int Snap { get; init; } = 4;
    public int MinTrack { get; init; } = 8;
    public int MinRadius { get; init; } = 30;
    public int Clearance { get; init; } = 6;
    public int JunctionLead { get; init; } = 30;
    public int LoopStraight { get; init; } = 90;
    public int Cars { get; init; } = 5;
    public int SpeedMps { get; init; } = 10;
    public int DwellTicks { get; init; } = 3 * GameTime.TicksPerSecond;
    public int EndMargin { get; init; } = 8;
    public int PreferredBend { get; init; } = 30;

    // Whole millimetres per tick keep positions exact.
    [JsonIgnore] public long StepMm => SpeedMps * (1000L / GameTime.TicksPerSecond);
    [JsonIgnore] public long HalfTrainMm => (long)Cars * PitchMm / 2;
    [JsonIgnore] public long SignalMm => HalfTrainMm + Math.Max(3500, StepMm);
    [JsonIgnore] public long MinimumRouteMm => 2 * HalfTrainMm + StepMm;
    [JsonIgnore] public long RefugeMm => Math.Max(LoopStraight * 1000L, 2 * SignalMm + 2000);
    [JsonIgnore] public double TrackSpacing => Clearance + 0.25;

    // Vehicle 0 leads towards the end of the route.
    public long VehicleCentre(long centreMm, int car)
    {
        if ((uint)car >= Cars) throw new ArgumentOutOfRangeException(nameof(car));
        return centreMm + (Cars - 1L - 2L * car) * PitchMm / 2;
    }

    public RailScenario Validate()
    {
        if (Width is <= 0 || Height is <= 0 || MinTrack <= 0 || MinRadius <= 0 || Snap < 0 ||
            JunctionLead <= 0 || Clearance <= 0 || LoopStraight <= 0 ||
            Cars <= 0 || SpeedMps <= 0 || SpeedMps > int.MaxValue / 1000 || DwellTicks < 0 ||
            EndMargin <= 0 || PreferredBend <= 0)
            throw new ArgumentException("Expected positive dimensions and train parameters, nonnegative snap, margins and dwell.");
        return this;
    }
}
