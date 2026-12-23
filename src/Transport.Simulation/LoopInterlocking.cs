using Transport.World;


namespace Transport.Simulation;

// Two opposing services on a single centered loop. Each train owns its approach
// until its entire consist fits inside the parallel section.
// Compute the release events directly, so queries never advance a mutable clock.
internal sealed class LoopInterlocking
{
    private readonly record struct Journey(long Run, long Delay, int DwellMs)
    {
        public long Approach => Run / 2;
        public long Exit => Run - Approach;
        public long FirstArrival => Delay + Approach;
        public long Turnaround => Run + DwellMs + Delay;
    }

    private readonly int Speed;
    private readonly long HalfLengthMm, SignalOffsetMm;
    private readonly Journey red, blue;
    private readonly long firstRelease, interval;

    public LoopInterlocking(RailPath loop, RailPath straight, int blueDelayMs, RailScenario rules)
    {
        Speed = rules.SpeedMps;
        HalfLengthMm = rules.HalfTrainMm;
        SignalOffsetMm = rules.SignalMm;
        red = new((loop.LengthMm - 2 * HalfLengthMm) / Speed, 0, rules.DwellMs);
        blue = new((straight.LengthMm - 2 * HalfLengthMm) / Speed, blueDelayMs, rules.DwellMs);
        firstRelease = Math.Max(red.FirstArrival, blue.FirstArrival);
        interval = Math.Max(red.Turnaround, blue.Turnaround);
    }

    public TrainPose At(long elapsed, bool opposing)
    {
        var trip = opposing ? blue : red;
        long fromRelease = elapsed - firstRelease;
        bool forward = !opposing;
        long travelled, remaining;
        bool waiting = false, moving = false, cleared = false;

        if (fromRelease < 0)
        {
            if (elapsed < trip.Delay)
                return new(HalfLengthMm + trip.Run * Speed, 0, Terminal.End, trip.Delay - elapsed);
            travelled = Math.Min(elapsed - trip.Delay, trip.Approach);
            waiting = elapsed >= trip.FirstArrival;
            moving = !waiting;
            remaining = waiting ? -fromRelease : trip.FirstArrival - elapsed;
        }
        else
        {
            // At a release the start and end blocks swap owners atomically.
            forward ^= (fromRelease / interval & 1) != 0;
            long phase = fromRelease % interval;
            long depart = trip.Turnaround - trip.Approach;
            if (phase < trip.Exit)
            {
                travelled = trip.Approach + phase;
                remaining = trip.Exit - phase;
                moving = true;
                // Return the signal to stop once the rear passes the exit post.
                cleared = phase * Speed < HalfLengthMm + SignalOffsetMm;
            }
            else if (phase < depart)
            {
                travelled = trip.Run;
                remaining = depart - phase;
            }
            else
            {
                forward = !forward;
                travelled = Math.Min(phase - depart, trip.Approach);
                waiting = phase >= trip.Turnaround;
                moving = !waiting;
                remaining = (waiting ? interval : trip.Turnaround) - phase;
            }
        }

        long centre = HalfLengthMm + (forward ? travelled : trip.Run - travelled) * Speed;
        var target = forward ? Terminal.End : Terminal.Start;
        return new(centre, moving ? (forward ? Speed : -Speed) * 1000 : 0, target, remaining)
        {
            WaitingForSignal = waiting,
            ClearedExit = cleared ? target : null
        };
    }
}
