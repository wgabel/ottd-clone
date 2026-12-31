using System;
using System.Diagnostics;
using Transport.Simulation;

// Turns elapsed real time into whole ticks. The remainder waits for the next frame.
internal sealed class Playback
{
    private readonly Stopwatch clock = Stopwatch.StartNew();
    // The part of a tick that has passed since the last whole one. Drawing uses it to move things between ticks.
    public double Fraction { get; private set; }
    public bool Paused { get; private set; }
    public int Speed { get; private set; } = 1;

    public void Toggle() => Paused = !Paused;
    public void Play(int speed) => (Speed, Paused) = (speed, false);
    // A game that was just opened waits for the player.
    public void Hold() => (Fraction, Paused) = (0, true);

    // Seconds since the last call.
    public double Elapsed()
    {
        double seconds = clock.Elapsed.TotalSeconds;
        clock.Restart();
        return seconds;
    }

    // The ticks that are due after so many seconds. A frame never makes up for more than a quarter of a second.
    public long TicksAfter(double seconds)
    {
        Fraction += Math.Min(seconds, 0.25) * Speed * GameTime.TicksPerSecond;
        // Tolerate binary rounding so that 0.2 s is exactly four ticks.
        long ticks = (long)(Fraction + 1e-9);
        Fraction = Math.Max(0, Fraction - ticks);
        return ticks;
    }
}
