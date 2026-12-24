using System.Text.Json.Serialization;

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
    // Joined tracks may run closer than the clearance only this far from their junction.
    public int JunctionLead { get; init; } = 30;

    // Every locomotive and wagon takes up this much track.
    public int VehicleLength { get; init; } = 13;
    // The one kind of locomotive so far. Metres per second and centimetres per second squared.
    public int Speed { get; init; } = 10;
    public int Acceleration { get; init; } = 50;
    public int Braking { get; init; } = 100;

    [JsonIgnore] public double TrackSpacing => Clearance + 0.25;
    // Micrometres per tick, and per tick squared, are whole numbers for every setting.
    [JsonIgnore] public long SpeedUm => Speed * 1_000_000L / GameTime.TicksPerSecond;
    [JsonIgnore] public long AccelerationUm => Acceleration * 10_000L / (GameTime.TicksPerSecond * GameTime.TicksPerSecond);
    [JsonIgnore] public long BrakingUm => Braking * 10_000L / (GameTime.TicksPerSecond * GameTime.TicksPerSecond);

    public RailScenario Validate()
    {
        if (Width is <= 0 || Height is <= 0 || MinTrack <= 0 || MinRadius <= 0 || Snap < 0 || JunctionLead <= 0 || Clearance <= 0)
            throw new ArgumentException("Expected positive dimensions and track parameters and a nonnegative snap.");
        if (VehicleLength <= 0 || Speed <= 0 || Acceleration <= 0 || Braking <= 0)
            throw new ArgumentException("Expected positive train parameters.");
        // Two trains must not pass through each other within one tick.
        if (2 * SpeedUm >= VehicleLength * 1_000_000L)
            throw new ArgumentException($"Trains of {VehicleLength} m vehicles must be slower than {VehicleLength * GameTime.TicksPerSecond / 2} m/s.");
        return this;
    }
}
