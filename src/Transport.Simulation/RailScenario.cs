using System.Text.Json.Serialization;
using Transport.World;

namespace Transport.Simulation;

// The single clock of the game. Everything that changes over time happens on a tick.
public static class GameTime
{
    public const int TicksPerSecond = 20;
}

// Authored world and construction parameters in metres.
// Null dimensions leave the corresponding axis open within the integer coordinate representation.
public sealed record RailScenario
{
    public int? Width { get; init; }
    public int? Height { get; init; }
    // Marks worlds that began as Pine Crossing. Affects planted scenery only.
    public bool PineForest { get; init; }
    // How far a chosen point may be from the track or signal it refers to.
    public int Snap { get; init; } = 4;
    public int MinTrack { get; init; } = 8;
    public int MinRadius { get; init; } = 30;
    public int Clearance { get; init; } = 6;
    // Straight and curved track comes in whole steps of this length. In open ground it leaves in steps of this angle, in degrees.
    public int Step { get; init; } = 10;
    public int StepAngle { get; init; } = 15;
    // Distance between the middles of tracks that are laid beside each other. A whole step keeps their ends in line with other track.
    public int Beside { get; init; } = 10;

    // How high the mountains are and where they turn to rock, which nobody can build on. A new world chooses the mountains.
    // Without a choice the land is flat.
    public Mountains Mountains { get; init; }
    public int RockHeight { get; init; } = LandShape.DefaultRockHeight;
    public int RockSlope { get; init; } = LandShape.DefaultRockSlope;
    // How high all land is in percent of its design: mountains, hills, the plain and ravines alike.
    // Craters are as deep in every world.
    public int LandHeight { get; init; } = 200;
    // How much of the plain lakes cover. Nobody can build on them.
    public Lakes Lakes { get; init; }
    // How many craters the land has. Track may cross them within the limits below.
    public CraterAmount Craters { get; init; }
    // How much of the plain rises into gentle hills.
    public HillAmount Hills { get; init; }
    // How many ravines lead from the mountains into the plain. Track goes around them.
    public RavineAmount Ravines { get; init; }
    [JsonIgnore] public LandShape Land => new(Mountains, RockHeight, RockSlope, Lakes, Craters, Hills, Ravines, LandHeight);
    // Steepest climb of track in percent, and how many metres track may lie below the land. Up to as many above the land it lies on a
    // bank, and higher than that on a bridge.
    public int MaxSlope { get; init; } = 20;
    public int MaxDigging { get; init; } = 12;
    // Least height between the rails of two tracks when one passes over the other, in metres.
    public int Headroom { get; init; } = 5;

    // Every locomotive and wagon takes up this much track.
    public int VehicleLength { get; init; } = 13;
    // No train is faster than this, whatever its locomotive can do. Metres per second and centimetres per second squared.
    public int Speed { get; init; } = 10;
    public int Acceleration { get; init; } = 50;
    public int Braking { get; init; } = 100;
    // How much of a slope a train feels, in percent. At 100 weight pulls it back as in nature.
    public int SlopeWeight { get; init; } = 15;

    // Whether places and a city stand on the map. Only then is there energy, which engines, storages and track use.
    public bool Industry { get; init; }
    // Energy in the first storage, as coal.
    public int StartEnergy { get; init; } = 100;
    // Seconds a train stands at a yard.
    public int StopTime { get; init; } = 5;

    // The complete game.
    public static RailScenario Complete => new() { Industry = true, Speed = 60 };

    [JsonIgnore] public double TrackSpacing => Clearance + 0.25;
    // Micrometres per tick, and per tick squared, are whole numbers for every setting.
    [JsonIgnore] public long SpeedUm => Speed * 1_000_000L / GameTime.TicksPerSecond;
    [JsonIgnore] public long AccelerationUm => Acceleration * 10_000L / (GameTime.TicksPerSecond * GameTime.TicksPerSecond);
    [JsonIgnore] public long BrakingUm => Braking * 10_000L / (GameTime.TicksPerSecond * GameTime.TicksPerSecond);

    public RailScenario Validate()
    {
        if (Width is <= 0 || Height is <= 0 || MinTrack <= 0 || MinRadius <= 0 || Snap < 0 || Step <= 0 || StepAngle is <= 0 or > 90 || 90 % StepAngle != 0 || Clearance <= 0)
            throw new ArgumentException("Expected positive dimensions and track parameters, a nonnegative snap and a step angle that divides 90 degrees.");
        if (Beside <= TrackSpacing) throw new ArgumentException($"Tracks beside each other must be more than {TrackSpacing} m apart, which is the clearance and a little more.");
        if (!Enum.IsDefined(Mountains) || RockHeight <= 0 || RockSlope <= 0 || LandHeight is < 1 or > 1000 || SlopeWeight < 0 || MaxSlope < 0 || MaxDigging < 0)
            throw new ArgumentException("Expected positive rock limits, a land height from 1 to 1000% and a nonnegative slope weight, slope and digging limit.");
        if (Headroom <= 0) throw new ArgumentException("Expected a positive headroom.");
        if (!Enum.IsDefined(Lakes)) throw new ArgumentException("Expected a known amount of lakes.");
        if (!Enum.IsDefined(Craters)) throw new ArgumentException("Expected a known amount of craters.");
        if (!Enum.IsDefined(Hills)) throw new ArgumentException("Expected a known amount of hills.");
        if (!Enum.IsDefined(Ravines)) throw new ArgumentException("Expected a known amount of ravines.");
        if (PineForest && Hills != HillAmount.None) throw new ArgumentException("Pine Crossing has no hills.");
        if (PineForest && Lakes != Lakes.None) throw new ArgumentException("Pine Crossing has no lakes.");
        if (PineForest && Mountains != Mountains.Flat) throw new ArgumentException("Pine Crossing is always flat.");
        if (VehicleLength <= 0 || Speed <= 0 || Acceleration <= 0 || Braking <= 0)
            throw new ArgumentException("Expected positive train parameters.");
        if (StopTime <= 0 || StartEnergy is < 0 or > Railway.StorageHolds) throw new ArgumentException($"Expected a positive stop time and at most {Railway.StorageHolds} energy at the start.");
        if (PineForest && Industry) throw new ArgumentException("Pine Crossing has no actors.");
        // Two trains must not pass through each other within one tick.
        if (2 * SpeedUm >= VehicleLength * 1_000_000L)
            throw new ArgumentException($"Trains of {VehicleLength} m vehicles must be slower than {VehicleLength * GameTime.TicksPerSecond / 2} m/s.");
        return this;
    }
}
