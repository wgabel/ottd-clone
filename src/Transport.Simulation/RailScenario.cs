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

    // How high the mountains are and where they turn to rock, which nobody can build on. A new world chooses the mountains.
    // Without a choice the land is flat.
    public Mountains Mountains { get; init; }
    public int RockHeight { get; init; } = LandShape.DefaultRockHeight;
    public int RockSlope { get; init; } = LandShape.DefaultRockSlope;
    [JsonIgnore] public LandShape Land => new(Mountains, RockHeight, RockSlope);
    // Steepest climb of track in percent, and how many metres track may lie below or above the land.
    public int MaxSlope { get; init; } = 7;
    public int MaxDigging { get; init; } = 6;

    // Every locomotive and wagon takes up this much track.
    public int VehicleLength { get; init; } = 13;
    // The one kind of locomotive so far. Metres per second and centimetres per second squared.
    public int Speed { get; init; } = 10;
    public int Acceleration { get; init; } = 50;
    public int Braking { get; init; } = 100;

    // Whether actors stand on the map, how much steel cities need and what the player starts with. Null means no limit.
    public bool Industry { get; init; }
    public int SteelGoal { get; init; } = 500;
    public int? StartTrack { get; init; }
    public int? StartLocomotives { get; init; }
    public int? StartWagons { get; init; }
    // Seconds a train stands at a station.
    public int StopTime { get; init; } = 5;

    // The first complete game. Bring steel to the city with little track and one locomotive.
    public static RailScenario SteelForTheCity => new() { Industry = true, StartTrack = 5000, StartLocomotives = 1, StartWagons = 3 };

    [JsonIgnore] public double TrackSpacing => Clearance + 0.25;
    // Micrometres per tick, and per tick squared, are whole numbers for every setting.
    [JsonIgnore] public long SpeedUm => Speed * 1_000_000L / GameTime.TicksPerSecond;
    [JsonIgnore] public long AccelerationUm => Acceleration * 10_000L / (GameTime.TicksPerSecond * GameTime.TicksPerSecond);
    [JsonIgnore] public long BrakingUm => Braking * 10_000L / (GameTime.TicksPerSecond * GameTime.TicksPerSecond);

    public RailScenario Validate()
    {
        if (Width is <= 0 || Height is <= 0 || MinTrack <= 0 || MinRadius <= 0 || Snap < 0 || Step <= 0 || StepAngle is <= 0 or > 90 || 90 % StepAngle != 0 || Clearance <= 0)
            throw new ArgumentException("Expected positive dimensions and track parameters, a nonnegative snap and a step angle that divides 90 degrees.");
        if (!Enum.IsDefined(Mountains) || RockHeight <= 0 || RockSlope <= 0 || MaxSlope < 0 || MaxDigging < 0)
            throw new ArgumentException("Expected positive rock limits and a nonnegative slope and digging limit.");
        if (PineForest && Mountains != Mountains.Flat) throw new ArgumentException("Pine Crossing is always flat.");
        if (VehicleLength <= 0 || Speed <= 0 || Acceleration <= 0 || Braking <= 0)
            throw new ArgumentException("Expected positive train parameters.");
        if (SteelGoal <= 0 || StopTime <= 0 || StartTrack < 0 || StartLocomotives < 0 || StartWagons < 0)
            throw new ArgumentException("Expected a positive goal and stop time and nonnegative supplies.");
        if (PineForest && Industry) throw new ArgumentException("Pine Crossing has no actors.");
        // Two trains must not pass through each other within one tick.
        if (2 * SpeedUm >= VehicleLength * 1_000_000L)
            throw new ArgumentException($"Trains of {VehicleLength} m vehicles must be slower than {VehicleLength * GameTime.TicksPerSecond / 2} m/s.");
        return this;
    }
}
