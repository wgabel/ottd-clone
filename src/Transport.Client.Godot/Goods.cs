using System;
using System.Linq;
using Transport.Simulation;

internal static class Goods
{
    public static string Carries(WagonKind kind) => string.Join(", ", Industry.Resources.Where(r => Industry.WagonFor(r) == kind).Select(r => r.Name()));
    public static string Speed(TrainView t) => $"{t.SpeedUm * GameTime.TicksPerSecond * 36 / 10_000_000.0:F0} km/h{(Math.Abs(t.Slope) < 0.05 ? "" : $", {(t.Slope > 0 ? "up" : "down")} {Math.Abs(t.Slope):F1}%")}";
}
