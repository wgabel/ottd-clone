using System;
using Transport.Simulation;

// Remembers the piece of track that the player is laying: where it began and how it should run.
internal sealed class BegunTrack
{
    // Higher than any ravine is deep.
    private const int HighestEnd = 100;

    // Where it began, or null before the first click.
    public BuildPoint? From { get; private set; }
    // The end of the first guiding line of a curve, or the second end of a loop.
    public BuildPoint? Corner { get; private set; }
    public Laying Way { get; private set; } = Laying.Free;
    // Metres above the land at which the player places the next end of track. Negative ones lie in a cutting.
    public int Up { get; private set; }
    // Whether straight and curved track comes in pairs.
    public bool Twice { get; set; }
    // Whether new track in open ground keeps to the grid.
    public bool Snapping { get; set; } = true;
    // Whether track follows the land.
    public bool Following { get; set; } = true;

    // Track beside other track, loops and circles take their height from elsewhere.
    public bool Raises => Way is Laying.Free or Laying.Straight or Laying.Curved;
    public BuildPoint Raised(BuildPoint point) => Raises ? point with { Up = Up } : point;

    public void Raise(int step, int deepest) => Up = Math.Clamp(Up + step, -deepest, HighestEnd);

    public void Begin(BuildPoint point) => From = point;
    public void Turn(BuildPoint? corner) => Corner = corner;
    // The height stays.
    public void Forget() => (From, Corner) = (null, null);
    public void Clear()
    {
        Forget();
        Up = 0;
    }

    // A piece that was begun goes on, except between track beside other track and the other ways, whose start means another place.
    public void Choose(Laying way, BuildPoint? corner)
    {
        if (way != Way && (Alone(way) || Alone(Way))) From = null;
        (Way, Corner) = (way, corner);

        static bool Alone(Laying way) => way is Laying.Beside or Laying.Loop or Laying.Circle;
    }

    // A straight piece or a curve as the engine would lay it.
    public Proposal Guided(Railway railway, BuildPoint from, BuildPoint to) => Way == Laying.Straight
        ? railway.PreviewStraight(from, to, Snapping, Following) : railway.PreviewCurve(from, Corner!.Value, to, Snapping, Following);
}
