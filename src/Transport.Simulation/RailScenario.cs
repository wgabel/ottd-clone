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
    // How much of the plain lakes cover. Nobody can build on them.
    public Lakes Lakes { get; init; }
    // How many craters the land has. Track may cross them within the limits below.
    public CraterAmount Craters { get; init; }
    // How much of the plain rises into gentle hills.
    public HillAmount Hills { get; init; }
    // How many ravines lead from the mountains into the plain. Track goes around them.
    public RavineAmount Ravines { get; init; }
    // How many Rifts the complete game has. A new world chooses it.
    public RiftAmount Rifts { get; init; }
    [JsonIgnore] public LandShape Land => new(Mountains, RockHeight, RockSlope, Lakes, Craters, Hills, Ravines);
    // Steepest climb of track in percent, and how many metres track may lie below or above the land.
    public int MaxSlope { get; init; } = 7;
    public int MaxDigging { get; init; } = 6;

    // Every locomotive and wagon takes up this much track.
    public int VehicleLength { get; init; } = 13;
    // The usual locomotive. Metres per second and centimetres per second squared.
    public int Speed { get; init; } = 10;
    public int Acceleration { get; init; } = 50;
    public int Braking { get; init; } = 100;

    // Whether actors stand on the map. Only then do track and wagons cost steel and do locomotives need coal.
    public bool Industry { get; init; }
    // How many People cards the player has to play.
    public int PeopleGoal { get; init; } = 10;
    // Tonnes at the player's homestead.
    public int StartFood { get; init; } = 60;
    public int StartCoal { get; init; } = 40;
    public int StartSteel { get; init; } = 40;
    public int StartScrap { get; init; } = 30;
    // Spare parts besides the first line and its train. Metres of track, locomotives, and wagons of each kind.
    public int StartTrack { get; init; }
    public int StartLocomotives { get; init; }
    public int StartWagons { get; init; }
    // The most wagons in one train before any cards. Null means no limit.
    public int? WagonLimit { get; init; }
    // Seconds a train stands at a yard.
    public int StopTime { get; init; } = 5;

    // The complete game. Trade from a homestead of your own up to people for every place.
    public static RailScenario Reconstruction => new() { Industry = true, WagonLimit = 8, Speed = 20 };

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
        if (!Enum.IsDefined(Mountains) || RockHeight <= 0 || RockSlope <= 0 || MaxSlope < 0 || MaxDigging < 0)
            throw new ArgumentException("Expected positive rock limits and a nonnegative slope and digging limit.");
        if (!Enum.IsDefined(Lakes)) throw new ArgumentException("Expected a known amount of lakes.");
        if (!Enum.IsDefined(Craters)) throw new ArgumentException("Expected a known amount of craters.");
        if (!Enum.IsDefined(Hills)) throw new ArgumentException("Expected a known amount of hills.");
        if (!Enum.IsDefined(Ravines)) throw new ArgumentException("Expected a known amount of ravines.");
        if (PineForest && Hills != HillAmount.None) throw new ArgumentException("Pine Crossing has no hills.");
        if (PineForest && Lakes != Lakes.None) throw new ArgumentException("Pine Crossing has no lakes.");
        if (PineForest && Mountains != Mountains.Flat) throw new ArgumentException("Pine Crossing is always flat.");
        if (VehicleLength <= 0 || Speed <= 0 || Acceleration <= 0 || Braking <= 0)
            throw new ArgumentException("Expected positive train parameters.");
        if (PeopleGoal <= 0 || StopTime <= 0 || WagonLimit <= 0 || new[] { StartFood, StartCoal, StartSteel, StartScrap, StartTrack, StartLocomotives, StartWagons }.Any(n => n is < 0 or > 1_000_000))
            throw new ArgumentException("Expected a positive goal, stop time and wagon limit and nonnegative supplies of at most 1000000.");
        if (!Enum.IsDefined(Rifts)) throw new ArgumentException("Expected a known amount of Rifts.");
        if (Industry && Rifts == RiftAmount.None && PeopleGoal > 10) throw new ArgumentException("A city needs strange goods after 10 steps. Choose Rifts or a goal of at most 10.");
        if (Rifts != RiftAmount.None && !Industry) throw new ArgumentException("Only the complete game has Rifts.");
        if (PineForest && Industry) throw new ArgumentException("Pine Crossing has no actors.");
        // Two trains must not pass through each other within one tick.
        if (2 * SpeedUm >= VehicleLength * 1_000_000L)
            throw new ArgumentException($"Trains of {VehicleLength} m vehicles must be slower than {VehicleLength * GameTime.TicksPerSecond / 2} m/s.");
        return this;
    }
}
