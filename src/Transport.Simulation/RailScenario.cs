using System.Text.Json.Serialization;
using Transport.World;

namespace Transport.Simulation;

// Authored world, infrastructure and service parameters. Distances are metres unless named Mm.
// Null dimensions leave the corresponding axis open within the integer coordinate representation.
public sealed record RailScenario
{
    public int? Width { get; init; }
    public int? Height { get; init; }
    public bool TimberLine { get; init; }
    public int Snap { get; init; } = 4;
    public int MinTrack { get; init; } = 8;
    public int MinRadius { get; init; } = 30;
    public int Clearance { get; init; } = 6;
    public int JunctionLead { get; init; } = 30;
    public int LoopStraight { get; init; } = 90;
    public int Cars { get; init; } = 5;
    public int SpeedMps { get; init; } = 10;
    public int DwellMs { get; init; } = 3000;
    public int TravelMarginMm { get; init; }
    public int EndMargin { get; init; } = 8;
    public int PreferredBend { get; init; } = 30;
    public bool FixedLoop { get; init; }
    public int TimberClearance { get; init; } = 11;

    // The Pine Crossing demos and their reference timings use the original layout and dispatch policy.
    public static RailScenario Legacy { get; } = new()
    {
        Width = PineCrossing.HalfWidth * 2, Height = PineCrossing.HalfHeight * 2,
        TimberLine = true, TimberClearance = 11, Snap = 4, MinTrack = 8, MinRadius = 30,
        Clearance = 6, JunctionLead = 30, LoopStraight = 90, PreferredBend = 30,
        Cars = 5, SpeedMps = 10, DwellMs = 3000, TravelMarginMm = 10000, EndMargin = 15, FixedLoop = true
    };

    [JsonIgnore] public long HalfTrainMm => (long)Cars * FreightShuttle.PitchMm / 2;
    [JsonIgnore] public long SignalMm => HalfTrainMm + Math.Max(3500, SpeedMps);
    [JsonIgnore] public long MinimumRouteMm => 2 * HalfTrainMm + Math.Max(TravelMarginMm, SpeedMps);
    [JsonIgnore] public long RefugeMm => Math.Max(LoopStraight * 1000L, 2 * SignalMm + 2000);
    [JsonIgnore] public double TrackSpacing => Clearance + 0.25;

    public RailScenario Validate()
    {
        if (Width is <= 0 || Height is <= 0 || MinTrack <= 0 || MinRadius <= 0 || Snap < 0 ||
            JunctionLead <= 0 || Clearance <= 0 || TimberClearance <= 0 || LoopStraight <= 0 ||
            Cars <= 0 || SpeedMps <= 0 || SpeedMps > int.MaxValue / 1000 || DwellMs < 0 ||
            TravelMarginMm < 0 || EndMargin <= 0 || PreferredBend <= 0)
            throw new ArgumentException("Expected positive dimensions and train parameters, nonnegative snap, margins and dwell.");
        return this;
    }
}
