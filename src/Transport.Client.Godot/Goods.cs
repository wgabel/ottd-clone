using System;
using Transport.Simulation;

// Words that several windows share.
internal static class Goods
{
    public static string Speed(TrainView t) => $"{Kmh(t.SpeedUm)} km/h{(Math.Abs(t.Slope) < 0.05 ? "" : $", {(t.Slope > 0 ? "up" : "down")} {Math.Abs(t.Slope):F1}%")}";
    public static string Kmh(long um) => $"{um * GameTime.TicksPerSecond * 36 / 10_000_000.0:F0}";
}
